using Unity.Netcode;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// A player as everyone sees them: a coloured capsule with a torch. The owner moves it (see
    /// <see cref="LocalPlayer"/>) and writes its position; the host decides who is dead.
    /// </summary>
    public class PlayerNet : NetworkBehaviour
    {
        public NetworkVariable<Vector3> Pos = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<float> Yaw = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Looking up (negative) or down (positive), in degrees: tilts this player's torch on other screens.</summary>
        public NetworkVariable<float> Pitch = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<bool> TorchOn = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<bool> Dead = new NetworkVariable<bool>(false);
        public NetworkVariable<int> Presence = new NetworkVariable<int>(6); // set from the settings when a run starts

        Material bodyMat;
        Color colour;
        Light torch;
        TextMesh label;
        Renderer[] bodyParts;
        bool shown = true;

        public string Name => "P" + (OwnerClientId + 1);

        /// <summary>The layer your own body is on: lamps light it and it casts shadows, your torch skips it.</summary>
        public const int OwnBodyLayer = 30;

        /// <summary>Where the eyes are. The local player's camera sits here.</summary>
        public Transform Eye { get; private set; }
        /// <summary>The torch, under <see cref="Eye"/>. For the local player it moves onto the camera, keeping its offset from the eye.</summary>
        public Light Torch => torch;

        /// <summary>Every player in the game, on every machine (the host's player list exists only on the host).</summary>
        public static readonly System.Collections.Generic.List<PlayerNet> All = new System.Collections.Generic.List<PlayerNet>();

        public override void OnNetworkDespawn() { All.Remove(this); base.OnNetworkDespawn(); }

        public override void OnNetworkSpawn()
        {
            if (!All.Contains(this)) All.Add(this);
            colour = Color.HSVToRGB((OwnerClientId * 0.27f + 0.1f) % 1f, 0.6f, 0.9f);

            // The prefab (Resources/Net/KnockPlayer) holds Body, Face, Eye and Eye/Torch: edit them there.
            // Anything missing is made here with the defaults.
            var body = transform.Find("Body");
            if (body == null)
            {
                body = GameObject.CreatePrimitive(PrimitiveType.Capsule).transform;
                body.name = "Body";
                Destroy(body.GetComponent<Collider>());
                body.SetParent(transform, false);
                body.localPosition = new Vector3(0f, 0.9f, 0f);
                body.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            }
            bodyMat = LevelBuilder.Mat(colour);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;
            if (transform.Find("Face") == null)
                LevelBuilder.Box(transform, new Vector3(0f, 1.55f, 0.33f), new Vector3(0.3f, 0.12f, 0.12f), LevelBuilder.Mat(Color.black), "Face", false);

            Eye = transform.Find("Eye");
            if (Eye == null)
            {
                Eye = new GameObject("Eye").transform;
                Eye.SetParent(transform, false);
                Eye.localPosition = new Vector3(0f, 1.6f, 0f);
            }
            var torchT = Eye.Find("Torch");
            torch = torchT != null ? torchT.GetComponent<Light>() : null;
            if (torch == null)
            {
                var torchGo = new GameObject("Torch");
                torchGo.transform.SetParent(Eye, false);
                torchGo.transform.localPosition = new Vector3(0.03f, -0.05f, 0f);
                torch = torchGo.AddComponent<Light>();
                torch.type = LightType.Spot;
                torch.spotAngle = 55f;
                torch.range = 18f;
                torch.intensity = 2.2f;
                torch.color = new Color(1f, 0.95f, 0.82f);
                torch.shadows = LightShadows.Soft;
            }
            torch.enabled = false;

            label = LevelBuilder.Text(transform, new Vector3(0f, 2.15f, 0f), Name, 0.035f, colour);
            bodyParts = GetComponentsInChildren<Renderer>();

            if (IsOwner)
            {
                label.gameObject.SetActive(false);
                // Your own body sits around your camera: you don't see it, but it still casts a shadow
                // from the room lamps. It's on its own layer, which your torch ignores, so it doesn't
                // throw its shape into your own beam.
                foreach (var r in GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    r.gameObject.layer = OwnBodyLayer;
                }
                gameObject.AddComponent<LocalPlayer>().Init(this);
            }
            else
            {
                // Someone else: their torch sits inside their own head, so their face and body would shadow
                // the whole beam. Seen from here it shines from just in front of their face instead.
                torch.transform.localPosition += Vector3.forward * 0.45f;
            }
            Dead.OnValueChanged += (_, dead) =>
            {
                if (IsOwner) Hud.Push(dead
                    ? "You died. You can still knock (Q) while your presence lasts, and drift through doors (E). Nobody alive can hear you speak."
                    : "You're back.");
            };
        }

        void Update()
        {
            if (!IsOwner)
            {
                var p = Pos.Value;
                transform.position = (transform.position - p).sqrMagnitude > 9f ? p : Vector3.Lerp(transform.position, p, Time.deltaTime * 15f);
                transform.rotation = Quaternion.Euler(0f, Yaw.Value, 0f);
                if (Eye != null) Eye.localRotation = Quaternion.Slerp(Eye.localRotation, Quaternion.Euler(Pitch.Value, 0f, 0f), Time.deltaTime * 15f);
                torch.enabled = TorchOn.Value && !Dead.Value;
                if (LocalPlayer.I != null && LocalPlayer.I.CameraTransform != null)
                    label.transform.rotation = Quaternion.LookRotation(label.transform.position - LocalPlayer.I.CameraTransform.position);

                // Dead players are ghosts: only other dead players can see them.
                bool show = !Dead.Value || (LocalPlayer.I != null && LocalPlayer.I.Net.Dead.Value);
                if (show != shown)
                {
                    shown = show;
                    foreach (var r in bodyParts) r.enabled = show;
                }
            }
            if (bodyMat) bodyMat.color = Dead.Value ? new Color(0.35f, 0.4f, 0.55f) : colour;
        }

        [Rpc(SendTo.Owner)]
        public void TeleportRpc(Vector3 position, float yaw)
        {
            if (TryGetComponent<LocalPlayer>(out var local)) local.Teleport(position, yaw);
        }
    }
}
