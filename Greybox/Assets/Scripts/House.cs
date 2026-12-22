using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Knock
{
    public struct DoorState : INetworkSerializable, System.IEquatable<DoorState>
    {
        /// <summary>
        /// Open: joined to <see cref="Link"/>, both sides open. Locked: shut, and someone is in the room behind it.
        /// Knocked: someone knocked on it recently, so it can be opened. Far: the open door whose leaf is hidden,
        /// so a doorway shows only one door (the opener's). Shut: a player closed it from this side; it won't open
        /// from this side until they leave the room, or someone opens it from the other side.
        /// </summary>
        public const byte Open = 1, Locked = 2, Chalk = 4, Knocked = 8, Far = 16, Shut = 32;

        /// <summary>
        /// The door on the other side. While open: the door it's joined to. While shut: where it will lead
        /// once opened. -1 while shut means it hasn't decided yet.
        /// </summary>
        public int Link;
        public byte Flags;

        public bool Has(byte flag) => (Flags & flag) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Link);
            s.SerializeValue(ref Flags);
        }

        public bool Equals(DoorState o) => Link == o.Link && Flags == o.Flags;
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
    /// The whole house. The host owns all of the rules: where each door leads, which doors are locked,
    /// knocks, room rot, the relic pieces and reunions.
    ///
    /// Door model ("lock = someone's behind it"):
    /// - A shut door decides where it leads when a living player walks up to it (or knocks on / tries it),
    ///   by pairing with a random undecided shut door in another room. It keeps that pairing until opened.
    /// - A shut door is locked while someone (a living player or the monster) is in the room it leads to.
    ///   Otherwise it opens freely.
    /// - A knock is heard on the paired door. Whoever hears it can open their side, even if it's locked.
    /// - Closing a door drops the pairing on both sides at once. Next time, it won't lead back to the room it just closed on. Every machine builds the same rooms from <see cref="Seed"/> and draws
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
        class InKnock { public int Kind; public float Expires; }
        readonly Dictionary<int, InKnock> incoming = new Dictionary<int, InKnock>(); // keyed by the door that hears the knock
        readonly Dictionary<int, int> lastRoom = new Dictionary<int, int>(); // the room each door led to before it was closed
        readonly Dictionary<int, ulong> shutBy = new Dictionary<int, ulong>(); // doors a player shut, and who
        readonly Dictionary<(ulong, ulong), float> apart = new Dictionary<(ulong, ulong), float>();
        readonly int[] heard = new int[6];
        float[] rotTime = new float[0];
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
            Sfx.Route = HearAt;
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

            // Every door starts shut and undecided. Each one decides where it leads when someone walks up to it.
            Doors.Clear();
            for (int i = 0; i < doorCount; i++) Doors.Add(new DoorState { Link = -1 });

            Rot.Clear();
            for (int r = 0; r < roomCount; r++) Rot.Add(0);
            rotTime = new float[roomCount];
            wasOccupied = new bool[roomCount];

            Pieces.Clear();
            var pieceRooms = Enumerable.Range(1, roomCount - 1).ToList();
            K.Shuffle(pieceRooms, rng);
            foreach (int r in pieceRooms.Take(K.PieceCount))
            {
                Pieces.Add(new PieceState { Room = r, Pos = Level.RandomPoint(r, 1.5f, rng) + Vector3.up, Carrier = PieceState.Nobody });
            }

            incoming.Clear();
            lastRoom.Clear();
            shutBy.Clear();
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
        /// <summary>Shut and not yet decided: the only kind of door a new pairing can use.</summary>
        bool Undecided(int d) => !Doors[d].Has(DoorState.Open) && Doors[d].Link < 0;

        /// <summary>Rooms with a living player or the monster in them. Their doors are locked from the other side.</summary>
        bool[] Occupancy()
        {
            var occupied = new bool[Level.Rooms.Count];
            foreach (var p in Players)
            {
                if (p.Dead.Value) continue;
                int r = RoomOf(p);
                if (r >= 0) occupied[r] = true;
            }
            if (monster)
            {
                int m = monster.Room;
                if (m >= 0) occupied[m] = true;
            }
            return occupied;
        }

        /// <summary>Shut, decided, and someone is in the room it leads to.</summary>
        bool LockedNow(int d, bool[] occupied)
        {
            var s = Doors[d];
            return !s.Has(DoorState.Open) && s.Link >= 0 && occupied[Level.Doors[s.Link].room];
        }

        void SetLink(int d, int link, byte flags)
        {
            var s = Doors[d];
            s.Link = link;
            s.Flags = (byte)(flags | (s.Flags & (DoorState.Chalk | DoorState.Shut)));
            Doors[d] = s;
        }

        void SetFlag(int d, byte flag, bool on)
        {
            var s = Doors[d];
            byte f = on ? (byte)(s.Flags | flag) : (byte)(s.Flags & ~flag);
            if (f == s.Flags) return;
            s.Flags = f;
            Doors[d] = s;
        }

        /// <summary>Drops a shut door's pairing on both sides, and any knock on it.</summary>
        void Unpair(int d)
        {
            var s = Doors[d];
            if (s.Has(DoorState.Open)) return;
            int b = s.Link;
            SetLink(d, -1, 0);
            incoming.Remove(d);
            if (b >= 0 && Doors[b].Link == d && !Doors[b].Has(DoorState.Open))
            {
                SetLink(b, -1, 0);
                incoming.Remove(b);
            }
        }

        /// <summary>Pairs two shut doors in different rooms, so each leads to the other's room once opened.</summary>
        public void Pair(int a, int b)
        {
            if (!Valid(a) || !Valid(b) || a == b || Level.Doors[a].room == Level.Doors[b].room) return;
            if (Doors[a].Has(DoorState.Open) || Doors[b].Has(DoorState.Open)) return;
            Unpair(a);
            Unpair(b);
            SetLink(a, b, 0);
            SetLink(b, a, 0);
            var occupied = Occupancy();
            SetFlag(a, DoorState.Locked, LockedNow(a, occupied));
            SetFlag(b, DoorState.Locked, LockedNow(b, occupied));
        }

        /// <summary>
        /// A shut door decides where it leads: any undecided shut door in another room, at random. Never the room
        /// it was just closed on (unless nothing else is free), so closing a door always takes you somewhere new,
        /// and never a room this one is already joined to through another door.
        /// </summary>
        void Decide(int d)
        {
            if (!Undecided(d)) return;
            int room = Level.Doors[d].room;
            int last = lastRoom.TryGetValue(d, out int lr) ? lr : -1;

            // Two rooms are joined by one door at most: skip rooms this one already opens onto, or will.
            var joined = new HashSet<int>();
            foreach (int own in Level.Rooms[room].doors)
                if (Doors[own].Link >= 0) joined.Add(Level.Doors[Doors[own].Link].room);

            var options = new List<int>();
            var fallback = new List<int>();
            for (int e = 0; e < Doors.Count; e++)
            {
                int er = Level.Doors[e].room;
                if (er == room || joined.Contains(er) || !Undecided(e)) continue;
                int theirLast = lastRoom.TryGetValue(e, out int el) ? el : -1;
                if (er == last || theirLast == room) fallback.Add(e);
                else options.Add(e);
            }
            if (options.Count == 0) options = fallback;
            if (options.Count > 0) Pair(d, options[Random.Range(0, options.Count)]);
        }

        /// <summary>Joins two doors and opens both sides. <paramref name="a"/> is the side that opened it and keeps its leaf.</summary>
        public void Link(int a, int b)
        {
            // Whatever these doors were paired with before is released.
            foreach (int d in new[] { a, b })
            {
                int old = Doors[d].Link;
                if (old >= 0 && old != a && old != b) Unpair(old);
            }
            SetLink(a, b, DoorState.Open);
            SetLink(b, a, (byte)(DoorState.Open | DoorState.Far));
            Unshut(a);
            Unshut(b);
            incoming.Remove(a);
            incoming.Remove(b);
        }

        /// <summary>Shuts both sides and breaks the link. Each side will lead somewhere new.</summary>
        void Close(int a, bool slam, ulong who)
        {
            var s = Doors[a];
            if (!s.Has(DoorState.Open)) return;
            int b = s.Link;
            SetLink(a, -1, 0);
            if (b >= 0)
            {
                lastRoom[a] = Level.Doors[b].room;
                lastRoom[b] = Level.Doors[a].room;
                SetLink(b, -1, 0);
            }
            // A player who shuts a door can't simply reopen it to re-roll: it holds from their side.
            if (who != MonsterId && PlayerOf(who) != null)
            {
                shutBy[a] = who;
                SetFlag(a, DoorState.Shut, true);
            }
            if (slam)
            {
                SlamFxRpc(a);
                if (b >= 0) SlamFxRpc(b);
                if (monster && who != MonsterId) monster.Disturb(Level.Doors[a].room, who);
            }
            else
            {
                CreakFxRpc(a);
                if (b >= 0) CreakFxRpc(b);
            }
        }

        /// <summary>Stands for the monster wherever a player id is expected.</summary>
        public const ulong MonsterId = ulong.MaxValue;

        void Unshut(int d)
        {
            shutBy.Remove(d);
            SetFlag(d, DoorState.Shut, false);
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

            if (Doors[d].Has(DoorState.Open)) return;
            Decide(d);
            var s = Doors[d];
            if (s.Link < 0) { Hint("It won't budge.", who); return; }

            // Someone knocked on this door: you can let them in, locked or not.
            if (incoming.TryGetValue(d, out var knock)) { Answer(d, knock, who); return; }

            if (Doors[d].Has(DoorState.Shut))
            {
                RattleFxRpc(d);
                Hint(shutBy.TryGetValue(d, out var by) && by == who
                    ? "You shut this door. It won't open from this side until you leave the room."
                    : "It's been shut from this side. It won't open until whoever shut it leaves the room.", who);
                return;
            }

            if (LockedNow(d, Occupancy()))
            {
                SetFlag(d, DoorState.Locked, true);
                RattleFxRpc(d);
                Hint("Locked. Someone or something is on the other side. Knock (Q).", who);
                return;
            }
            Link(d, s.Link);
            OpenFxRpc(d, s.Link);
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

            if (Doors[d].Has(DoorState.Open)) return;
            Decide(d);
            int target = Doors[d].Link;
            if (target < 0) return;
            KnockOn(target, count, kind, kind == KindDead ? StyleHollow : StylePlayer, who);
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
        //  Knocking
        // =====================================================================================

        /// <summary>A knock arrives on <paramref name="target"/>. Whoever is in that room hears it and may open it.</summary>
        void KnockOn(int target, int count, int kind, byte style, ulong knocker = ulong.MaxValue)
        {
            incoming[target] = new InKnock { Kind = kind, Expires = Now + K.KnockAnswerWindow };
            SetFlag(target, DoorState.Knocked, true);
            KnockFxRpc(target, count, style);
            // The monster hears living players knocking on its room's doors, and comes to open them.
            if (kind == KindPlayer && monster && monster.Room == Level.Doors[target].room) monster.KnockedOn(target, knocker);
        }

        /// <summary>The monster has left its room: knocks it made can no longer be let in.</summary>
        public void ClearMonsterKnocks()
        {
            foreach (var kv in incoming.Where(kv => kv.Value.Kind == KindMonster).ToList())
            {
                incoming.Remove(kv.Key);
                SetFlag(kv.Key, DoorState.Knocked, false);
            }
        }

        /// <summary>The monster opens a shut, paired door of its room. Returns the door on the other side, or -1.</summary>
        public int MonsterOpen(int door)
        {
            if (!Valid(door) || Doors[door].Has(DoorState.Open)) return -1;
            int partner = Doors[door].Link;
            if (partner < 0 || Doors[partner].Has(DoorState.Open) || Doors[partner].Link != door) return -1;
            Link(partner, door); // the leaf swings into the knocker's room
            SlamFxRpc(partner);
            return partner;
        }

        void Answer(int target, InKnock k, ulong who)
        {
            incoming.Remove(target);
            SetFlag(target, DoorState.Knocked, false);
            int from = Doors[target].Link;
            if (from < 0 || Doors[from].Link != target)
            {
                Hint("Nobody's there any more.", who);
                return;
            }
            Link(target, from);
            OpenFxRpc(target, from);
            if (k.Kind == KindMonster && monster) monster.ComeThrough(target, who);
        }

        /// <summary>
        /// Picks the door of its room the Caller will walk to and knock on: one that leads to a living player's room.
        /// If none of its doors does yet, one of them pairs with a shut door in a player's room. -1 if there's none.
        /// With <paramref name="onlyRoom"/>, only that room's players count.
        /// </summary>
        public int MonsterKnockDoor(int monsterRoom, int onlyRoom = -1)
        {
            if (monsterRoom < 0) return -1;
            var playerRooms = Players.Where(pl => !pl.Dead.Value).Select(RoomOf).Where(r => r >= 0 && r != monsterRoom && (onlyRoom < 0 || r == onlyRoom)).ToList();
            if (playerRooms.Count == 0) return -1;

            int door = -1;
            foreach (int d in Level.Rooms[monsterRoom].doors)
            {
                var s = Doors[d];
                if (!s.Has(DoorState.Open) && s.Link >= 0 && playerRooms.Contains(Level.Doors[s.Link].room)) { door = d; break; }
            }
            if (door < 0)
            {
                var mine = Level.Rooms[monsterRoom].doors.Where(Undecided).ToList();
                int room = playerRooms[Random.Range(0, playerRooms.Count)];
                var theirs = Level.Rooms[room].doors.Where(Undecided).ToList();
                if (mine.Count == 0 || theirs.Count == 0) return -1;
                door = mine[Random.Range(0, mine.Count)];
                Pair(door, theirs[Random.Range(0, theirs.Count)]);
            }
            return door;
        }

        /// <summary>
        /// The Caller, standing at <paramref name="door"/>, knocks on it with the rhythm it has heard most. It's
        /// heard on the paired door. Returns false if the door no longer leads anywhere.
        /// </summary>
        public bool MonsterKnockOn(int door)
        {
            if (!Valid(door) || Doors[door].Has(DoorState.Open) || Doors[door].Link < 0) return false;
            int best = 2, bestCount = 0;
            for (int i = 1; i < heard.Length; i++) if (heard[i] > bestCount) { bestCount = heard[i]; best = i; }
            KnockOn(Doors[door].Link, best, KindMonster, StyleWrong);
            return true;
        }

        /// <summary>
        /// Whether the monster, at shut door <paramref name="door"/> of its room, can open it: decides where it leads
        /// first. False if it leads nowhere, a player shut it from this side, or a living player is behind it.
        /// </summary>
        public bool MonsterCanOpen(int door)
        {
            if (!Valid(door) || Doors[door].Has(DoorState.Open)) return false;
            Decide(door);
            var s = Doors[door];
            return s.Link >= 0 && !s.Has(DoorState.Shut) && !PlayerBehind(door);
        }

        /// <summary>A living player is in the room this shut door leads to.</summary>
        public bool PlayerBehind(int door)
        {
            int link = Doors[door].Link;
            if (link < 0) return false;
            int room = Level.Doors[link].room;
            return Players.Any(p => !p.Dead.Value && RoomOf(p) == room);
        }

        /// <summary>The monster opens a shut, unlocked door of its room, as a player would. Returns the far side, or -1.</summary>
        public int MonsterOpenDoor(int door)
        {
            if (!MonsterCanOpen(door)) return -1;
            int partner = Doors[door].Link;
            Link(door, partner);
            OpenFxRpc(door, partner);
            return partner;
        }

        /// <summary>The monster closes an open door behind it, eased shut or slammed. Unlike a player, it doesn't hold it shut.</summary>
        public void MonsterClose(int door, bool slam)
        {
            if (Valid(door)) Close(door, slam, MonsterId);
        }

        /// <summary>
        /// The door of <paramref name="from"/> to go through next to reach <paramref name="to"/> through open doors
        /// only, at most <paramref name="maxHops"/> doors away. -1 if there's no such way.
        /// </summary>
        public int OpenStep(int from, int to, int maxHops)
        {
            if (from < 0 || to < 0 || from == to) return -1;
            var firstDoor = new Dictionary<int, int> { [from] = -1 };
            var frontier = new List<int> { from };
            for (int hop = 0; hop < maxHops && frontier.Count > 0; hop++)
            {
                var next = new List<int>();
                foreach (int room in frontier)
                    foreach (int d in Level.Rooms[room].doors)
                    {
                        var s = Doors[d];
                        if (!s.Has(DoorState.Open) || s.Link < 0) continue;
                        int r2 = Level.Doors[s.Link].room;
                        if (firstDoor.ContainsKey(r2)) continue;
                        firstDoor[r2] = room == from ? d : firstDoor[room];
                        if (r2 == to) return firstDoor[r2];
                        next.Add(r2);
                    }
                frontier = next;
            }
            return -1;
        }

        /// <summary>
        /// Where the local player hears a sound made at <paramref name="pos"/>, and how loud. Rooms are far apart in
        /// the world, so a sound in another room is carried through open doorways: it's heard from the doorway on
        /// the listener's side, quieter for each room further away. Nothing if no open way leads there.
        /// </summary>
        (bool heard, Vector3 pos, float volume) HearAt(Vector3 pos)
        {
            var me = LocalPlayer.I;
            if (Level == null || me == null || Doors.Count != Level.Doors.Count) return (true, pos, 1f);
            int src = Level.RoomAt(pos), mine = me.Room;
            if (src < 0 || mine < 0 || src == mine) return (true, pos, 1f);

            // Walk out from the listener's room through open doors; remember the door it left by and how far it went.
            var entry = new Dictionary<int, (int first, int inDoor, float dist)> { [mine] = (-1, -1, 0f) };
            var frontier = new List<int> { mine };
            for (int hop = 1; hop <= K.S.soundThroughDoors && frontier.Count > 0; hop++)
            {
                var next = new List<int>();
                foreach (int room in frontier)
                {
                    var at = entry[room];
                    foreach (int d in Level.Rooms[room].doors)
                    {
                        var s = Doors[d];
                        if (!s.Has(DoorState.Open) || s.Link < 0) continue;
                        int r2 = Level.Doors[s.Link].room;
                        if (entry.ContainsKey(r2)) continue;
                        // Distance across this room, from where the sound came in (or the listener) to this door.
                        var from = at.inDoor < 0 ? me.transform.position : Level.Doors[at.inDoor].frame.position;
                        float dist = at.dist + K.Flat(Level.Doors[d].frame.position - from);
                        entry[r2] = (at.first < 0 ? d : at.first, s.Link, dist);
                        if (r2 == src)
                        {
                            float total = dist + K.Flat(pos - Level.Doors[s.Link].frame.position);
                            float volume = Mathf.Pow(0.7f, hop - 1) * Mathf.Clamp(1f - total / 45f, 0.15f, 1f);
                            int door = entry[r2].first;
                            return (true, Level.Inside(door, 0.3f) + Vector3.up * 1.3f, volume);
                        }
                        next.Add(r2);
                    }
                }
                frontier = next;
            }
            return (false, pos, 0f);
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
                SetFlag(kv.Key, DoorState.Knocked, false);
            }

            // Shut doors decide where they lead as living players walk up to them.
            foreach (var p in players)
            {
                if (p.Dead.Value) continue;
                int r = RoomOf(p);
                if (r < 0) continue;
                foreach (int d in Level.Rooms[r].doors)
                    if (Undecided(d) && K.Flat(p.Pos.Value - Level.Doors[d].frame.position) < K.DecideRadius) Decide(d);
            }

            // A door shut by a player holds from that side until they leave its room (or die, or go).
            foreach (var kv in shutBy.ToList())
            {
                var closer = PlayerOf(kv.Value);
                if (closer == null || closer.Dead.Value || RoomOf(closer) != Level.Doors[kv.Key].room) Unshut(kv.Key);
            }

            // Locks follow who is in the room behind each door. A lock clicks when it changes.
            var occ = Occupancy();
            for (int d = 0; d < Doors.Count; d++)
            {
                bool locked = LockedNow(d, occ);
                if (Doors[d].Has(DoorState.Locked) == locked) continue;
                SetFlag(d, DoorState.Locked, locked);
                if (!Doors[d].Has(DoorState.Open)) ClickFxRpc(d);
            }

            // Room rot.
            var occupied = new bool[Level.Rooms.Count];
            foreach (var p in players)
            {
                if (p.Dead.Value) continue;
                int r = RoomOf(p);
                if (r >= 0) occupied[r] = true;
            }
            for (int r = 0; r < occupied.Length; r++)
            {
                if (occupied[r]) rotTime[r] += dt;
                else rotTime[r] = 0f;
                wasOccupied[r] = occupied[r];
                float t = occupied[r] ? rotTime[r] : 0f;
                byte stage = (byte)(t >= K.RotRot ? 3 : t >= K.RotWrong ? 2 : t >= K.RotUnease ? 1 : 0);
                if (Rot[r] == stage) continue;
                if (stage == 2 && Level.Rooms[r].doors.Count > 0)
                    KnockFxRpc(Level.Rooms[r].doors[Random.Range(0, Level.Rooms[r].doors.Count)], 1, StyleHouse);
                if (stage == 3 && monster)
                {
                    // The house calls it: it comes to a door of this room and knocks.
                    monster.Summon(r);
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
                if (monster) monster.StopHunting();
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
                if (monster) monster.StopHunting();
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

        /// <summary>A door opens. Heard in both rooms it now joins.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        public void OpenFxRpc(int a, int b)
        {
            if (Level == null) return;
            if (a >= 0 && a < Level.Doors.Count) Sfx.Open(DoorSoundPos(a));
            if (b >= 0 && b < Level.Doors.Count) Sfx.Open(DoorSoundPos(b));
        }

        /// <summary>A door is eased shut.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        public void CreakFxRpc(int d)
        {
            if (Level != null && d >= 0 && d < Level.Doors.Count) Sfx.Creak(DoorSoundPos(d));
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void ClickFxRpc(int d)
        {
            if (Level != null && d >= 0 && d < Level.Doors.Count) Sfx.Click(DoorSoundPos(d));
        }

        /// <summary>Someone tried a locked door. Heard on both sides.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        public void RattleFxRpc(int d)
        {
            if (Level == null || d < 0 || d >= Level.Doors.Count) return;
            Sfx.Rattle(DoorSoundPos(d));
            int b = Doors.Count > d ? Doors[d].Link : -1;
            if (b >= 0 && b < Level.Doors.Count) Sfx.Rattle(DoorSoundPos(b));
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
