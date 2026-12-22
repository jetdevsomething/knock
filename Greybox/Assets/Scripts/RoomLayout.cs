using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Put this on the root of a room prefab. The room's walls, floor, furniture and lamp are ordinary children;
    /// this marks what the game needs to know about them. Select the prefab to see the floor areas (green),
    /// doors (yellow arrows into the room) and spawn spots (cyan) in the Scene view.
    ///
    /// Rules for a room prefab:
    /// - Doors are empty child transforms at floor level in the middle of a doorway gap 1.3 m wide and 2.3 m high
    ///   (K.DoorW, K.DoorH), with their blue (forward) axis pointing INTO the room. Leave a straight piece of
    ///   wall at least 1.6 m wide around each one. The door leaf, portal and lock are added at runtime.
    /// - Floor areas are boxes (local space, only X and Z matter) that cover where you can walk. Overlapping
    ///   boxes make L, U and other shapes; the monster walks between them through their overlap. A round room
    ///   uses one box for its square.
    /// - Keep the room within about 25 m of its root, and the floor at y = 0.
    /// </summary>
    public class RoomLayout : MonoBehaviour
    {
        [Tooltip("The foyer: where players start and bring the relic back. Only the first room in the settings is used as the foyer.")]
        public bool foyer;
        [Tooltip("Doorways, in any order. Forward (blue axis) points into the room.")]
        public Transform[] doors = new Transform[0];
        [Tooltip("Walkable floor areas in local space. Overlap them to make L, U and other shapes.")]
        public Bounds[] floor = { new Bounds(Vector3.zero, new Vector3(10f, 0f, 10f)) };
        [Tooltip("Where players appear in this room (optional). Spots around the centre are used if empty.")]
        public Transform[] spawns = new Transform[0];
        [Tooltip("The room's lamp. It flickers as the room rots.")]
        public Light lamp;
        [Tooltip("Renderers that redden as the room rots (walls, usually).")]
        public Renderer[] rotTint = new Renderer[0];
        [Tooltip("Foyer only: where placed relic pieces appear.")]
        public Transform pedestal;
        [Tooltip("Where the room's number is painted on the floor (optional; the middle of the first floor area if empty).")]
        public Transform label;

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            var t = transform;
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.6f);
            foreach (var b in floor)
            {
                var c = t.TransformPoint(new Vector3(b.center.x, 0.02f, b.center.z));
                Gizmos.DrawWireCube(c, new Vector3(b.size.x, 0.04f, b.size.z));
            }
            Gizmos.color = Color.yellow;
            foreach (var d in doors)
            {
                if (d == null) continue;
                var p = d.position + Vector3.up * 0.05f;
                Gizmos.DrawLine(p - d.right * K.DoorW / 2f, p + d.right * K.DoorW / 2f);
                Gizmos.DrawLine(p, p + d.forward * 1.2f);
                Gizmos.DrawWireCube(d.position + Vector3.up * K.DoorH / 2f, new Vector3(0.05f, K.DoorH, 0.05f));
            }
            Gizmos.color = Color.cyan;
            foreach (var s in spawns) if (s != null) Gizmos.DrawWireSphere(s.position + Vector3.up * 0.3f, 0.3f);
        }
#endif
    }
}
