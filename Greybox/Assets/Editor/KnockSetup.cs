using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Knock.EditorTools
{
    /// <summary>
    /// Makes the three network prefabs (player, monster, house) and the greybox scene.
    /// Runs by itself the first time the project opens; also under the KNOCK menu.
    /// </summary>
    [InitializeOnLoad]
    public static class KnockSetup
    {
        const string PrefabDir = "Assets/Resources/Net";
        const string ScenePath = "Assets/Scenes/Greybox.unity";

        static KnockSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(PrefabDir + "/KnockPlayer.prefab")) BuildPrefabs();
                if (!File.Exists(ScenePath)) CreateScene();
            };
        }

        [MenuItem("KNOCK/Rebuild Network Prefabs")]
        public static void BuildPrefabs()
        {
            Directory.CreateDirectory(PrefabDir);
            Make<PlayerNet>("KnockPlayer");
            Make<MonsterNet>("KnockMonster");
            Make<House>("KnockHouse");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void Make<T>(string name) where T : Component
        {
            string path = $"{PrefabDir}/{name}.prefab";
            var go = new GameObject(name);
            go.AddComponent<NetworkObject>();
            go.AddComponent<T>();
            if (typeof(T) == typeof(PlayerNet)) AddPlayerRig(go);
            if (typeof(T) == typeof(MonsterNet)) BuildMonsterBody(go);
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            // Save once more from the asset itself, so the NetworkObject gets an id based on the saved prefab.
            var contents = PrefabUtility.LoadPrefabContents(path);
            PrefabUtility.SaveAsPrefabAsset(contents, path);
            PrefabUtility.UnloadPrefabContents(contents);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Debug.Log($"[KNOCK] Made {path} (network id {asset.GetComponent<NetworkObject>().PrefabIdHash})");
        }

        /// <summary>
        /// The player's look, as editable children: Body (capsule), Face, Eye (where the camera sits) and
        /// Eye/Torch (the torch light; its offset from the eye is kept when it moves onto the camera).
        /// Parts that already exist are left alone.
        /// </summary>
        public static void AddPlayerRig(GameObject root)
        {
            var t = root.transform;
            if (t.Find("Body") == null)
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Body";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(t, false);
                body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            }
            if (t.Find("Face") == null)
            {
                var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
                face.name = "Face";
                Object.DestroyImmediate(face.GetComponent<Collider>());
                face.transform.SetParent(t, false);
                face.transform.localPosition = new Vector3(0f, 1.55f, 0.33f);
                face.transform.localScale = new Vector3(0.3f, 0.12f, 0.12f);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(PrefabDir + "/PlayerFace.mat");
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Standard")) { color = Color.black };
                    AssetDatabase.CreateAsset(mat, PrefabDir + "/PlayerFace.mat");
                }
                face.GetComponent<Renderer>().sharedMaterial = mat;
            }
            var eye = t.Find("Eye");
            if (eye == null)
            {
                eye = new GameObject("Eye").transform;
                eye.SetParent(t, false);
                eye.localPosition = new Vector3(0f, 1.6f, 0f);
            }
            if (eye.Find("Torch") == null)
            {
                var torch = new GameObject("Torch").AddComponent<Light>();
                torch.transform.SetParent(eye, false);
                torch.transform.localPosition = new Vector3(0.03f, -0.05f, 0f);
                torch.type = LightType.Spot;
                torch.spotAngle = 55f;
                torch.range = 18f;
                torch.intensity = 2.2f;
                torch.color = new Color(1f, 0.95f, 0.82f);
                torch.shadows = LightShadows.Soft;
                torch.enabled = false;
            }
        }

        const string PackDir = "Assets/RikhiStudio/NightmareStalkers/Characters";
        const string BodyDir = "Assets/Monsters";

        /// <summary>
        /// Makes a body prefab for every PSX Nightmare Stalkers creature and appearance except the Moth Widow (NS08)
        /// in Assets/Monsters: the pack's model, animator and presentation, with its own AI, combat, health and
        /// navigation taken off (our MonsterNet moves it). Then lists them on the KnockMonster prefab, which picks one
        /// at random each run. Run it again after updating the pack.
        /// </summary>
        [MenuItem("KNOCK/Rebuild Monster Bodies From Pack")]
        public static void RebuildMonsterBody()
        {
            Directory.CreateDirectory(BodyDir);
            var made = new System.Collections.Generic.List<GameObject>();
            for (int n = 1; n <= 7; n++)
                foreach (var look in new[] { "Default", "Corrupted" })
                {
                    string id = "NS0" + n;
                    var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackDir}/{id}/Prefabs/RS_{id}_{look}.prefab");
                    if (src == null) { Debug.LogWarning($"[KNOCK] Missing {id} {look} in the pack."); continue; }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
                    // Their AI first: it requires the others.
                    foreach (var type in new[] { "NSMonsterBrain", "NSMonsterCombat", "NSMonsterHealth", "NSMonsterNavMeshInstance" })
                        foreach (var c in go.GetComponentsInChildren<Component>(true))
                            if (c != null && c.GetType().Name == type) Object.DestroyImmediate(c);
                    foreach (var c in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) Object.DestroyImmediate(c);
                    foreach (var c in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(c);
                    foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    var an = go.GetComponentInChildren<Animator>(true);
                    if (an != null) an.applyRootMotion = false;
                    string path = $"{BodyDir}/Monster_{id}_{look}.prefab";
                    made.Add(PrefabUtility.SaveAsPrefabAsset(go, path));
                    Object.DestroyImmediate(go);
                }

            string monsterPath = PrefabDir + "/KnockMonster.prefab";
            var root = PrefabUtility.LoadPrefabContents(monsterPath);
            BuildMonsterBody(root, made.ToArray());
            PrefabUtility.SaveAsPrefabAsset(root, monsterPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[KNOCK] {made.Count} monster bodies in {BodyDir}, listed on {monsterPath}.");
        }

        public static void BuildMonsterBody(GameObject root, GameObject[] bodies = null)
        {
            // Earlier placeholder bodies, made in code or by this menu.
            foreach (var name in new[] { "Body", "Glow" })
            {
                var old = root.transform.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var net = root.GetComponent<MonsterNet>();
            if (bodies != null) net.bodies = bodies;
            EditorUtility.SetDirty(net);
        }
        /// <summary>Adds the editable rig (body, face, eye, torch) to the existing player prefab, keeping its network id.</summary>
        [MenuItem("KNOCK/Add Rig to Player Prefab")]
        public static void AddRigToPlayerPrefab()
        {
            string path = PrefabDir + "/KnockPlayer.prefab";
            var contents = PrefabUtility.LoadPrefabContents(path);
            AddPlayerRig(contents);
            PrefabUtility.SaveAsPrefabAsset(contents, path);
            PrefabUtility.UnloadPrefabContents(contents);
            Debug.Log("[KNOCK] Player prefab has Body, Face, Eye and Eye/Torch: " + path);
        }

        [MenuItem("KNOCK/Create Greybox Scene")]
        public static void CreateScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("[KNOCK] Made " + ScenePath);
        }

        /// <summary>For command-line setup: Unity.exe -batchmode -executeMethod Knock.EditorTools.KnockSetup.Batch -quit</summary>
        public static void Batch()
        {
            BuildPrefabs();
            CreateScene();
            Debug.Log("[KNOCK] Setup finished");
        }
    }
}
