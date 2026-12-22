using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Shared constants and portal maths. Tuning numbers come from <see cref="KnockSettings"/>
    /// (Assets/Resources/KnockSettings.asset), so they can be changed in the Inspector.
    /// </summary>
    public static class K
    {
        // Geometry (metres). Room prefabs are built to these door sizes, so they stay fixed.
        public const float Height = 3.5f, Wall = 0.2f, Spacing = 60f;
        public const float DoorW = 1.3f, DoorH = 2.3f;

        public static KnockSettings S => KnockSettings.I;

        public static int PieceCount => S.pieceCount;
        public static int StartPresence => S.startPresence;
        public static float RotUnease => S.rotUnease;
        public static float RotWrong => S.rotWrong;
        public static float RotRot => S.rotRot;
        public static float KnockAnswerWindow => S.knockAnswerWindow;
        public static float SoftCloseTime => S.softCloseTime;
        /// <summary>A shut door decides where it leads when a living player comes this close (metres).</summary>
        public static float DecideRadius => S.decideRadius;

        // The door model this build tests. Shown on the start screen.
        public const string DoorModel = "LOCK = SOMEONE'S BEHIND IT";
        public const string DoorModelRules =
            "- A shut door decides where it leads when you walk up to it, and keeps that.\n" +
            "- Empty room behind it: unlocked. Just open it.\n" +
            "- A player or the monster behind it: locked.\n" +
            "- Knock with Q. If someone knocks on your door, you can open it.\n" +
            "  Knock on the monster's door and it opens it.\n" +
            "- Closing a door re-rolls it at once. It never leads back to the room it just closed on.\n" +
            "- The lock clicks when someone arrives in or leaves the room behind it.";

        /// <summary>Scale for all on-screen text and HUD: 1 at 720p, 1.5 at 1080p, 2 at 1440p.</summary>
        public static float UiScale => Mathf.Max(1f, Screen.height / 720f);
        public static float ReunionApart => S.reunionApart;
        public static float RoamMin => S.roamEvery.x;
        public static float RoamMax => S.roamEvery.y;
        public static float MonsterKnockMin => S.knockEvery.x;
        public static float MonsterKnockMax => S.knockEvery.y;

        // Movement (m/s)
        public static float Walk => S.walk;
        public static float Sprint => S.sprint;
        public static float MonsterChase => S.chaseSpeed;
        public static float MonsterWander => S.wanderSpeed;
        /// <summary>Seconds the monster stands still after it appears or spots you, so you can turn and run.</summary>
        public static float MonsterWindup => S.windup;
        /// <summary>The monster's speed when it walks to a door to knock on it or open it (m/s).</summary>
        public static float MonsterWalk => S.doorWalkSpeed;
        public static float MonsterGiveUp => S.giveUpAfter;
        public static float MonsterRest => S.restAfterKill;

        // Torch
        public static float BatteryDrain => S.batteryDrain;
        public static float CrankRate => S.crankRate;

        public static readonly Quaternion Flip = Quaternion.Euler(0f, 180f, 0f);

        /// <summary>Maps a point that is near door <paramref name="from"/> to the matching point at its linked door.</summary>
        public static Vector3 MapPoint(Transform from, Transform to, Vector3 p) => to.TransformPoint(Flip * from.InverseTransformPoint(p));
        public static Quaternion MapRot(Transform from, Transform to, Quaternion q) => to.rotation * Flip * Quaternion.Inverse(from.rotation) * q;
        public static float MapYaw(Transform from, Transform to, float yaw) => yaw + to.eulerAngles.y - from.eulerAngles.y + 180f;

        public static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        public static void Shuffle<T>(IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    public class RoomDef
    {
        public int index;
        public bool foyer;
        /// <summary>The middle of its first floor area, at floor level.</summary>
        public Vector3 center;
        /// <summary>Walkable floor areas in world space (rooms are never rotated). Together they make the room's shape.</summary>
        public readonly List<Bounds> floor = new List<Bounds>();
        public readonly List<Vector3> spawns = new List<Vector3>();
        public readonly List<int> doors = new List<int>();
        public RoomView view;

        public bool Contains(Vector3 p, float margin = 0f)
        {
            foreach (var b in floor)
                if (p.x >= b.min.x - margin && p.x <= b.max.x + margin && p.z >= b.min.z - margin && p.z <= b.max.z + margin)
                    return true;
            return false;
        }

        public int AreaOf(Vector3 p, float margin = 0f)
        {
            for (int i = 0; i < floor.Count; i++)
            {
                var b = floor[i];
                if (p.x >= b.min.x - margin && p.x <= b.max.x + margin && p.z >= b.min.z - margin && p.z <= b.max.z + margin)
                    return i;
            }
            return -1;
        }
    }

    public class DoorDef
    {
        public int index, room, side;
        /// <summary>Sits in the middle of the doorway at floor level. Forward points into the room.</summary>
        public Transform frame;
        public DoorView view;
    }

    /// <summary>The geometry of one house. Built the same way on every machine from the seed.</summary>
    public class Level
    {
        public int Seed;
        public GameObject Root;
        public readonly List<RoomDef> Rooms = new List<RoomDef>();
        public readonly List<DoorDef> Doors = new List<DoorDef>();

        /// <summary>Room containing this point (its floor areas, plus 1.5 m for doorways), or -1 if it isn't inside one.</summary>
        public int RoomAt(Vector3 p)
        {
            for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Contains(p)) return i;
            for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Contains(p, 1.5f)) return i;
            return -1;
        }

        public Vector3 Inside(int door, float distance)
        {
            var f = Doors[door].frame;
            return f.position + f.forward * distance;
        }

        /// <summary>A spawn spot in the room: its marked spots in turn, or points around its centre if it has none.</summary>
        public Vector3 Spawn(int room, int i)
        {
            var r = Rooms[room];
            if (r.spawns.Count > 0) return r.spawns[((i % r.spawns.Count) + r.spawns.Count) % r.spawns.Count] + Vector3.up * 0.1f;
            float a = i * 1.4f;
            return r.center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.6f + Vector3.up * 0.1f;
        }

        /// <summary>A random point on the room's floor, at least <paramref name="margin"/> from the edge of its area.</summary>
        public Vector3 RandomPoint(int room, float margin, System.Random rng = null)
        {
            var r = Rooms[room];
            float Next() => rng != null ? (float)rng.NextDouble() : Random.value;
            var b = r.floor[Mathf.Min((int)(Next() * r.floor.Count), r.floor.Count - 1)];
            float mx = Mathf.Min(margin, b.extents.x * 0.9f), mz = Mathf.Min(margin, b.extents.z * 0.9f);
            return new Vector3(Mathf.Lerp(b.min.x + mx, b.max.x - mx, Next()), r.center.y, Mathf.Lerp(b.min.z + mz, b.max.z - mz, Next()));
        }

        /// <summary>
        /// Where to head next to get from <paramref name="from"/> to <paramref name="to"/> inside a room without
        /// walking through its walls: straight there if they share a floor area, otherwise via the overlap with
        /// the next area on the way (L, U and other shapes are made of overlapping areas).
        /// </summary>
        public Vector3 Toward(int room, Vector3 from, Vector3 to)
        {
            if (room < 0) return to;
            var r = Rooms[room];
            int a = r.AreaOf(from, 0.3f), b = r.AreaOf(to, 0.3f);
            if (a < 0 || b < 0 || r.floor.Count == 1) return to;
            foreach (var box in r.floor)
                if (Inside2D(box, from, 0.3f) && Inside2D(box, to, 0.3f)) return to;

            // Breadth-first search over overlapping areas.
            int n = r.floor.Count;
            var prev = new int[n];
            for (int i = 0; i < n; i++) prev[i] = -2;
            var queue = new Queue<int>();
            queue.Enqueue(a);
            prev[a] = -1;
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                if (c == b) break;
                for (int j = 0; j < n; j++)
                    if (prev[j] == -2 && Overlap(r.floor[c], r.floor[j], out _)) { prev[j] = c; queue.Enqueue(j); }
            }
            if (prev[b] == -2) return to;
            int step = b;
            while (prev[step] != a && prev[step] >= 0) step = prev[step];
            Overlap(r.floor[a], r.floor[step], out var mid);
            mid.y = from.y;
            return mid;
        }

        static bool Inside2D(Bounds b, Vector3 p, float m) =>
            p.x >= b.min.x - m && p.x <= b.max.x + m && p.z >= b.min.z - m && p.z <= b.max.z + m;

        static bool Overlap(Bounds a, Bounds b, out Vector3 centre)
        {
            float x0 = Mathf.Max(a.min.x, b.min.x), x1 = Mathf.Min(a.max.x, b.max.x);
            float z0 = Mathf.Max(a.min.z, b.min.z), z1 = Mathf.Min(a.max.z, b.max.z);
            centre = new Vector3((x0 + x1) / 2f, a.center.y, (z0 + z1) / 2f);
            return x0 <= x1 + 0.01f && z0 <= z1 + 0.01f;
        }

        public void Destroy()
        {
            if (Root) Object.Destroy(Root);
        }
    }
}
