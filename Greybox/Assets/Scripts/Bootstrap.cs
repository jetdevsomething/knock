using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Starts automatically in any scene. Sets up networking and shows the Host / Join menu.
    /// The host runs the house; everyone else joins by IP address.
    /// </summary>
    public class Bootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<Bootstrap>() == null) new GameObject("KNOCK").AddComponent<Bootstrap>();
        }

        NetworkManager network;
        UnityTransport transport;
        string address = "127.0.0.1", port = "7777", status = "";
        Camera menuCamera;

        void Awake()
        {
            DontDestroyOnLoad(gameObject);

            menuCamera = new GameObject("Menu Camera").AddComponent<Camera>();
            menuCamera.clearFlags = CameraClearFlags.SolidColor;
            menuCamera.backgroundColor = Color.black;
            DontDestroyOnLoad(menuCamera.gameObject);

            var player = Resources.Load<GameObject>("Net/KnockPlayer");
            var monster = Resources.Load<GameObject>("Net/KnockMonster");
            var house = Resources.Load<GameObject>("Net/KnockHouse");
            if (player == null || monster == null || house == null)
            {
                status = "Network prefabs are missing. In Unity, choose KNOCK > Rebuild Network Prefabs, then press Play again.";
                return;
            }

            var go = new GameObject("NetworkManager");
            DontDestroyOnLoad(go);
            transport = go.AddComponent<UnityTransport>();
            network = go.AddComponent<NetworkManager>();
            if (network.NetworkConfig == null) network.NetworkConfig = new NetworkConfig();
            var config = network.NetworkConfig;
            config.NetworkTransport = transport;
            config.EnableSceneManagement = false; // the house is built from a seed, not loaded from a scene
            config.ConnectionApproval = false;
            config.PlayerPrefab = player;
            config.Prefabs.Add(new NetworkPrefab { Prefab = player });
            config.Prefabs.Add(new NetworkPrefab { Prefab = monster });
            config.Prefabs.Add(new NetworkPrefab { Prefab = house });

            network.OnServerStarted += () =>
            {
                var h = Instantiate(house);
                h.GetComponent<NetworkObject>().Spawn();
            };
            network.OnClientDisconnectCallback += id =>
            {
                if (network.IsServer || id != network.LocalClientId) return;
                status = "Disconnected from the host.";
                network.Shutdown();
                if (menuCamera) menuCamera.gameObject.SetActive(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            };
        }

        void OnGUI()
        {
            if (network != null && (network.IsClient || network.IsServer)) return;

            // Laid out for 720p and scaled up to the real screen.
            float scale = K.UiScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float sw = Screen.width / scale, sh = Screen.height / scale;

            var label = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            var title = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            var model = new GUIStyle(label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            model.normal.textColor = new Color(1f, 0.8f, 0.35f);
            var field = new GUIStyle(GUI.skin.textField) { fontSize = 18 };
            var button = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };

            float aw = Mathf.Min(640, sw - 20), ah = Mathf.Min(680, sh - 20);
            var area = new Rect(sw / 2f - aw / 2f, sh / 2f - ah / 2f, aw, ah);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("KNOCK — greybox", title);
            GUILayout.Space(4);

            // Which door model this build is testing.
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("DOOR MODEL BEING TESTED", label);
            GUILayout.Label(K.DoorModel, model);
            GUILayout.Label(K.DoorModelRules, label);
            GUILayout.EndVertical();
            GUILayout.Space(6);

            if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, label);
            if (network == null) { GUILayout.EndArea(); GUI.matrix = Matrix4x4.identity; return; }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Host address (for Join)", label, GUILayout.Width(230));
            address = GUILayout.TextField(address, field);
            GUILayout.Label("Port", label, GUILayout.Width(50));
            port = GUILayout.TextField(port, field, GUILayout.Width(80));
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            if (GUILayout.Button("Host a house", button, GUILayout.Height(44)))
            {
                if (ushort.TryParse(port, out var p))
                {
                    transport.SetConnectionData("127.0.0.1", p, "0.0.0.0");
                    status = network.StartHost() ? "" : "Couldn't start hosting. Is the port in use?";
                }
            }
            if (GUILayout.Button("Join", button, GUILayout.Height(44)))
            {
                if (ushort.TryParse(port, out var p))
                {
                    transport.SetConnectionData(address, p);
                    status = network.StartClient() ? "Connecting..." : "Couldn't start the connection.";
                }
            }

            GUILayout.Space(6);
            var hint = new GUIStyle(label) { fontSize = 16 };
            GUILayout.Label("One machine: Window > Multiplayer Play Mode, add players, press Play, " +
                            "then Host in the main window and Join in the others.\n" +
                            "Over a network: the host shares their IP address and opens UDP port " + port + ".", hint);
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }
    }
}
