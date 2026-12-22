using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Knock
{
    public struct DoorState : INetworkSerializable, System.IEquatable<DoorState>
    {
        public const byte Open = 1, Fresh = 2, Chalk = 4, Knocked = 8;

        /// <summary>Index of the door on the other side, or -1 when the link is broken.</summary>
        public int Link;
        public byte Flags;
        /// <summary>Server time until which a slammed door can't be used.</summary>
        public float JamUntil;

        public bool Has(byte flag) => (Flags & flag) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Link);
            s.SerializeValue(ref Flags);
            s.SerializeValue(ref JamUntil);
        }

        public bool Equals(DoorState o) => Link == o.Link && Flags == o.Flags && JamUntil.Equals(o.JamUntil);
    }

    public struct PieceState : INetworkSerializable, System.IEquatable<PieceState>
    {
        public const ulong Nobody = ulong.MaxValue;
        public int Room;
        public Vector3 Pos;
        public ulong Carrier;
        public bool Delivered;

        public bool Loose => !Delivered && Carrier == Nobody && Room >= 0;
        public bool Carried => !Delivered && Carrier != Nobody;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Room);
            s.SerializeValue(ref Pos);
            s.SerializeValue(ref Carrier);
            s.SerializeValue(ref Delivered);
        }

        public bool Equals(PieceState o) => Room == o.Room && Pos == o.Pos && Carrier == o.Carrier && Delivered == o.Delivered;
    }

    /// <summary>
    /// The whole house. The host owns all of the rules: which door links where, where knocks go, room rot,
    /// the relic pieces and reunions. Every machine builds the same rooms from <see cref="Seed"/> and draws
    /// the doors from <see cref="Doors"/>.
    /// </summary>
    public class House : NetworkBehaviour
    {
        public static House I;

        public const int KindPlayer = 0, KindDead = 1, KindMonster = 2, KindHouse = 3;
        public const byte StylePlayer = 0, StyleHollow = 1, StyleWrong = 2, StyleHouse = 3;

        public NetworkVariable<int> Seed = new NetworkVariable<int>(0);
        public NetworkVariable<byte> Phase = new NetworkVariable<byte>(0); // 0 playing, 1 escaped, 2 everyone dead
        public NetworkVariable<int> Reunions = new NetworkVariable<int>(0);
        public NetworkVariable<float> RunStart = new NetworkVariable<float>(0f);
        public NetworkList<DoorState> Doors;
        public NetworkList<byte> Rot;
        public NetworkList<PieceState> Pieces;

        public Level Level { get; private set; }
        readonly List<GameObject> pieceViews = new List<GameObject>();
        MonsterNet monster;

        // ---- host-only state ----
        class InKnock { public int From, Kind; public float Expires; public ulong Knocker; }
        class OutKnock { public float Start, HouseAt; }
        readonly Dictionary<int, InKnock> incoming = new Dictionary<int, InKnock>(); // keyed by the door being knocked on
        readonly Dictionary<int, OutKnock> outgoing = new Dictionary<int, OutKnock>(); // keyed by the knocker's door
        readonly HashSet<int> explored = new HashSet<int>();
        readonly Dictionary<(ulong, ulong), float> apart = new Dictionary<(ulong, ulong), float>();
        readonly int[] heard = new int[6];
        float[] rotTime = new float[0], extraRot = new float[0];
        bool[] wasOccupied = new bool[0];
        float restartAt = -1f;

        public float Now => NetworkManager.ServerTime.TimeAsFloat;

        void Awake()
        {
            Doors = new NetworkList<DoorState>();
            Rot = new NetworkList<byte>();
            Pieces = new NetworkList<PieceState>();
        }

        public override void OnNetworkSpawn()
        {
            I = this;
            Seed.OnValueChanged += (_, s) => Rebuild(s);
            if (IsServer)
            {
                ServerNewRun();
                var m = Instantiate(Resources.Load<GameObject>("Net/KnockMonster"));
                m.GetComponent<NetworkObject>().Spawn();
                monster = m.GetComponent<MonsterNet>();
                monster.ResetRun(FarRoom());
            }
            else if (Seed.Value != 0)
            {
                Rebuild(Seed.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (I == this) I = null;
            Level?.Destroy();
            Level = null;
        }

        void Rebuild(int seed)
        {
            if (seed == 0 || (Level != null && Level.Seed == seed)) return;
            Level?.Destroy();
            Level = LevelBuilder.Build(seed);
            pieceViews.Clear();
            var mat = LevelBuilder.Glow(new Color(1f, 0.8f, 0.3f), 1.5f);
            for (int i = 0; i < K.PieceCount; i++)
            {
                var cube = LevelBuilder.Box(Level.Root.transform, Vector3.zero, Vector3.one * 0.35f, mat, "Relic piece", false);
                var glow = cube.AddComponent<Light>();
                glow.color = new Color(1f, 0.8f, 0.4f);
                glow.range = 3f;
                glow.intensity = 0.8f;
                cube.SetActive(false);
                pieceViews.Add(cube);
            }
        }

        // =====================================================================================
        //  Run setup
        // =====================================================================================

        void ServerNewRun()
        {
            int seed = Random.Range(1, int.MaxValue);
            Rebuild(seed);
            Seed.Value = seed;
            var rng = new System.Random(seed * 31 + 7);
            int doorCount = Level.Doors.Count, roomCount = Level.Rooms.Count;

            Doors.Clear();
            for (int i = 0; i < doorCount; i++) Doors.Add(new DoorState { Link = -1 });

            // Fresh doors: a random tree so every room starts reachable, then pair up whatever is left.
            var free = Level.Rooms.Select(r => new List<int>(r.doors)).ToList();
            foreach (var list in free) K.Shuffle(list, rng);
            var order = Enumerable.Range(1, roomCount - 1).ToList();
            K.Shuffle(order, rng);
            var connected = new List<int> { 0 };
            foreach (int r in order)
            {
                var hosts = connected.Where(c => free[c].Count > 0).ToList();
                if (hosts.Count > 0 && free[r].Count > 0)
                {
                    int c = hosts[rng.Next(hosts.Count)];
                    FreshLink(Take(free[r]), Take(free[c]));
                }
                connected.Add(r);
            }
            var rest = free.SelectMany(l => l).ToList();
            K.Shuffle(rest, rng);
            for (int i = 0; i + 1 < rest.Count; i += 2)
                if (Level.Doors[rest[i]].room != Level.Doors[rest[i + 1]].room)
                    FreshLink(rest[i], rest[i + 1]);

            Rot.Clear();
            for (int r = 0; r < roomCount; r++) Rot.Add(0);
            rotTime = new float[roomCount];
            extraRot = new float[roomCount];
            wasOccupied = new bool[roomCount];

            Pieces.Clear();
            var pieceRooms = Enumerable.Range(1, roomCount - 1).ToList();
            K.Shuffle(pieceRooms, rng);
            foreach (int r in pieceRooms.Take(K.PieceCount))
            {
                var offset = new Vector3((float)rng.NextDouble() * 6f - 3f, 1f, (float)rng.NextDouble() * 6f - 3f);
                Pieces.Add(new PieceState { Room = r, Pos = Level.Rooms[r].center + offset, Carrier = PieceState.Nobody });
            }

            incoming.Clear();
            outgoing.Clear();
            explored.Clear();
            explored.Add(0);
            apart.Clear();
            System.Array.Clear(heard, 0, heard.Length);
            Phase.Value = 0;
            Reunions.Value = 0;
            RunStart.Value = Now;
            restartAt = -1f;

            if (monster) monster.ResetRun(FarRoom());
            int spawn = 0;
            foreach (var p in Players)
            {
                p.Dead.Value = false;
                p.Presence.Value = K.StartPresence;
                p.TeleportRpc(Level.Spawn(0, spawn++), 0f);
            }
            MsgRpc("A new house. Find the 3 relic pieces and bring them back to the FOYER.", -1);
        }

        int FarRoom() => Level.Rooms.Count - 1;

        static int Take(List<int> list)
        {
            int v = list[list.Count - 1];
            list.RemoveAt(list.Count - 1);
            return v;
        }

        void FreshLink(int a, int b)
        {
            Doors[a] = new DoorState { Link = b, Flags = DoorState.Fresh };
            Doors[b] = new DoorState { Link = a, Flags = DoorState.Fresh };
        }

        // =====================================================================================
        //  Helpers
        // =====================================================================================

        public IEnumerable<PlayerNet> Players => NetworkManager.ConnectedClientsList
            .Select(c => c.PlayerObject ? c.PlayerObject.GetComponent<PlayerNet>() : null)
            .Where(p => p != null);

        public PlayerNet PlayerOf(ulong id) =>
            NetworkManager.ConnectedClients.TryGetValue(id, out var c) && c.PlayerObject ? c.PlayerObject.GetComponent<PlayerNet>() : null;

        public int RoomOf(PlayerNet p) => Level.RoomAt(p.Pos.Value);
        bool Valid(int d) => d >= 0 && d < Doors.Count;
        bool Jammed(int d) => Doors[d].JamUntil > Now;
        /// <summary>Shut, unlinked and not jammed: the only kind of door a knock can reach.</summary>
        bool Free(int d) => !Doors[d].Has(DoorState.Open) && Doors[d].Link < 0 && !Jammed(d);
        int CarriedCount => Pieces.Count == 0 ? 0 : Enumerable.Range(0, Pieces.Count).Count(i => Pieces[i].Carried);

        void SetLink(int d, int link, byte flags)
        {
            var s = Doors[d];
            s.Link = link;
            s.Flags = (byte)(flags | (s.Flags & DoorState.Chalk));
            Doors[d] = s;
        }

        void SetKnocked(int d, bool on)
        {
            var s = Doors[d];
            s.Flags = on ? (byte)(s.Flags | DoorState.Knocked) : (byte)(s.Flags & ~DoorState.Knocked);
            Doors[d] = s;
        }

        void Jam(int d)
        {
            var s = Doors[d];
            s.JamUntil = Now + K.JamTime;
            Doors[d] = s;
        }

        /// <summary>Joins two doors and opens both sides.</summary>
        public void Link(int a, int b)
        {
            // Break any old fresh link these doors still had.
            foreach (int d in new[] { a, b })
            {
                int old = Doors[d].Link;
                if (old >= 0 && old != a && old != b) SetLink(old, -1, 0);
            }
            SetLink(a, b, DoorState.Open);
            SetLink(b, a, DoorState.Open);
            incoming.Remove(a);
            incoming.Remove(b);
            outgoing.Remove(a);
            outgoing.Remove(b);
        }

        void Close(int a, bool slam, ulong who)
        {
            var s = Doors[a];
            if (!s.Has(DoorState.Open)) return;
            int b = s.Link;
            SetLink(a, -1, 0);
            if (b >= 0) SetLink(b, -1, 0);
            if (slam)
            {
                Jam(a);
                if (b >= 0) Jam(b);
                SlamFxRpc(a);
                if (b >= 0) SlamFxRpc(b);
                if (monster) monster.Disturb(Level.Doors[a].room, who);
            }
            else
            {
                ClickFxRpc(a);
                if (b >= 0) ClickFxRpc(b);
            }
        }

        static int Pick(List<int> items, List<float> weights)
        {
            float total = weights.Sum();
            if (items.Count == 0 || total <= 0f) return -1;
            float roll = Random.value * total;
            for (int i = 0; i < items.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f) return items[i];
            }
            return items[items.Count - 1];
        }

        void Hint(string msg, ulong who) => HintRpc(msg, RpcTarget.Single(who, RpcTargetUse.Temp));

        // =====================================================================================
        //  Requests from players
        // =====================================================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void OpenRpc(int d, RpcParams p = default)
        {
            ulong who = p.Receive.SenderClientId;
            var pl = PlayerOf(who);
            if (pl == null || !Valid(d) || Phase.Value != 0) return;
            if (pl.Dead.Value) { Drift(pl); return; }

            var s = Doors[d];
            if (s.Has(DoorState.Open)) return;
            if (Jammed(d)) { Hint("It's jammed. Give it a few seconds.", who); return; }
            if (incoming.TryGetValue(d, out var knock)) { Answer(d, knock, who); return; }
            if (s.Has(DoorState.Fresh) && s.Link >= 0 && !Jammed(s.Link))
            {
                Link(d, s.Link);
                ClickFxRpc(d);
                return;
            }
            Hint("Locked. Knock on it (Q) and wait for an answer.", who);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void CloseRpc(int d, bool slam, RpcParams p = default)
        {
            ulong who = p.Receive.SenderClientId;
            var pl = PlayerOf(who);
            if (pl == null || pl.Dead.Value || !Valid(d) || Phase.Value != 0) return;
            Close(d, slam, who);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void KnockRpc(int d, int count, RpcParams p = default)
        {
            ulong who = p.Receive.SenderClientId;
            var pl = PlayerOf(who);
            if (pl == null || !Valid(d) || Phase.Value != 0) return;
            count = Mathf.Clamp(count, 1, 5);

            int kind = KindPlayer;
            if (pl.Dead.Value)
            {
                if (pl.Presence.Value <= 0) { Hint("You have no presence left to knock with.", who); return; }
                pl.Presence.Value--;
                kind = KindDead;
            }
            else
            {
                heard[count]++; // the Caller learns the rhythms it hears
            }

            if (!Free(d)) return;
            Route(d, count, kind, who);
            if (kind == KindPlayer && !outgoing.ContainsKey(d))
                outgoing[d] = new OutKnock { Start = Now, HouseAt = Now + Random.Range(K.HouseAnswerMin, K.HouseAnswerMax) };
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ListenRpc(int d, RpcParams p = default)
        {
            ulong who = p.Receive.SenderClientId;
            if (!Valid(d)) return;
            if (!incoming.TryGetValue(d, out var k))
            {
                Hint(Doors[d].Has(DoorState.Open) ? "It's open." : "Silence on the other side.", who);
                return;
            }
            string msg = k.Kind switch
            {
                KindPlayer => "Someone breathing, close to the wood. They shift their weight.",
                KindDead => "Cold air through the keyhole. Nothing breathes.",
                KindMonster => "Slow, wet breathing. It doesn't move when you whisper.",
                _ => "Silence.",
            };
            Hint(msg, who);
            if (k.Kind == KindPlayer) Hint("Someone is listening at your door.", k.Knocker);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ChalkRpc(int d)
        {
            if (!Valid(d)) return;
            var s = Doors[d];
            s.Flags ^= DoorState.Chalk;
            Doors[d] = s;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void NoiseRpc(int room, RpcParams p = default)
        {
            if (monster && room >= 0) monster.Hear(room, p.Receive.SenderClientId);
        }

        // =====================================================================================
        //  Knock routing
        // =====================================================================================

        /// <summary>Sends a knock from a shut door to another shut door, favouring rooms where other players are.</summary>
        void Route(int from, int count, int kind, ulong knocker)
        {
            int fromRoom = Level.Doors[from].room;
            var alive = Players.Where(pl => !pl.Dead.Value && pl.OwnerClientId != knocker).Select(RoomOf).ToList();
            var doors = new List<int>();
            var weights = new List<float>();
            for (int d = 0; d < Doors.Count; d++)
            {
                int r = Level.Doors[d].room;
                if (r == fromRoom || !Free(d) || incoming.ContainsKey(d)) continue;
                float w = 1f;
                if (alive.Contains(r)) w *= 6f;
                if (!explored.Contains(r)) w *= 1.5f;
                doors.Add(d);
                weights.Add(w);
            }
            int target = Pick(doors, weights);
            if (target < 0) return;
            incoming[target] = new InKnock { From = from, Kind = kind, Expires = Now + K.KnockAnswerWindow, Knocker = knocker };
            SetKnocked(target, true);
            KnockFxRpc(target, count, kind == KindDead ? StyleHollow : StylePlayer);
        }

        void Answer(int target, InKnock k, ulong who)
        {
            incoming.Remove(target);
            SetKnocked(target, false);
            if (!Free(k.From) || Jammed(target))
            {
                Hint("Nobody's there any more.", who);
                return;
            }
            Link(k.From, target);
            ClickFxRpc(target);
            if (k.Kind == KindMonster && monster) monster.ComeThrough(target, who);
        }

        /// <summary>The Caller knocks on a door in a living player's room, using the rhythm it has heard most.</summary>
        public void MonsterKnock(int monsterRoom)
        {
            if (monsterRoom < 0) return;
            var targets = Players.Where(pl => !pl.Dead.Value).ToList();
            if (targets.Count == 0) return;
            int room = RoomOf(targets[Random.Range(0, targets.Count)]);
            if (room < 0 || room == monsterRoom) return;
            var doors = Level.Rooms[room].doors.Where(d => Free(d) && !incoming.ContainsKey(d)).ToList();
            var from = Level.Rooms[monsterRoom].doors.Where(Free).ToList();
            if (doors.Count == 0 || from.Count == 0) return;

            int best = 2, bestCount = 0;
            for (int i = 1; i < heard.Length; i++) if (heard[i] > bestCount) { bestCount = heard[i]; best = i; }

            int target = doors[Random.Range(0, doors.Count)];
            incoming[target] = new InKnock { From = from[Random.Range(0, from.Count)], Kind = KindMonster, Expires = Now + K.KnockAnswerWindow, Knocker = PieceState.Nobody };
            SetKnocked(target, true);
            KnockFxRpc(target, best, StyleWrong);
        }

        /// <summary>Where the house sends an unanswered knocker. Carried relic pieces pull doors toward the foyer.</summary>
        int HouseDest(int from)
        {
            int fromRoom = Level.Doors[from].room;
            int carried = CarriedCount;
            var doors = new List<int>();
            var weights = new List<float>();
            for (int d = 0; d < Doors.Count; d++)
            {
                int r = Level.Doors[d].room;
                if (r == fromRoom || !Free(d)) continue;
                float w = r == 0 ? 1f + 3f * carried : 1f;
                if (!explored.Contains(r)) w *= 1.5f;
                doors.Add(d);
                weights.Add(w);
            }
            return Pick(doors, weights);
        }

        /// <summary>Monster entry: links a door in the target room to the monster's room and returns it.</summary>
        public int BurstDoor(int room, int monsterRoom)
        {
            var shut = Level.Rooms[room].doors.Where(d => !Doors[d].Has(DoorState.Open)).ToList();
            if (shut.Count == 0)
            {
                var open = Level.Rooms[room].doors;
                return open.Count > 0 ? open[Random.Range(0, open.Count)] : -1;
            }
            int door = shut[Random.Range(0, shut.Count)];
            var partners = monsterRoom >= 0 ? Level.Rooms[monsterRoom].doors.Where(Free).ToList() : new List<int>();
            if (partners.Count == 0)
                partners = Enumerable.Range(0, Doors.Count).Where(d => Free(d) && Level.Doors[d].room != room).ToList();
            if (partners.Count > 0) Link(door, partners[Random.Range(0, partners.Count)]);
            incoming.Remove(door);
            SetKnocked(door, false);
            SlamFxRpc(door);
            return door;
        }

        public PlayerNet PickHuntTarget()
        {
            var alive = Players.Where(pl => !pl.Dead.Value && RoomOf(pl) >= 0).ToList();
            if (alive.Count == 0) return null;
            // Go for the biggest group, so the chase splits people up.
            var group = alive.GroupBy(RoomOf).OrderByDescending(g => g.Count()).ThenBy(_ => Random.value).First().ToList();
            return group[Random.Range(0, group.Count)];
        }

        public void Kill(ulong id)
        {
            var p = PlayerOf(id);
            if (p == null || p.Dead.Value) return;
            p.Dead.Value = true;
            p.Presence.Value = K.StartPresence;
            int r = Mathf.Max(0, RoomOf(p));
            for (int i = 0; i < Pieces.Count; i++)
            {
                var s = Pieces[i];
                if (s.Carried && s.Carrier == id)
                {
                    s.Carrier = PieceState.Nobody;
                    s.Room = r;
                    s.Pos = p.Pos.Value + Vector3.up;
                    Pieces[i] = s;
                }
            }
            MsgRpc($"P{id + 1} was taken.", -1);
        }

        void Drift(PlayerNet p)
        {
            int here = RoomOf(p);
            var rooms = Enumerable.Range(0, Level.Rooms.Count).Where(r => r != here).ToList();
            int to = rooms[Random.Range(0, rooms.Count)];
            p.TeleportRpc(Level.Spawn(to, Random.Range(0, 5)), Random.Range(0f, 360f));
            Hint("You drift through the wood into another room.", p.OwnerClientId);
        }

        // =====================================================================================
        //  Simulation
        // =====================================================================================

        void Update()
        {
            if (Level == null) return;
            ApplyViews();
            if (!IsServer || !IsSpawned) return;

            float now = Now, dt = Time.deltaTime;
            if (Phase.Value != 0)
            {
                if (restartAt > 0f && now > restartAt) ServerNewRun();
                return;
            }
            var players = Players.ToList();

            // Unanswered knocks fade.
            foreach (var kv in incoming.Where(kv => now > kv.Value.Expires).ToList())
            {
                incoming.Remove(kv.Key);
                SetKnocked(kv.Key, false);
            }

            // The house answers knockers nobody else answered, with a worse room the longer they waited.
            foreach (var kv in outgoing.ToList())
            {
                if (!Free(kv.Key)) { outgoing.Remove(kv.Key); continue; }
                if (now < kv.Value.HouseAt) continue;
                outgoing.Remove(kv.Key);
                int dest = HouseDest(kv.Key);
                if (dest < 0) continue;
                extraRot[Level.Doors[dest].room] += (now - kv.Value.Start) * 2f;
                Link(kv.Key, dest);
                KnockFxRpc(kv.Key, 1, StyleHouse);
                MsgRpc("Nobody answered. The house did. The door swings open.", Level.Doors[kv.Key].room);
            }

            // Room rot.
            var occupied = new bool[Level.Rooms.Count];
            foreach (var p in players)
            {
                if (p.Dead.Value) continue;
                int r = RoomOf(p);
                if (r < 0) continue;
                occupied[r] = true;
                explored.Add(r);
            }
            for (int r = 0; r < occupied.Length; r++)
            {
                if (occupied[r]) rotTime[r] += dt;
                else
                {
                    if (wasOccupied[r]) extraRot[r] = 0f;
                    rotTime[r] = 0f;
                }
                wasOccupied[r] = occupied[r];
                float t = occupied[r] ? rotTime[r] + extraRot[r] : 0f;
                byte stage = (byte)(t >= K.RotRot ? 3 : t >= K.RotWrong ? 2 : t >= K.RotUnease ? 1 : 0);
                if (Rot[r] == stage) continue;
                if (stage == 2 && Level.Rooms[r].doors.Count > 0)
                    KnockFxRpc(Level.Rooms[r].doors[Random.Range(0, Level.Rooms[r].doors.Count)], 1, StyleHouse);
                if (stage == 3 && monster)
                {
                    var victim = players.FirstOrDefault(pl => !pl.Dead.Value && RoomOf(pl) == r);
                    if (victim != null) monster.Arrive(r, victim.OwnerClientId);
                }
                Rot[r] = stage;
            }

            // Relic pieces.
            for (int i = 0; i < Pieces.Count; i++)
            {
                var s = Pieces[i];
                if (s.Delivered) continue;
                if (s.Loose)
                {
                    foreach (var p in players)
                    {
                        if (p.Dead.Value || RoomOf(p) != s.Room || K.Flat(p.Pos.Value - s.Pos) > 1.4f) continue;
                        s.Carrier = p.OwnerClientId;
                        s.Room = -1;
                        Pieces[i] = s;
                        ChimeFxRpc(p.Pos.Value);
                        MsgRpc($"P{p.OwnerClientId + 1} found a relic piece. Bring it to the FOYER.", -1);
                        break;
                    }
                }
                else if (s.Carried)
                {
                    var c = PlayerOf(s.Carrier);
                    if (c == null)
                    {
                        s.Carrier = PieceState.Nobody;
                        s.Room = 0;
                        s.Pos = Level.Rooms[0].center + Vector3.up;
                        Pieces[i] = s;
                    }
                    else if (RoomOf(c) == 0)
                    {
                        s.Delivered = true;
                        s.Carrier = PieceState.Nobody;
                        Pieces[i] = s;
                        ChimeFxRpc(c.Pos.Value);
                        MsgRpc("A relic piece is placed in the foyer.", -1);
                    }
                }
            }
            int delivered = Enumerable.Range(0, Pieces.Count).Count(i => Pieces[i].Delivered);
            if (delivered >= K.PieceCount)
            {
                Phase.Value = 1;
                restartAt = now + 12f;
                MsgRpc($"The relic is whole. You got out. Reunions: {Reunions.Value}. Time: {now - RunStart.Value:0}s.", -1);
                return;
            }

            // Reunions: two living players back in the same room after being apart for a while.
            for (int a = 0; a < players.Count; a++)
            {
                for (int b = a + 1; b < players.Count; b++)
                {
                    var pa = players[a];
                    var pb = players[b];
                    if (pa.Dead.Value || pb.Dead.Value) continue;
                    int ra = RoomOf(pa), rb = RoomOf(pb);
                    if (ra < 0 || rb < 0) continue;
                    var key = (pa.OwnerClientId, pb.OwnerClientId);
                    if (ra != rb)
                    {
                        if (!apart.ContainsKey(key)) apart[key] = now;
                    }
                    else if (apart.TryGetValue(key, out float since))
                    {
                        apart.Remove(key);
                        if (now - since > K.ReunionApart)
                        {
                            Reunions.Value++;
                            MsgRpc($"P{pa.OwnerClientId + 1} and P{pb.OwnerClientId + 1} found each other.", -1);
                        }
                    }
                }
            }

            if (players.Count > 0 && players.All(pl => pl.Dead.Value))
            {
                Phase.Value = 2;
                restartAt = now + 6f;
                MsgRpc("Everyone is gone. The house resets.", -1);
            }
        }

        /// <summary>Runs on every machine: draws doors, rot and relic pieces from the networked state.</summary>
        void ApplyViews()
        {
            if (Doors.Count == Level.Doors.Count)
                for (int i = 0; i < Doors.Count; i++) Level.Doors[i].view.Apply(Doors[i]);
            if (Rot.Count == Level.Rooms.Count)
                for (int r = 0; r < Rot.Count; r++) Level.Rooms[r].view.SetStage(Rot[r]);

            int placed = 0;
            for (int i = 0; i < pieceViews.Count; i++)
            {
                bool show = i < Pieces.Count && Pieces[i].Loose;
                if (i < Pieces.Count && Pieces[i].Delivered) placed++;
                if (pieceViews[i].activeSelf != show) pieceViews[i].SetActive(show);
                if (!show) continue;
                var t = pieceViews[i].transform;
                t.position = Pieces[i].Pos + Vector3.up * (Mathf.Sin(Time.time * 2f + i) * 0.1f);
                t.Rotate(0f, 60f * Time.deltaTime, 0f);
            }
            Level.Rooms[0].view.SetPlaced(placed);
        }

        // =====================================================================================
        //  Effects and messages (run on every machine)
        // =====================================================================================

        Vector3 DoorSoundPos(int d) => Level.Inside(d, 0.15f) + Vector3.up * 1.3f;
        bool LocalIn(int room) => LocalPlayer.I != null && LocalPlayer.I.Room == room;

        [Rpc(SendTo.ClientsAndHost)]
        public void KnockFxRpc(int d, int count, byte style)
        {
            if (Level == null || d < 0 || d >= Level.Doors.Count) return;
            Sfx.Knocks(DoorSoundPos(d), count, style);
            if (style != StyleHouse && LocalIn(Level.Doors[d].room))
                Hud.Push(count == 1 ? "A knock at a door." : $"{count} knocks at a door.");
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void SlamFxRpc(int d)
        {
            if (Level != null && d >= 0 && d < Level.Doors.Count) Sfx.Slam(DoorSoundPos(d));
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void ClickFxRpc(int d)
        {
            if (Level != null && d >= 0 && d < Level.Doors.Count) Sfx.Click(DoorSoundPos(d));
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void ChimeFxRpc(Vector3 pos) => Sfx.Chime(pos);

        [Rpc(SendTo.ClientsAndHost)]
        public void StingFxRpc(int room)
        {
            if (LocalIn(room)) Sfx.Sting();
        }

        /// <summary>A message for everyone (room -1) or only for players standing in one room.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        public void MsgRpc(string msg, int room)
        {
            if (room < 0 || LocalIn(room)) Hud.Push(msg);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void HintRpc(string msg, RpcParams p = default) => Hud.Push(msg);
    }
}
