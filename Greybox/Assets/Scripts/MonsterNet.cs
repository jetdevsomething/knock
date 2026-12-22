using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// The Caller, as a red sphere. Host-only brain. It moves through the house by these door rules:
    ///
    ///   Open door              walks through it, and sometimes closes it behind it
    ///   Shut, unlocked door    opens it and goes through, sometimes leaving it open
    ///   Locked by a player     can't open it, only knock (a living player behind it, or shut by a player)
    ///
    /// - Every so often it heads for one of its room's doors and goes through by those rules.
    /// - It knocks on doors leading to players, using the rhythm it has heard most, and waits there:
    ///   let it in and it comes after you. A room that has rotted all the way calls it to knock there.
    /// - Knock on a door into its room and it walks to that door, opens it and comes after you.
    /// - It chases anyone in its room, and follows through doors left open. Shut the door and it's cut off.
    /// - Cranking a torch or slamming a door in its room, or next door through an open doorway, draws it in.
    /// </summary>
    public class MonsterNet : NetworkBehaviour
    {
        public NetworkVariable<Vector3> Pos = new NetworkVariable<Vector3>(Vector3.zero);
        public NetworkVariable<bool> Hunting = new NetworkVariable<bool>(false);
        /// <summary>Who it's chasing while <see cref="Hunting"/>. That player hears the chase music.</summary>
        public NetworkVariable<ulong> Target = new NetworkVariable<ulong>(ulong.MaxValue);

        /// <summary>
        /// Idle: wanders its room. Chase: after a player. ToDoor: walking to a door of its room (see <see cref="Task"/>).
        /// AtDoor: knocked, and standing at the door waiting to be let in.
        /// </summary>
        enum State { Idle, Chase, ToDoor, AtDoor }
        /// <summary>Why it's going to a door: to go through it, to knock on it, or to open it for whoever knocked.</summary>
        enum Task { Roam, Knock, Answer }
        State state;
        ulong target;
        float roam, caller, lost, pause;
        Vector3 wanderTo;

        int taskDoor = -1;
        Task task;
        ulong taskWho;
        float waitUntil;
        /// <summary>The door it last came in through, so it doesn't turn straight back.</summary>
        int cameFrom = -1;
        /// <summary>While roaming: it has opened the door and will close it behind it once through.</summary>
        bool closeAfter;

        /// <summary>How far in front of a door it stands to knock on it or open it.</summary>
        const float DoorStand = 0.45f; // right behind it: whoever opens the door is face to face with it

        public override void OnNetworkSpawn()
        {
            BuildBody();
        }

        [Header("Look: set on the KnockMonster prefab")]
        [Tooltip("The bodies it can have (prefabs under Assets/Monsters). Each run the host picks one at random.")]
        public GameObject[] bodies;
        [Tooltip("How fast it turns, in degrees a second. High = it snaps to face where it's going.")]
        public float turnSpeed = 1440f;
        [Tooltip("Tallest a body may be, in metres. Taller ones are scaled down to fit (doorways are 2.3 m).)")]
        public float maxHeight = 2f;

        /// <summary>Which of <see cref="bodies"/> it has this run, chosen by the host.</summary>
        public NetworkVariable<int> Body = new NetworkVariable<int>(-1);
        /// <summary>The door it's walking to or waiting at, or -1. Standing there it faces the door, so whoever opens it meets its face.</summary>
        public NetworkVariable<int> FaceDoor = new NetworkVariable<int>(-1);

        Transform model;
        Animator animator;
        Component presentation;
        System.Reflection.MethodInfo playClip;
        string clip = "";
        float clipLock;
        Vector3 lastPos;
        float yaw;

        void BuildBody()
        {
            Body.OnValueChanged += (_, b) => ShowBody(b);
            if (IsServer) PickBody();
            else ShowBody(Body.Value);
            lastPos = transform.position;
        }

        /// <summary>Host: a random body, not the same as last run's when there's a choice.</summary>
        void PickBody()
        {
            if (bodies == null || bodies.Length == 0) return;
            int b = Random.Range(0, bodies.Length);
            if (bodies.Length > 1 && b == Body.Value) b = (b + 1 + Random.Range(0, bodies.Length - 1)) % bodies.Length;
            Body.Value = b;
            ShowBody(b);
        }

        void ShowBody(int b)
        {
            if (bodies == null || b < 0 || b >= bodies.Length || bodies[b] == null) return;
            if (model != null) Destroy(model.gameObject);
            model = Instantiate(bodies[b], transform).transform;
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.Euler(0f, yaw, 0f);
            FitHeight();
            animator = model.GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            // The pack's presentation script runs the spawn-in, glows and lights from the animator state.
            presentation = model.GetComponent("NSMonsterPresentation");
            playClip = presentation != null ? presentation.GetType().GetMethod("PlayClip") : null;
            clip = "";
            Play("SPAWN", 1.6f);
        }

        /// <summary>Scales the body down until it's no taller than <see cref=""maxHeight""/>, so it fits through doorways.</summary>
        void FitHeight()
        {
            model.localScale = Vector3.one;
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) if (!(r is ParticleSystemRenderer) && !(r is LineRenderer)) b.Encapsulate(r.bounds);
            float top = b.max.y - transform.position.y;
            if (top > maxHeight) model.localScale = Vector3.one * (maxHeight / top);
        }

        /// <summary>Plays one of the pack's clips: IDLE, WALK, CHASE, ATTACK, HIT_REACTION, DEATH, SPAWN, SPECIAL.
        /// A held clip (attack, spawn) plays out before walking or idling takes over again.</summary>
        void Play(string name, float hold = 0f)
        {
            if (animator == null || name == clip) return;
            clip = name;
            clipLock = hold;
            if (playClip != null) playClip.Invoke(presentation, new object[] { name });
            else animator.CrossFadeInFixedTime(name, 0.14f, 0, 0f);
        }

        /// <summary>Everyone: it lunges at whoever it just caught.</summary>
        [Rpc(SendTo.Everyone)]
        public void AttackFxRpc() { clip = ""; Play("ATTACK", 1.2f); }

        /// <summary>Turns (almost at once) to face where it's going; standing still, it faces the nearest living
        /// player in its room. Picks walk, chase or idle from how it moves.</summary>
        void Animate(bool hunting)
        {
            var moved = transform.position - lastPos;
            moved.y = 0f;
            float speed = Time.deltaTime > 0f ? moved.magnitude / Time.deltaTime : 0f;
            lastPos = transform.position;
            Vector3 look = Vector3.zero;
            int faceDoor = FaceDoor.Value;
            if (speed > 0.2f) look = moved;
            else if (faceDoor >= 0 && House.I != null && House.I.Level != null && faceDoor < House.I.Level.Doors.Count)
                look = -House.I.Level.Doors[faceDoor].frame.forward; // the door's forward points into the room
            else if (House.I != null && House.I.Level != null)
            {
                int room = House.I.Level.RoomAt(transform.position);
                float best = float.MaxValue;
                foreach (var p in FindObjectsByType<PlayerNet>(FindObjectsSortMode.None))
                {
                    if (p.Dead.Value || House.I.Level.RoomAt(p.transform.position) != room) continue;
                    var to = p.transform.position - transform.position;
                    to.y = 0f;
                    if (to.sqrMagnitude < best) { best = to.sqrMagnitude; look = to; }
                }
            }
            if (look.sqrMagnitude > 0.0001f)
                yaw = Mathf.MoveTowardsAngle(yaw, Quaternion.LookRotation(look).eulerAngles.y, turnSpeed * Time.deltaTime);
            if (model != null) model.localRotation = Quaternion.Euler(0f, yaw, 0f);

            if (clipLock > 0f) { clipLock -= Time.deltaTime; return; }
            Play(speed > 0.2f ? (hunting || speed > 3f ? "CHASE" : "WALK") : "IDLE");
        }
        void Update()
        {
            if (IsServer) Tick();

            var p = Pos.Value;
            transform.position = (transform.position - p).sqrMagnitude > 9f ? p : Vector3.Lerp(transform.position, p, Time.deltaTime * 12f);
            bool hunting = Hunting.Value;
            Animate(hunting);


            // Chase music for the player it's after, while they're alive.
            var me = LocalPlayer.I;
            bool chasingMe = hunting && House.I != null && House.I.Phase.Value == 0 && me != null && me.Net != null && !me.Net.Dead.Value && Target.Value == me.Net.OwnerClientId;
            if (chasingMe != musicOn)
            {
                musicOn = chasingMe;
                Sfx.Chase(chasingMe);
            }
        }

        bool musicOn;

        public override void OnNetworkDespawn()
        {
            if (musicOn) Sfx.Chase(false);
            musicOn = false;
        }

        // =====================================================================================
        //  Host only
        // =====================================================================================

        House H => House.I;
        public int Room => H != null && H.Level != null ? H.Level.RoomAt(Pos.Value) : -1;

        float NextRoam() => Random.Range(K.RoamMin, K.RoamMax);

        public void ResetRun(int room)
        {
            Pos.Value = H.Level.Rooms[room].center;
            Idle();
            Hunting.Value = false;
            Target.Value = ulong.MaxValue;
            roam = NextRoam();
            caller = Random.Range(K.MonsterKnockMin * 0.85f, K.MonsterKnockMax * 0.75f);
            pause = 0f;
            cameFrom = -1;
            PickBody(); // a new monster each run
        }

        void Tick()
        {
            if (H == null || H.Level == null || H.Phase.Value != 0) return;
            float dt = Time.deltaTime;
            if (pause > 0f) { pause -= dt; return; }

            if (state == State.Chase) { Chase(dt); return; }

            // Anyone in its room is seen, whatever it was doing.
            int room = Room;
            var seen = Spot(room);
            if (seen != null)
            {
                H.ClearMonsterKnocks();
                StartChase(seen.OwnerClientId);
                H.StingFxRpc(room);
                return;
            }

            switch (state)
            {
                case State.ToDoor: ToDoor(dt); return;
                case State.AtDoor: AtDoor(); return;
            }

            if (K.Flat(wanderTo - Pos.Value) < 0.3f && room >= 0)
                wanderTo = H.Level.RandomPoint(room, 1.2f);
            Step(wanderTo, K.MonsterWander, dt);

            roam -= dt;
            caller -= dt;
            if (caller <= 0f)
            {
                caller = Random.Range(K.MonsterKnockMin, K.MonsterKnockMax);
                int door = H.MonsterKnockDoor(room);
                if (door >= 0) { GoToDoor(door, Task.Knock, House.MonsterId); return; }
            }
            if (roam <= 0f && room >= 0)
            {
                roam = NextRoam();
                var doors = H.Level.Rooms[room].doors;
                var choices = doors.Where(d => d != cameFrom).ToList();
                if (choices.Count == 0) choices = doors.ToList();
                if (choices.Count > 0) GoToDoor(choices[Random.Range(0, choices.Count)], Task.Roam, House.MonsterId);
            }
        }

        /// <summary>
        /// A living player it can see: anyone in its room, or in a room through one of its open doorways within
        /// sight range (its distance to the doorway plus theirs from the far side).
        /// </summary>
        PlayerNet Spot(int room)
        {
            if (room < 0) return null;
            PlayerNet best = null;
            float bestDist = float.MaxValue;
            foreach (var pl in H.Players)
            {
                if (pl.Dead.Value) continue;
                int r = H.RoomOf(pl);
                if (r == room) return pl;
                foreach (int d in H.Level.Rooms[room].doors)
                {
                    var s = H.Doors[d];
                    if (!s.Has(DoorState.Open) || s.Link < 0 || H.Level.Doors[s.Link].room != r) continue;
                    float dist = K.Flat(H.Level.Doors[d].frame.position - Pos.Value) + K.Flat(pl.Pos.Value - H.Level.Doors[s.Link].frame.position);
                    if (dist < K.S.sightRange && dist < bestDist) { best = pl; bestDist = dist; }
                }
            }
            return best;
        }

        /// <summary>Moves toward <paramref name="goal"/>, going round the corners of L- and U-shaped rooms.</summary>
        void Step(Vector3 goal, float speed, float dt)
        {
            var p = Pos.Value;
            goal = H.Level.Toward(H.Level.RoomAt(p), p, goal);
            goal.y = p.y;
            Pos.Value = Vector3.MoveTowards(p, goal, speed * dt);
        }

        void Idle()
        {
            state = State.Idle;
            taskDoor = -1;
            FaceDoor.Value = -1;
            closeAfter = false;
            openedIt = false;
            wanderTo = Pos.Value;
        }

        // ---- doors ----

        void GoToDoor(int door, Task why, ulong who)
        {
            state = State.ToDoor;
            taskDoor = door;
            FaceDoor.Value = door;
            task = why;
            taskWho = who;
            closeAfter = false;
        }

        /// <summary>Walks to the door; once there, goes through, knocks, or opens it for whoever knocked.</summary>
        void ToDoor(float dt)
        {
            if (taskDoor < 0 || H.Level.Doors[taskDoor].room != Room) { Idle(); return; }
            var s = H.Doors[taskDoor];
            // Knocking and answering need a shut door; roaming can use an open one.
            if (task != Task.Roam && (s.Has(DoorState.Open) || s.Link < 0)) { Idle(); return; }

            var stand = H.Level.Inside(taskDoor, DoorStand);
            Step(stand, K.MonsterWalk, dt);
            if (K.Flat(stand - Pos.Value) > 0.1f) return;

            switch (task)
            {
                case Task.Roam: GoThrough(); return;
                case Task.Knock: Knock(); return;
                case Task.Answer: Answer(); return;
            }
        }

        /// <summary>At the door, roaming: through an open door; open a shut, unlocked one; knock on a locked one.</summary>
        void GoThrough()
        {
            int door = taskDoor;
            var s = H.Doors[door];
            if (s.Has(DoorState.Open) && s.Link >= 0)
            {
                int far = s.Link;
                // It opened this one itself a moment ago: shut it or not as it decided then. Otherwise, sometimes.
                bool close = openedIt ? closeAfter : Random.value < K.S.closeBehindChance;
                openedIt = false;
                Pos.Value = H.Level.Inside(far, 1.0f);
                cameFrom = far;
                Idle();
                if (close) H.MonsterClose(far, Random.value < K.S.slamChance);
                return;
            }
            if (H.MonsterCanOpen(door))
            {
                if (H.MonsterOpenDoor(door) < 0) { Idle(); return; }
                // Stands in the doorway a moment, then goes through on the next tick.
                closeAfter = Random.value >= K.S.leaveOpenChance;
                openedIt = true;
                pause = 0.6f;
                return;
            }
            // Locked by a player (or it leads nowhere): it tries the handle (heard on both sides), then knocks.
            if (H.Doors[door].Link >= 0)
            {
                if (rattledDoor != door)
                {
                    rattledDoor = door;
                    H.RattleFxRpc(door);
                    pause = 1.6f; // the rattle plays out; this runs again after, and knocks
                    return;
                }
                rattledDoor = -1;
                Knock();
            }
            else { rattledDoor = -1; Idle(); }
        }

        bool openedIt;
        /// <summary>The door whose handle it just tried; it knocks on it next.</summary>
        int rattledDoor = -1;

        void Knock()
        {
            if (!H.MonsterKnockOn(taskDoor)) { Idle(); return; }
            state = State.AtDoor;
            waitUntil = Time.time + K.KnockAnswerWindow;
            // Sometimes it won't wait for an answer.
            bargeAt = Random.value < K.S.bargeChance ? Time.time + Random.Range(K.S.bargeAfter.x, K.S.bargeAfter.y) : -1f;
        }

        float bargeAt = -1f;

        /// <summary>A player knocked on this door: it opens it and comes after them.</summary>
        void Answer()
        {
            int partner = H.MonsterOpen(taskDoor);
            if (partner < 0) { Idle(); return; }
            int theirs = H.Level.Doors[partner].room;
            H.MsgRpc("The door opens. It wasn't who you thought.", theirs);
            H.StingFxRpc(theirs);
            var victim = H.PlayerOf(taskWho);
            if (victim == null || victim.Dead.Value || H.RoomOf(victim) != theirs)
                victim = H.Players.FirstOrDefault(pl => !pl.Dead.Value && H.RoomOf(pl) == theirs);
            if (victim != null) StartChase(victim.OwnerClientId);
            else Idle();
        }

        /// <summary>Knocked, and waiting at the door. Letting it in is handled by <see cref="ComeThrough"/>.</summary>
        void AtDoor()
        {
            var s = H.Doors[taskDoor];
            if (!s.Has(DoorState.Open) && s.Link >= 0 && bargeAt > 0f && Time.time >= bargeAt && H.PlayerBehind(taskDoor))
            {
                Barge();
                return;
            }
            if (!s.Has(DoorState.Open) && s.Link >= 0 && Time.time < waitUntil) return;
            // Nobody let it in (or the door stopped leading anywhere): it gives up.
            H.ClearMonsterKnocks();
            Idle();
        }

        /// <summary>
        /// Nobody answered its knock in time: it slams the door wide open into their room and comes straight through,
        /// right in the doorway in front of whoever was making up their mind.
        /// </summary>
        void Barge()
        {
            bargeAt = -1f;
            H.ClearMonsterKnocks();
            int partner = H.MonsterOpen(taskDoor); // the leaf swings into their room, with a slam
            if (partner < 0) { Idle(); return; }
            int theirs = H.Level.Doors[partner].room;
            Pos.Value = H.Level.Inside(partner, 0.9f);
            cameFrom = partner;
            H.MsgRpc("The door bursts open.", theirs);
            H.StingFxRpc(theirs);
            var victim = H.Players.Where(pl => !pl.Dead.Value && H.RoomOf(pl) == theirs)
                .OrderBy(pl => K.Flat(pl.Pos.Value - Pos.Value)).FirstOrDefault();
            if (victim != null) StartChase(victim.OwnerClientId);
            else Idle();
        }

        /// <summary>A living player knocked on a door of the room it's in. It walks over and opens it.</summary>
        public void KnockedOn(int door, ulong who)
        {
            if (state == State.Chase || H.Level.Doors[door].room != Room) return;
            if (state == State.ToDoor && task == Task.Answer) return; // already on its way to open one
            if (state == State.AtDoor) H.ClearMonsterKnocks();
            GoToDoor(door, Task.Answer, who);
        }

        /// <summary>A player let in the Caller's knock through <paramref name="door"/>: it's right there, and it comes after them.</summary>
        public void ComeThrough(int door, ulong who)
        {
            int mine = H.Doors[door].Link;
            if (state == State.Chase || mine < 0 || H.Level.Doors[mine].room != Room) return;
            StartChase(who);
            int room = H.Level.Doors[door].room;
            H.MsgRpc("It wasn't who you thought.", room);
            H.StingFxRpc(room);
        }

        /// <summary>A room has rotted all the way: the house calls the monster to come and knock on it.</summary>
        public void Summon(int room)
        {
            if (state == State.Chase || state == State.AtDoor) return;
            int door = H.MonsterKnockDoor(Room, room);
            if (door >= 0) GoToDoor(door, Task.Knock, House.MonsterId);
        }

        // ---- hunting ----

        /// <summary>Starts hunting <paramref name="who"/>, after standing still for a moment so they can react.</summary>
        void StartChase(ulong who)
        {
            state = State.Chase;
            FaceDoor.Value = -1;
            taskDoor = -1;
            target = who;
            Target.Value = who;
            lost = 0f;
            Hunting.Value = true;
            pause = Mathf.Max(pause, K.MonsterWindup);
        }

        /// <summary>The run is over (escaped or everyone gone): stop hunting.</summary>
        public void StopHunting()
        {
            Idle();
            Hunting.Value = false;
            Target.Value = ulong.MaxValue;
        }

        void Calm()
        {
            Idle();
            Hunting.Value = false;
            roam = NextRoam();
        }

        /// <summary>Noise in a room (cranking a torch). It comes if the noise is in its room or next door through an open doorway.</summary>
        public void Hear(int room, ulong who)
        {
            if (state == State.Chase || H.Phase.Value != 0) return;
            int mine = Room;
            if (mine < 0) return;
            // Its room, or up to two rooms away through open doors.
            if (room != mine && H.OpenStep(mine, room, 2) < 0) return;
            H.ClearMonsterKnocks();
            StartChase(who);
            H.StingFxRpc(room);
        }

        /// <summary>A slam: it moves on sooner, and comes if close.</summary>
        public void Disturb(int room, ulong who)
        {
            roam = Mathf.Min(roam, 3f);
            Hear(room, who);
        }

        void Chase(float dt)
        {
            var t = H.PlayerOf(target);
            if (t == null || t.Dead.Value) { Calm(); return; }

            int mine = Room;
            int theirs = H.RoomOf(t);
            if (theirs == mine && mine >= 0)
            {
                lost = 0f;
                if (!Hunting.Value) Hunting.Value = true;
                Step(t.Pos.Value, K.MonsterChase, dt);
                if (K.Flat(t.Pos.Value - Pos.Value) < 1.1f)
                {
                    AttackFxRpc();
                    H.Kill(target);
                    // Anyone else in the room is next.
                    var next = H.Players.FirstOrDefault(pl => !pl.Dead.Value && H.RoomOf(pl) == mine);
                    if (next != null)
                    {
                        pause = 0f;
                        StartChase(next.OwnerClientId);
                    }
                    else
                    {
                        pause = K.MonsterRest;
                        Calm();
                    }
                }
                return;
            }

            // Follow through open doors, along any chain of them that leads to their room.
            int via = H.OpenStep(mine, theirs, 6);
            // Cut off behind a shut door: it stops hunting at once (the chase music stops), though it lingers a moment.
            if (Hunting.Value != via >= 0) Hunting.Value = via >= 0;
            if (via < 0)
            {
                lost += dt;
                if (lost > K.MonsterGiveUp)
                {
                    if (theirs >= 0) H.MsgRpc("Behind the door, it goes quiet. It lost you.", theirs);
                    Calm();
                }
                return;
            }

            lost = 0f;
            var frame = H.Level.Doors[via].frame;
            var goal = frame.position + frame.forward * 0.2f;
            Step(goal, K.MonsterChase, dt);
            if (K.Flat(goal - Pos.Value) < 0.3f)
            {
                cameFrom = H.Doors[via].Link;
                Pos.Value = H.Level.Inside(cameFrom, 1.0f);
            }
        }
    }
}
