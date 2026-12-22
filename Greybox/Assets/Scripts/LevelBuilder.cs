using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Knock
{
    /// <summary>Builds the house from the room prefabs in KnockSettings. Uses only the seed, so every player gets the same house.</summary>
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
            RenderSettings.ambientLight = new Color(0.22f, 0.21f, 0.2f) * K.S.ambientLight;
            // No sky anywhere: it lit surfaces through reflections, which showed as light in the door cracks.
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.reflectionIntensity = 0f;
            DynamicGI.UpdateEnvironment();
            // Nor a sun: a scene's default Directional Light lights the whole house from outside, through
            // every crack around a door. The house is lit only by its own lamps and torches.
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.enabled = false;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.025f;
            RenderSettings.fogColor = Color.black;

            var prefabs = K.S.rooms;
            if (prefabs == null || prefabs.Length == 0 || System.Array.IndexOf(prefabs, null) >= 0)
            {
                Debug.LogWarning("KNOCK: no room prefabs in KnockSettings (or an empty slot); generating square rooms instead.");
                for (int i = 0; i < 12; i++) BuildSquareRoom(level, i, rng);
                return level;
            }

            // The foyer stays first; the others can be shuffled by the seed, which only changes their numbers.
            var order = new List<RoomLayout>(prefabs);
            if (K.S.shuffleRooms && order.Count > 2)
            {
                var rest = order.GetRange(1, order.Count - 1);
                K.Shuffle(rest, rng);
                order.RemoveRange(1, order.Count - 1);
                order.AddRange(rest);
            }
            for (int i = 0; i < order.Count; i++) PlaceRoom(level, i, order[i], rng);
            return level;
        }

        static Vector3 Slot(int i) => new Vector3((i % 4) * K.Spacing, 0f, (i / 4) * K.Spacing);

        /// <summary>Makes a copy of a room prefab at its place in the grid and reads its doors, floor and spawns.</summary>
        static void PlaceRoom(Level level, int index, RoomLayout prefab, System.Random rng)
        {
            var layout = Object.Instantiate(prefab, Slot(index), Quaternion.identity, level.Root.transform);
            layout.name = (index == 0 ? "Foyer" : "Room " + index) + " (" + prefab.name + ")";
            var t = layout.transform;
            var room = new RoomDef { index = index, foyer = index == 0 };
            level.Rooms.Add(room);

            foreach (var b in layout.floor)
                room.floor.Add(new Bounds(t.TransformPoint(new Vector3(b.center.x, 0f, b.center.z)), new Vector3(b.size.x, 0f, b.size.z)));
            if (room.floor.Count == 0) room.floor.Add(new Bounds(t.position, new Vector3(8f, 0f, 8f)));
            room.center = new Vector3(room.floor[0].center.x, t.position.y, room.floor[0].center.z);
            foreach (var s in layout.spawns) if (s != null) room.spawns.Add(s.position);

            foreach (var frame in layout.doors)
            {
                if (frame == null) continue;
                var out_ = -frame.forward;
                int side = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(out_.x, out_.z) * Mathf.Rad2Deg, 360f) / 90f) % 4;
                var door = new DoorDef { index = level.Doors.Count, room = index, side = side, frame = frame };
                frame.name = "Door " + door.index;
                door.view = DoorView.Create(frame, door.index);
                level.Doors.Add(door);
                room.doors.Add(door.index);
            }

            // Rot tint: one material of its own per room, so rooms redden separately.
            Material wallMat = null;
            Color baseCol = new Color(0.38f, 0.38f, 0.4f);
            var tinted = layout.rotTint.Where(r => r != null).ToArray();
            if (tinted.Length > 0)
            {
                wallMat = new Material(tinted[0].sharedMaterial);
                baseCol = wallMat.color;
                foreach (var r in tinted) r.sharedMaterial = wallMat;
            }

            var lamp = layout.lamp;
            if (lamp == null) lamp = AddLamp(t, new Vector3(room.center.x - t.position.x, K.Height - 0.3f, room.center.z - t.position.z), room.foyer);

            var labelPos = layout.label != null ? layout.label.position : room.center;
            var label = Text(t, t.InverseTransformPoint(labelPos) + Vector3.up * 0.02f, room.foyer ? "FOYER" : index.ToString(), 0.35f, new Color(0.75f, 0.7f, 0.6f, 0.8f));
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); label.gameObject.SetActive(K.S.showRoomNumbers);

            var view = layout.gameObject.AddComponent<RoomView>();
            room.view = view;
            TuneLamp(lamp, room, level.Seed);
            view.Init(index, wallMat, baseCol, lamp, room.foyer ? layout.pedestal : null);
        }

        /// <summary>
        /// The lamp reaches past the room's farthest corner (KnockSettings: lamp reach), so its light fades
        /// smoothly all the way to the walls instead of ending in a circle, and casts soft shadows.
        /// </summary>
        static void TuneLamp(Light lamp, RoomDef room, int seed)
        {
            if (lamp == null) return;
            var p = lamp.transform.position;
            float far = 0f;
            foreach (var b in room.floor)
                foreach (var x in new[] { b.min.x, b.max.x })
                    foreach (var z in new[] { b.min.z, b.max.z })
                        far = Mathf.Max(far, Vector3.Distance(p, new Vector3(x, 0f, z)));
            if (far > 0f) lamp.range = far * K.S.lampReach;

            // Each room gets its own brightness, 0 to Room Light Max, from the seed (so every player sees
            // the same). Room Light Bias pushes most rooms towards dark: at 3, half the rooms are under 1/8 of the max.
            float brightness = K.S.roomLightMax * Mathf.Pow(Hash01(seed, room.index), Mathf.Max(0.01f, K.S.roomLightBias));
            lamp.intensity *= brightness;
            if (brightness < 0.01f) lamp.enabled = false; // a dark room: nothing to light, nothing to shadow
            lamp.renderMode = LightRenderMode.ForcePixel;
            lamp.shadows = K.S.lampShadows ? LightShadows.Soft : LightShadows.None;
            lamp.shadowStrength = K.S.lampShadowStrength;
            lamp.shadowBias = 0.05f;
            lamp.shadowNormalBias = 0.4f;
        }

        /// <summary>A number from 0 to 1 that looks random but is the same for the same seed and room.
        /// (System.Random with neighbouring seeds gives neighbouring first numbers, so it isn't used here.)</summary>
        static float Hash01(int seed, int index)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)(index + 1) * 0x85EBCA77u;
                h ^= h >> 16; h *= 0x7FEB352Du;
                h ^= h >> 15; h *= 0x846CA68Bu;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        static Light AddLamp(Transform parent, Vector3 localPos, bool foyer)
        {
            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(parent, false);
            lampGo.transform.localPosition = localPos;
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 14f;
            lamp.intensity = foyer ? 2.2f : 1.6f;
            lamp.color = new Color(1f, 0.85f, 0.65f);
            lamp.shadows = LightShadows.None;
            return lamp;
        }

        // ---- Fallback: the old generated 10 x 10 m rooms, used when no room prefabs are set up ----

        const float Room = 10f, Half = 5f;

        static void BuildSquareRoom(Level level, int i, System.Random rng)
        {
            var room = new RoomDef { index = i, foyer = i == 0, center = Slot(i) };
            room.floor.Add(new Bounds(room.center, new Vector3(Room, 0f, Room)));
            level.Rooms.Add(room);
            int count = room.foyer ? 3 : rng.Next(2, 5);
            var sides = new List<int> { 0, 1, 2, 3 };
            K.Shuffle(sides, rng);
            sides = sides.GetRange(0, count);
            sides.Sort();
            BuildRoom(level, room, sides, rng);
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

            Box(t, new Vector3(0f, -0.1f, 0f), new Vector3(Room + K.Wall, 0.2f, Room + K.Wall), floorMat, "Floor");
            Box(t, new Vector3(0f, K.Height + 0.1f, 0f), new Vector3(Room + K.Wall, 0.2f, Room + K.Wall), floorMat, "Ceiling");

            // Side 0 is +Z; each side turns 90 degrees.
            for (int side = 0; side < 4; side++)
            {
                var sideRoot = new GameObject("Side " + side).transform;
                sideRoot.SetParent(t, false);
                sideRoot.localRotation = Quaternion.Euler(0f, 90f * side, 0f);

                if (!doorSides.Contains(side))
                {
                    Box(sideRoot, new Vector3(0f, K.Height / 2f, Half), new Vector3(Room + K.Wall, K.Height, K.Wall), wallMat, "Wall");
                    continue;
                }

                float hw = K.DoorW / 2f;
                float segLen = Half + K.Wall / 2f - hw;
                float segX = hw + segLen / 2f;
                Box(sideRoot, new Vector3(-segX, K.Height / 2f, Half), new Vector3(segLen, K.Height, K.Wall), wallMat, "Wall L");
                Box(sideRoot, new Vector3(segX, K.Height / 2f, Half), new Vector3(segLen, K.Height, K.Wall), wallMat, "Wall R");
                Box(sideRoot, new Vector3(0f, (K.DoorH + K.Height) / 2f, Half), new Vector3(K.DoorW, K.Height - K.DoorH, K.Wall), wallMat, "Lintel");

                var door = new DoorDef { index = level.Doors.Count, room = room.index, side = side };
                var frame = new GameObject("Door " + door.index).transform;
                frame.SetParent(sideRoot, false);
                frame.localPosition = new Vector3(0f, 0f, Half);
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
                Box(holder, new Vector3(along, size.y / 2f, Half - 0.6f), size, floorMat, "Block");
            }

            // Big number on the floor so testers can say "I've been in 7 already".
            var label = Text(t, new Vector3(0f, 0.02f, 0f), room.foyer ? "FOYER" : room.index.ToString(), 0.35f, new Color(0.75f, 0.7f, 0.6f, 0.8f));
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); label.gameObject.SetActive(K.S.showRoomNumbers);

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

            TuneLamp(lamp, room, level.Seed);
            view.Init(room.index, wallMat, baseCol, lamp, pedestal);
        }
    }
}
