using Unity.Netcode;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// The Caller, as a red sphere. Host-only brain:
    /// - Every so often it bursts through a door into the biggest group and chases one player.
    ///   The only escape is to get through a door and shut it behind you, which also cuts you off from your friends.
    /// - It follows through doors that are left open.
    /// - It knocks on doors near players using the rhythm it has heard most.
    /// - Cranking a torch or slamming a door nearby draws it in.
    /// </summary>
    public class MonsterNet : NetworkBehaviour
    {
        public NetworkVariable<Vector3> Pos = new NetworkVariable<Vector3>(Vector3.zero);
        public NetworkVariable<bool> Hunting = new NetworkVariable<bool>(false);

        enum State { Idle, Chase }
        State state;
        ulong target;
        float arrival, caller, lost, pause;
        Vector3 wanderTo;
        Material mat;
        Light glow;

        public override void OnNetworkSpawn()
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            body.transform.localPosition = Vector3.up * 1.1f;
            body.transform.localScale = Vector3.one * 1.5f;
            mat = LevelBuilder.Mat(new Color(0.12f, 0.1f, 0.1f), 0.5f);
            mat.EnableKeyword("_EMISSION");
            body.GetComponent<Renderer>().sharedMaterial = mat;

            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * 1.1f;
            glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.15f, 0.1f);
            glow.range = 4f;
        }

        void Update()
        {
            if (IsServer) Tick();

            var p = Pos.Value;
            transform.position = (transform.position - p).sqrMagnitude > 9f ? p : Vector3.Lerp(transform.position, p, Time.deltaTime * 12f);
            bool hunting = Hunting.Value;
            mat.SetColor("_EmissionColor", hunting ? new Color(0.9f, 0.05f, 0.02f) * (1f + Mathf.Sin(Time.time * 10f) * 0.3f) : Color.black);
            glow.intensity = hunting ? 1.6f : 0.15f;
        }

        // =====================================================================================
        //  Host only
        // =====================================================================================

        House H => House.I;
        int Room => H.Level.RoomAt(Pos.Value);

        public void ResetRun(int room)
        {
            Pos.Value = H.Level.Rooms[room].center;
            state = State.Idle;
            Hunting.Value = false;
            arrival = Random.Range(K.FirstArrivalMin, K.FirstArrivalMax);
            caller = Random.Range(30f, 45f);
            pause = 0f;
            wanderTo = Pos.Value;
        }

        void Tick()
        {
            if (H == null || H.Level == null || H.Phase.Value != 0) return;
            float dt = Time.deltaTime;
            if (pause > 0f) { pause -= dt; return; }

            if (state == State.Chase) { Chase(dt); return; }

            int room = Room;
            if (K.Flat(wanderTo - Pos.Value) < 0.3f && room >= 0)
                wanderTo = H.Level.Rooms[room].center + new Vector3(Random.Range(-3.5f, 3.5f), 0f, Random.Range(-3.5f, 3.5f));
            Step(wanderTo, K.MonsterWander, dt);

            arrival -= dt;
            caller -= dt;
            if (arrival <= 0f)
            {
                var victim = H.PickHuntTarget();
                if (victim != null) Arrive(H.RoomOf(victim), victim.OwnerClientId);
                else arrival = 10f;
            }
            if (caller <= 0f)
            {
                caller = Random.Range(35f, 60f);
                H.MonsterKnock(room);
            }
        }

        void Step(Vector3 goal, float speed, float dt)
        {
            var p = Pos.Value;
            goal.y = p.y;
            Pos.Value = Vector3.MoveTowards(p, goal, speed * dt);
        }

        void StartChase(ulong who)
        {
            state = State.Chase;
            target = who;
            lost = 0f;
            Hunting.Value = true;
        }

        void Calm(float nextArrival)
        {
            state = State.Idle;
            Hunting.Value = false;
            arrival = nextArrival;
            wanderTo = Pos.Value;
        }

        /// <summary>Bursts through a door into <paramref name="room"/> and chases <paramref name="who"/>.</summary>
        public void Arrive(int room, ulong who)
        {
            if (state == State.Chase || room < 0) return;
            int door = H.BurstDoor(room, Room);
            Pos.Value = door >= 0 ? H.Level.Inside(door, 1.2f) : H.Level.Rooms[room].center;
            StartChase(who);
            H.MsgRpc("Something bursts through the door. RUN.", room);
            H.StingFxRpc(room);
        }

        /// <summary>A player answered the Caller's knock. It comes straight through.</summary>
        public void ComeThrough(int door, ulong who)
        {
            Pos.Value = H.Level.Inside(door, 1.0f);
            StartChase(who);
            int room = H.Level.Doors[door].room;
            H.MsgRpc("It wasn't who you thought.", room);
            H.StingFxRpc(room);
        }

        /// <summary>Noise in a room (cranking a torch). It comes if the noise is in its room or next door through an open doorway.</summary>
        public void Hear(int room, ulong who)
        {
            if (state == State.Chase || H.Phase.Value != 0) return;
            int mine = Room;
            if (mine < 0) return;
            bool near = room == mine;
            if (!near)
            {
                foreach (int d in H.Level.Rooms[mine].doors)
                {
                    var s = H.Doors[d];
                    if (s.Has(DoorState.Open) && s.Link >= 0 && H.Level.Doors[s.Link].room == room) { near = true; break; }
                }
            }
            if (!near) return;
            StartChase(who);
            H.StingFxRpc(room);
        }

        /// <summary>A slam: wakes it sooner, and draws it in if close.</summary>
        public void Disturb(int room, ulong who)
        {
            arrival -= 15f;
            Hear(room, who);
        }

        void Chase(float dt)
        {
            var t = H.PlayerOf(target);
            if (t == null || t.Dead.Value) { Calm(Random.Range(K.ArrivalMin, K.ArrivalMax)); return; }

            int mine = Room;
            int theirs = H.RoomOf(t);
            if (theirs == mine && mine >= 0)
            {
                lost = 0f;
                Step(t.Pos.Value, K.MonsterChase, dt);
                if (K.Flat(t.Pos.Value - Pos.Value) < 1.1f)
                {
                    H.Kill(target);
                    pause = 4f;
                    Calm(Random.Range(K.ArrivalMin, K.ArrivalMax));
                }
                return;
            }

            // Follow through an open door that leads to their room.
            int via = -1;
            if (mine >= 0)
            {
                foreach (int d in H.Level.Rooms[mine].doors)
                {
                    var s = H.Doors[d];
                    if (s.Has(DoorState.Open) && s.Link >= 0 && H.Level.Doors[s.Link].room == theirs) { via = d; break; }
                }
            }
            if (via < 0)
            {
                lost += dt;
                if (lost > 3f)
                {
                    if (theirs >= 0) H.MsgRpc("Behind the door, it goes quiet. It lost you.", theirs);
                    Calm(Random.Range(K.ArrivalMin, K.ArrivalMax));
                }
                return;
            }

            var frame = H.Level.Doors[via].frame;
            var goal = frame.position + frame.forward * 0.2f;
            Step(goal, K.MonsterChase, dt);
            if (K.Flat(goal - Pos.Value) < 0.3f)
                Pos.Value = H.Level.Inside(H.Doors[via].Link, 1.0f);
        }
    }
}
