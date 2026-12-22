using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Knock.EditorTools
{
    /// <summary>
    /// Makes the starter room prefabs (Assets/Rooms) and the settings asset (Assets/Resources/KnockSettings.asset).
    /// "Build Missing" never touches a prefab that already exists, so your edits are safe; "Rebuild" overwrites
    /// the starter prefabs with fresh copies. Rooms you add yourself are never touched.
    /// </summary>
    public static class RoomPrefabBuilder
    {
        const string RoomDir = "Assets/Rooms";
        const string MatDir = "Assets/Rooms/Materials";
        const string SettingsPath = "Assets/Resources/KnockSettings.asset";

        [MenuItem("KNOCK/Build Missing Starter Rooms and Settings")]
        public static void BuildMissing() => Build(false);

        [MenuItem("KNOCK/Rebuild Starter Rooms (overwrites them)")]
        public static void Rebuild() => Build(true);

        [MenuItem("KNOCK/Select Settings")]
        public static void SelectSettings()
        {
            var s = EnsureSettings();
            Selection.activeObject = s;
            EditorGUIUtility.PingObject(s);
        }

        /// <summary>Builds the starter rooms (all, or only missing ones) and lists them in the settings. Returns how many it wrote.</summary>
        public static int Build(bool overwrite)
        {
            Directory.CreateDirectory(RoomDir);
            Directory.CreateDirectory(MatDir);
            var settings = EnsureSettings();

            int written = 0;
            var made = new List<RoomLayout>();
            foreach (var spec in Specs())
            {
                string path = $"{RoomDir}/{spec.name}.prefab";
                if (overwrite || !File.Exists(path))
                {
                    var go = Make(spec);
                    PrefabUtility.SaveAsPrefabAsset(go, path);
                    Object.DestroyImmediate(go);
                    written++;
                }
                made.Add(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<RoomLayout>());
            }

            // Starter rooms go into the settings list if they aren't there; anything else in it is kept.
            var list = settings.rooms.Where(r => r != null).ToList();
            foreach (var r in made) if (!list.Contains(r)) list.Add(r);
            var foyer = made[0];
            list.Remove(foyer);
            if (!list.Any(r => r.foyer)) list.Insert(0, foyer);
            else if (!list[0].foyer) { var f = list.First(r => r.foyer); list.Remove(f); list.Insert(0, f); }
            settings.rooms = list.ToArray();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"KNOCK: {written} room prefab(s) written to {RoomDir}; {settings.rooms.Length} rooms in the house.");
            return written;
        }

        static KnockSettings EnsureSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<KnockSettings>(SettingsPath);
            if (s != null) return s;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            s = ScriptableObject.CreateInstance<KnockSettings>();
            AssetDatabase.CreateAsset(s, SettingsPath);
            return s;
        }

        // =====================================================================================
        //  Room descriptions
        // =====================================================================================

        /// <summary>A room: its outline (counter-clockwise seen from above), doors and floor areas.</summary>
        class Spec
        {
            public string name;
            public bool foyer;
            public Vector2[] outline;
            /// <summary>Doors: (edge index, distance along that edge from its first corner; negative = middle).</summary>
            public (int edge, float at)[] doors;
            public Rect[] floor;
            public Color wall = new Color(0.38f, 0.38f, 0.4f);
            public (Vector3 pos, Vector3 size)[] furniture = new (Vector3, Vector3)[0];
            public Vector2[] spawns = new Vector2[0];
            public Vector2? pedestal;
        }

        static Vector2[] Box(float w, float d) => new[] { new Vector2(-w / 2, -d / 2), new Vector2(w / 2, -d / 2), new Vector2(w / 2, d / 2), new Vector2(-w / 2, d / 2) };
        static Rect Area(float x0, float z0, float x1, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);
        static Vector2[] Circle(float r, int sides) =>
            Enumerable.Range(0, sides).Select(i => { float a = (i + 0.5f) / sides * Mathf.PI * 2f; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r; }).ToArray();
        static (Vector3, Vector3) F(float x, float z, float w, float h, float d) => (new Vector3(x, h / 2f, z), new Vector3(w, h, d));

        static IEnumerable<Spec> Specs()
        {
            // Edges of Box(): 0 = south (-Z), 1 = east (+X), 2 = north (+Z), 3 = west (-X).
            yield return new Spec
            {
                name = "Room_00_Foyer", foyer = true, outline = Box(10, 10),
                doors = new[] { (0, -1f), (1, -1f), (3, -1f) },
                floor = new[] { Area(-5, -5, 5, 5) },
                wall = new Color(0.45f, 0.37f, 0.3f),
                spawns = new[] { new Vector2(-1.5f, -1f), new Vector2(1.5f, -1f), new Vector2(-1.5f, -2.5f), new Vector2(1.5f, -2.5f) },
                pedestal = new Vector2(0, 2.5f),
            };
            yield return new Spec
            {
                name = "Room_01_Square", outline = Box(10, 10),
                doors = new[] { (0, -1f), (1, -1f), (2, -1f), (3, -1f) },
                floor = new[] { Area(-5, -5, 5, 5) },
                furniture = new[] { F(-3.6f, 3.6f, 1.6f, 0.9f, 1.6f), F(3.8f, -3.2f, 1.2f, 1.8f, 0.6f) },
            };
            yield return new Spec
            {
                name = "Room_02_L", wall = new Color(0.36f, 0.38f, 0.36f),
                outline = new[] { new Vector2(-6, -6), new Vector2(6, -6), new Vector2(6, 0), new Vector2(0, 0), new Vector2(0, 6), new Vector2(-6, 6) },
                doors = new[] { (0, 9f), (1, -1f), (4, -1f), (5, 9f) },
                floor = new[] { Area(-6, -6, 6, 0), Area(-6, -6, 0, 6) },
                furniture = new[] { F(-5.2f, 2.5f, 1f, 1.2f, 2.4f) },
            };
            yield return new Spec
            {
                name = "Room_03_U", wall = new Color(0.4f, 0.37f, 0.36f),
                outline = new[] { new Vector2(-7, -5), new Vector2(7, -5), new Vector2(7, 5), new Vector2(3, 5), new Vector2(3, 0), new Vector2(-3, 0), new Vector2(-3, 5), new Vector2(-7, 5) },
                doors = new[] { (0, -1f), (2, -1f), (6, -1f) },
                floor = new[] { Area(-7, -5, 7, 0), Area(-7, -5, -3, 5), Area(3, -5, 7, 5) },
                furniture = new[] { F(0, -0.7f, 3f, 0.9f, 0.8f) },
            };
            yield return new Spec
            {
                name = "Room_04_Round", wall = new Color(0.37f, 0.36f, 0.4f),
                outline = Circle(6f, 16),
                doors = new[] { (2, -1f), (7, -1f), (12, -1f) },
                floor = new[] { Area(-5.7f, -3f, 5.7f, 3f), Area(-3f, -5.7f, 3f, 5.7f) },
                furniture = new[] { F(0, 0, 1.4f, 0.8f, 1.4f) },
            };
            yield return new Spec
            {
                name = "Room_05_LongHall", wall = new Color(0.35f, 0.35f, 0.35f), outline = Box(4, 18),
                doors = new[] { (0, -1f), (2, -1f), (1, 13f) },
                floor = new[] { Area(-2, -9, 2, 9) },
                furniture = new[] { F(-1.6f, -2f, 0.6f, 1f, 1.6f) },
            };
            yield return new Spec
            {
                name = "Room_06_Closet", wall = new Color(0.33f, 0.31f, 0.3f), outline = Box(4, 4),
                doors = new[] { (0, -1f), (2, -1f) },
                floor = new[] { Area(-2, -2, 2, 2) },
                furniture = new[] { F(1.5f, 0f, 0.8f, 1.9f, 1.4f) },
            };
            yield return new Spec
            {
                name = "Room_07_T", wall = new Color(0.39f, 0.39f, 0.37f),
                outline = new[] { new Vector2(-2, -6), new Vector2(2, -6), new Vector2(2, 1), new Vector2(7, 1), new Vector2(7, 5), new Vector2(-7, 5), new Vector2(-7, 1), new Vector2(-2, 1) },
                doors = new[] { (0, -1f), (3, -1f), (5, -1f) },
                floor = new[] { Area(-2, -6, 2, 5), Area(-7, 1, 7, 5) },
                furniture = new[] { F(0, 4.3f, 2.4f, 1f, 0.8f) },
            };
            yield return new Spec
            {
                name = "Room_08_PillarHall", wall = new Color(0.34f, 0.34f, 0.37f), outline = Box(14, 12),
                doors = new[] { (0, 4f), (1, -1f), (2, 10f), (3, -1f) },
                floor = new[] { Area(-7, -6, 7, 6) },
                furniture = new[] { F(-3, -2.5f, 0.8f, K.Height, 0.8f), F(3, -2.5f, 0.8f, K.Height, 0.8f), F(-3, 2.5f, 0.8f, K.Height, 0.8f), F(3, 2.5f, 0.8f, K.Height, 0.8f) },
            };
            yield return new Spec
            {
                name = "Room_09_Octagon", wall = new Color(0.4f, 0.36f, 0.34f), outline = Circle(5.5f, 8),
                doors = new[] { (0, -1f), (2, -1f), (4, -1f), (6, -1f) },
                floor = new[] { Area(-5f, -2.2f, 5f, 2.2f), Area(-2.2f, -5f, 2.2f, 5f) },
            };
            yield return new Spec
            {
                name = "Room_10_Zigzag", wall = new Color(0.36f, 0.37f, 0.39f),
                outline = new[] { new Vector2(-6, -5), new Vector2(1, -5), new Vector2(1, 0), new Vector2(6, 0), new Vector2(6, 5), new Vector2(-1, 5), new Vector2(-1, 0), new Vector2(-6, 0) },
                doors = new[] { (0, 3f), (3, -1f), (4, 4f), (7, -1f) },
                floor = new[] { Area(-6, -5, 1, 0), Area(-1, 0, 6, 5) },
                furniture = new[] { F(-5.3f, -4.2f, 1f, 0.9f, 1f) },
            };
            yield return new Spec
            {
                name = "Room_11_Cross", wall = new Color(0.38f, 0.35f, 0.35f),
                outline = new[]
                {
                    new Vector2(-2, -7), new Vector2(2, -7), new Vector2(2, -2), new Vector2(7, -2), new Vector2(7, 2), new Vector2(2, 2),
                    new Vector2(2, 7), new Vector2(-2, 7), new Vector2(-2, 2), new Vector2(-7, 2), new Vector2(-7, -2), new Vector2(-2, -2),
                },
                doors = new[] { (0, -1f), (3, -1f), (6, -1f), (9, -1f) },
                floor = new[] { Area(-2, -7, 2, 7), Area(-7, -2, 7, 2) },
            };
        }

        // =====================================================================================
        //  Building one room
        // =====================================================================================

        static GameObject Make(Spec spec)
        {
            var root = new GameObject(spec.name);
            var layout = root.AddComponent<RoomLayout>();
            layout.foyer = spec.foyer;

            var wallMat = Material("Wall_" + spec.name.Substring(5), spec.wall);
            var floorMat = Material("Floor_" + spec.name.Substring(5), spec.wall * 0.55f);
            var furnMat = Material("Furniture", new Color(0.22f, 0.2f, 0.19f));

            // Floor and ceiling cover the outline's bounding rectangle; the parts outside the walls are never seen.
            var min = new Vector2(spec.outline.Min(p => p.x), spec.outline.Min(p => p.y));
            var max = new Vector2(spec.outline.Max(p => p.x), spec.outline.Max(p => p.y));
            var mid = (min + max) / 2f;
            var size = max - min + Vector2.one * (K.Wall * 2f);
            var geo = new GameObject("Geometry").transform;
            geo.SetParent(root.transform, false);
            Cube(geo, "Floor", new Vector3(mid.x, -0.1f, mid.y), new Vector3(size.x, 0.2f, size.y), Quaternion.identity, floorMat);
            Cube(geo, "Ceiling", new Vector3(mid.x, K.Height + 0.1f, mid.y), new Vector3(size.x, 0.2f, size.y), Quaternion.identity, floorMat);

            // Walls, edge by edge, with gaps and lintels for doors.
            var walls = new List<Renderer>();
            var doorTs = new List<Transform>();
            var doorsByEdge = spec.doors.GroupBy(d => d.edge).ToDictionary(g => g.Key, g => g.Select(d => d.at).ToList());
            int n = spec.outline.Length;
            for (int e = 0; e < n; e++)
            {
                var a = spec.outline[e];
                var b = spec.outline[(e + 1) % n];
                var a3 = new Vector3(a.x, 0f, a.y);
                var b3 = new Vector3(b.x, 0f, b.y);
                float len = Vector3.Distance(a3, b3);
                var dir = (b3 - a3) / len;
                var inward = Vector3.Cross(dir, Vector3.up);
                var rot = Quaternion.LookRotation(inward);

                var gaps = doorsByEdge.TryGetValue(e, out var list) ? list.Select(at => at < 0 ? len / 2f : at).OrderBy(x => x).ToList() : new List<float>();
                float hw = K.DoorW / 2f;
                float cursor = -K.Wall / 2f; // walls overlap at corners
                foreach (float at in gaps)
                {
                    WallPiece(geo, a3, dir, rot, cursor, at - hw, wallMat, walls);
                    // lintel
                    var lc = a3 + dir * at + Vector3.up * (K.DoorH + K.Height) / 2f;
                    walls.Add(Cube(geo, "Lintel", lc, new Vector3(K.DoorW, K.Height - K.DoorH, K.Wall), rot, wallMat));
                    cursor = at + hw;

                    var door = new GameObject("Door").transform;
                    door.SetParent(root.transform, false);
                    door.localPosition = a3 + dir * at;
                    door.localRotation = rot; // forward = into the room
                    doorTs.Add(door);
                }
                WallPiece(geo, a3, dir, rot, cursor, len + K.Wall / 2f, wallMat, walls);
            }

            foreach (var f in spec.furniture)
                Cube(geo, "Furniture", f.pos, f.size, Quaternion.identity, furnMat);

            layout.doors = doorTs.ToArray();
            layout.floor = spec.floor.Select(r => new Bounds(new Vector3(r.center.x, 0f, r.center.y), new Vector3(r.width, 0f, r.height))).ToArray();
            layout.rotTint = walls.ToArray();

            var spawns = new List<Transform>();
            foreach (var s in spec.spawns)
            {
                var t = new GameObject("Spawn").transform;
                t.SetParent(root.transform, false);
                t.localPosition = new Vector3(s.x, 0f, s.y);
                spawns.Add(t);
            }
            layout.spawns = spawns.ToArray();

            if (spec.pedestal.HasValue)
            {
                var p = spec.pedestal.Value;
                layout.pedestal = Cube(geo, "Pedestal", new Vector3(p.x, 0.5f, p.y), new Vector3(1.6f, 1f, 0.8f), Quaternion.identity, Material("Pedestal", new Color(0.25f, 0.2f, 0.16f))).transform;
            }

            // One lamp over the first floor area, big enough for the whole room.
            var first = spec.floor[0];
            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(root.transform, false);
            lampGo.transform.localPosition = new Vector3(first.center.x, K.Height - 0.3f, first.center.y);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = Mathf.Max(14f, (max - min).magnitude * 0.85f);
            lamp.intensity = spec.foyer ? 2.2f : 1.6f;
            lamp.color = new Color(1f, 0.85f, 0.65f);
            lamp.shadows = LightShadows.None;
            layout.lamp = lamp;

            var label = new GameObject("Label").transform;
            label.SetParent(root.transform, false);
            label.localPosition = new Vector3(first.center.x, 0f, first.center.y);
            layout.label = label;
            return root;
        }

        static void WallPiece(Transform parent, Vector3 a, Vector3 dir, Quaternion rot, float from, float to, Material mat, List<Renderer> walls)
        {
            float len = to - from;
            if (len < 0.01f) return;
            var c = a + dir * ((from + to) / 2f) + Vector3.up * K.Height / 2f;
            walls.Add(Cube(parent, "Wall", c, new Vector3(len, K.Height, K.Wall), rot, mat));
        }

        static Renderer Cube(Transform parent, string name, Vector3 pos, Vector3 size, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static Material Material(string name, Color c)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Standard")) { color = c };
            m.SetFloat("_Glossiness", 0.1f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
