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
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            // Save once more from the asset itself, so the NetworkObject gets an id based on the saved prefab.
            var contents = PrefabUtility.LoadPrefabContents(path);
            PrefabUtility.SaveAsPrefabAsset(contents, path);
            PrefabUtility.UnloadPrefabContents(contents);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Debug.Log($"[KNOCK] Made {path} (network id {asset.GetComponent<NetworkObject>().PrefabIdHash})");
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
