using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>Builds grey cube rooms with door holes. Uses only the seed, so every player gets the same house.</summary>
    public static class LevelBuilder
    {
        static Shader standard, text3D;
        static Font font;

        public static Font Font => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static Material Mat(Color c, float gloss = 0.1f)
        {
            if (standard == null) standard = Shader.Find("Standard");
            var m = new Material(standard) { color = c };
            m.SetFloat("_Glossiness", gloss);
            return m;
        }

        public static Material Glow(Color c, float strength)
        {
            var m = Mat(c);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * strength);
            return m;
        }

        public static GameObject Box(Transform parent, Vector3 localPos, Vector3 size, Material mat, string name = "Box", bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>3D text that is hidden by walls (Unity's default font material draws through everything).</summary>
        public static TextMesh Text(Transform parent, Vector3 localPos, string text, float size, Color color)
        {
            if (text3D == null) text3D = Shader.Find("KNOCK/Text3D");
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = Font;
            tm.text = text;
            tm.fontSize = 96;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            var mat = new Material(text3D != null ? text3D : Font.material.shader) { mainTexture = Font.material.mainTexture };
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return tm;
        }

        public static Level Build(int seed)
        {
            var level = new Level { Seed = seed, Root = new GameObject("House " + seed) };
            var rng = new System.Random(seed);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.21f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.025f;
            RenderSettings.fogColor = Color.black;

            for (int i = 0; i < K.RoomCount; i++)
            {
                var room = new RoomDef
                {
                    index = i,
                    foyer = i == 0,
                    center = new Vector3((i % 4) * K.Spacing, 0f, (i / 4) * K.Spacing),
                };
                level.Rooms.Add(room);

                int count = room.foyer ? 3 : rng.Next(2, 5);
                var sides = new List<int> { 0, 1, 2, 3 };
                K.Shuffle(sides, rng);
                sides = sides.GetRange(0, count);
                sides.Sort();
                BuildRoom(level, room, sides, rng);
            }
            return level;
        }

        static void BuildRoom(Level level, RoomDef room, List<int> doorSides, System.Random rng)
        {
            var go = new GameObject(room.foyer ? "Foyer" : "Room " + room.index);
            go.transform.SetParent(level.Root.transform, false);
            go.transform.position = room.center;
            var t = go.transform;

            float shade = 0.3f + (float)rng.NextDouble() * 0.14f;
            Color baseCol = room.foyer ? new Color(0.45f, 0.37f, 0.3f) : new Color(shade, shade, shade * 1.04f);
            var wallMat = Mat(baseCol);
            var floorMat = Mat(baseCol * 0.55f);

            var view = go.AddComponent<RoomView>();
            room.view = view;

            Box(t, new Vector3(0f, -0.1f, 0f), new Vector3(K.Room + K.Wall, 0.2f, K.Room + K.Wall), floorMat, "Floor");
            Box(t, new Vector3(0f, K.Height + 0.1f, 0f), new Vector3(K.Room + K.Wall, 0.2f, K.Room + K.Wall), floorMat, "Ceiling");

            // Side 0 is +Z; each side turns 90 degrees.
            for (int side = 0; side < 4; side++)
            {
                var sideRoot = new GameObject("Side " + side).transform;
                sideRoot.SetParent(t, false);
                sideRoot.localRotation = Quaternion.Euler(0f, 90f * side, 0f);

                if (!doorSides.Contains(side))
                {
                    Box(sideRoot, new Vector3(0f, K.Height / 2f, K.Half), new Vector3(K.Room + K.Wall, K.Height, K.Wall), wallMat, "Wall");
                    continue;
                }

                float hw = K.DoorW / 2f;
                float segLen = K.Half + K.Wall / 2f - hw;
                float segX = hw + segLen / 2f;
                Box(sideRoot, new Vector3(-segX, K.Height / 2f, K.Half), new Vector3(segLen, K.Height, K.Wall), wallMat, "Wall L");
                Box(sideRoot, new Vector3(segX, K.Height / 2f, K.Half), new Vector3(segLen, K.Height, K.Wall), wallMat, "Wall R");
                Box(sideRoot, new Vector3(0f, (K.DoorH + K.Height) / 2f, K.Half), new Vector3(K.DoorW, K.Height - K.DoorH, K.Wall), wallMat, "Lintel");

                var door = new DoorDef { index = level.Doors.Count, room = room.index, side = side };
                var frame = new GameObject("Door " + door.index).transform;
                frame.SetParent(sideRoot, false);
                frame.localPosition = new Vector3(0f, 0f, K.Half);
                frame.localRotation = K.Flip; // forward points back into the room
                door.frame = frame;
                door.view = DoorView.Create(frame, door.index);
                level.Doors.Add(door);
                room.doors.Add(door.index);
            }

            // A few blocks of "furniture" against walls without doors.
            int furniture = rng.Next(1, 4);
            for (int f = 0; f < furniture; f++)
            {
                int side = rng.Next(4);
                if (doorSides.Contains(side)) continue;
                float along = (float)(rng.NextDouble() * 6.0 - 3.0);
                var size = new Vector3(1f + (float)rng.NextDouble() * 1.5f, 0.6f + (float)rng.NextDouble() * 1.4f, 0.8f);
                var holder = new GameObject("Furniture").transform;
                holder.SetParent(t, false);
                holder.localRotation = Quaternion.Euler(0f, 90f * side, 0f);
                Box(holder, new Vector3(along, size.y / 2f, K.Half - 0.6f), size, floorMat, "Block");
            }

            // Big number on the floor so testers can say "I've been in 7 already".
            var label = Text(t, new Vector3(0f, 0.02f, 0f), room.foyer ? "FOYER" : room.index.ToString(), 0.35f, new Color(0.75f, 0.7f, 0.6f, 0.8f));
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(t, false);
            lampGo.transform.localPosition = new Vector3(0f, K.Height - 0.3f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 14f;
            lamp.intensity = room.foyer ? 2.2f : 1.6f;
            lamp.color = new Color(1f, 0.85f, 0.65f);
            lamp.shadows = LightShadows.None;

            Transform pedestal = null;
            if (room.foyer)
                pedestal = Box(t, new Vector3(0f, 0.5f, 2.5f), new Vector3(1.6f, 1f, 0.8f), Mat(new Color(0.25f, 0.2f, 0.16f)), "Pedestal").transform;

            view.Init(room.index, wallMat, baseCol, lamp, pedestal);
        }
    }
}
