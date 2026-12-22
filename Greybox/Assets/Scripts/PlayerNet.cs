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
        public NetworkVariable<bool> TorchOn = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<bool> Dead = new NetworkVariable<bool>(false);
        public NetworkVariable<int> Presence = new NetworkVariable<int>(K.StartPresence);

        Material bodyMat;
        Color colour;
        Light torch;
        TextMesh label;

        public string Name => "P" + (OwnerClientId + 1);

        public override void OnNetworkSpawn()
        {
            colour = Color.HSVToRGB((OwnerClientId * 0.27f + 0.1f) % 1f, 0.6f, 0.9f);

            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(capsule.GetComponent<Collider>());
            capsule.transform.SetParent(transform, false);
            capsule.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            capsule.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            bodyMat = LevelBuilder.Mat(colour);
            capsule.GetComponent<Renderer>().sharedMaterial = bodyMat;
            LevelBuilder.Box(transform, new Vector3(0f, 1.55f, 0.33f), new Vector3(0.3f, 0.12f, 0.12f), LevelBuilder.Mat(Color.black), "Face", false);

            var torchGo = new GameObject("Torch");
            torchGo.transform.SetParent(transform, false);
            torchGo.transform.localPosition = new Vector3(0.2f, 1.4f, 0.4f);
            torch = torchGo.AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.spotAngle = 55f;
            torch.range = 16f;
            torch.intensity = 2f;
            torch.color = new Color(1f, 0.95f, 0.82f);
            torch.enabled = false;

            label = LevelBuilder.Text(transform, new Vector3(0f, 2.15f, 0f), Name, 0.035f, colour);

            if (IsOwner)
            {
                label.gameObject.SetActive(false);
                // Your own body would sit in front of your camera: keep its shadow, hide the mesh.
                foreach (var r in GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                torch.gameObject.SetActive(false); // the local player's torch lives on their camera
                gameObject.AddComponent<LocalPlayer>().Init(this);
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
                torch.enabled = TorchOn.Value && !Dead.Value;
                if (LocalPlayer.I != null && LocalPlayer.I.CameraTransform != null)
                    label.transform.rotation = Quaternion.LookRotation(label.transform.position - LocalPlayer.I.CameraTransform.position);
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
