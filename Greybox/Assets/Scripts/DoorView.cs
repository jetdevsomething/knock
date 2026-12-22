using UnityEngine;

namespace Knock
{
    /// <summary>A door leaf that swings into the room, a portal surface in the doorway, a chalk mark and an interaction box.</summary>
    public class DoorView : MonoBehaviour
    {
        public int index;
        public Renderer portal;
        Transform hinge;
        GameObject chalk;
        Material leafMat;
        static readonly Color LeafCol = new Color(0.36f, 0.24f, 0.16f);
        static readonly Color KnockCol = new Color(0.6f, 0.42f, 0.25f);
        float yaw, flash;
        bool open, knocked;

        public static DoorView Create(Transform frame, int index)
        {
            var v = frame.gameObject.AddComponent<DoorView>();
            v.index = index;
            v.leafMat = LevelBuilder.Mat(LeafCol, 0.2f);

            v.hinge = new GameObject("Hinge").transform;
            v.hinge.SetParent(frame, false);
            v.hinge.localPosition = new Vector3(-K.DoorW / 2f, 0f, K.Wall / 2f + 0.05f);
            LevelBuilder.Box(v.hinge, new Vector3(K.DoorW / 2f, K.DoorH / 2f, 0f), new Vector3(K.DoorW - 0.04f, K.DoorH - 0.02f, 0.08f), v.leafMat, "Leaf");
            LevelBuilder.Box(v.hinge, new Vector3(K.DoorW - 0.15f, 1.0f, 0.07f), Vector3.one * 0.08f, LevelBuilder.Mat(new Color(0.66f, 0.52f, 0.23f), 0.6f), "Knob", false);

            v.chalk = new GameObject("Chalk");
            v.chalk.transform.SetParent(v.hinge, false);
            v.chalk.transform.localPosition = new Vector3(K.DoorW / 2f, 1.55f, 0.05f);
            var chalkMat = LevelBuilder.Mat(new Color(0.9f, 0.88f, 0.82f));
            LevelBuilder.Box(v.chalk.transform, Vector3.zero, new Vector3(0.5f, 0.05f, 0.01f), chalkMat, "A", false).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            LevelBuilder.Box(v.chalk.transform, Vector3.zero, new Vector3(0.5f, 0.05f, 0.01f), chalkMat, "B", false).transform.localRotation = Quaternion.Euler(0f, 0f, -45f);
            v.chalk.SetActive(false);

            // Shows the linked room while the door is open. Sits just outside the wall.
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Portal";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(frame, false);
            quad.transform.localPosition = new Vector3(0f, K.DoorH / 2f, -(K.Wall / 2f + 0.02f));
            quad.transform.localScale = new Vector3(K.DoorW, K.DoorH, 1f);
            v.portal = quad.GetComponent<Renderer>();
            v.portal.sharedMaterial = new Material(Shader.Find("KNOCK/Portal"));
            v.portal.enabled = false;

            var interact = new GameObject("Interact");
            interact.transform.SetParent(frame, false);
            interact.transform.localPosition = new Vector3(0f, K.DoorH / 2f, 0.25f);
            var box = interact.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(K.DoorW, K.DoorH, 0.7f);
            return v;
        }

        public void Apply(DoorState s)
        {
            open = s.Has(DoorState.Open);
            knocked = s.Has(DoorState.Knocked);
            if (chalk.activeSelf != s.Has(DoorState.Chalk)) chalk.SetActive(s.Has(DoorState.Chalk));
        }

        void Update()
        {
            yaw = Mathf.MoveTowards(yaw, open ? -95f : 0f, Time.deltaTime * (open ? 220f : 320f));
            hinge.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (knocked)
            {
                flash += Time.deltaTime;
                leafMat.color = Color.Lerp(LeafCol, KnockCol, 0.5f + 0.5f * Mathf.Sin(flash * 6f));
            }
            else if (flash > 0f)
            {
                flash = 0f;
                leafMat.color = LeafCol;
            }
        }
    }
}
