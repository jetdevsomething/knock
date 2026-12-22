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

            var area = new Rect(Screen.width / 2f - 220, Screen.height / 2f - 210, 440, 420);
            GUILayout.BeginArea(area, GUI.skin.box);
            var title = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            GUILayout.Label("KNOCK — greybox", title);
            GUILayout.Space(6);
            if (!string.IsNullOrEmpty(status)) GUILayout.Label(status);
            if (network == null) { GUILayout.EndArea(); return; }

            GUILayout.Label("Host address (for Join)");
            address = GUILayout.TextField(address);
            GUILayout.Label("Port");
            port = GUILayout.TextField(port);
            GUILayout.Space(8);

            if (GUILayout.Button("Host a house", GUILayout.Height(38)))
            {
                if (ushort.TryParse(port, out var p))
                {
                    transport.SetConnectionData("127.0.0.1", p, "0.0.0.0");
                    status = network.StartHost() ? "" : "Couldn't start hosting. Is the port in use?";
                }
            }
            if (GUILayout.Button("Join", GUILayout.Height(38)))
            {
                if (ushort.TryParse(port, out var p))
                {
                    transport.SetConnectionData(address, p);
                    status = network.StartClient() ? "Connecting..." : "Couldn't start the connection.";
                }
            }

            GUILayout.Space(8);
            GUILayout.Label("Testing on one machine: open Window > Multiplayer Play Mode, add players, " +
                            "press Play, then Host in the main window and Join in the others.\n\n" +
                            "Playing over a network: the host shares their IP address and opens UDP port " + port + ".");
            GUILayout.EndArea();
        }
    }
}
