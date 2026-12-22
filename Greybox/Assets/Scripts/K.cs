using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>Shared constants, greybox tuning and portal maths.</summary>
    public static class K
    {
        // Room geometry (metres)
        public const float Room = 10f, Half = 5f, Height = 3.5f, Wall = 0.2f, Spacing = 60f;
        public const float DoorW = 1.3f, DoorH = 2.3f;
        public const int RoomCount = 12, PieceCount = 3, StartPresence = 6;

        // Greybox tuning (seconds). Design targets live in KNOCK-master.md; some are shorter here for testing.
        public const float RotUnease = 45f, RotWrong = 90f, RotRot = 150f;
        public const float HouseAnswerMin = 15f, HouseAnswerMax = 30f;
        public const float KnockAnswerWindow = 12f, JamTime = 10f, SoftCloseTime = 2f, ListenTime = 1.2f;
        public const float ReunionApart = 20f;
        public const float FirstArrivalMin = 60f, FirstArrivalMax = 75f, ArrivalMin = 70f, ArrivalMax = 110f;

        // Movement (m/s)
        public const float Walk = 3.5f, Sprint = 6f, MonsterChase = 4.6f, MonsterWander = 1.2f;

        // Torch
        public const float BatteryDrain = 2.2f, CrankRate = 25f;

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
        public Vector3 center;
        public readonly List<int> doors = new List<int>();
        public RoomView view;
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

        /// <summary>Room containing this point, or -1 if it isn't inside one.</summary>
        public int RoomAt(Vector3 p)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Rooms.Count; i++)
            {
                float d = K.Flat(p - Rooms[i].center);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return bestDist <= K.Half + 1.5f ? best : -1;
        }

        public Vector3 Inside(int door, float distance)
        {
            var f = Doors[door].frame;
            return f.position + f.forward * distance;
        }

        public Vector3 Spawn(int room, int i)
        {
            float a = i * 1.4f;
            return Rooms[room].center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.6f + Vector3.up * 0.1f;
        }

        public void Destroy()
        {
            if (Root) Object.Destroy(Root);
        }
    }
}
