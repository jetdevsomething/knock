using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Lives on the local player's camera. Before the main camera draws, it renders the view through every
    /// open door in the player's room into a texture, so the doorway shows the room it currently leads to.
    /// Open doors in that room are rendered too (one level deeper), so a line of open doors doesn't show black holes.
    /// Doorways that aren't on screen are skipped.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PortalRenderer : MonoBehaviour
    {
        public int Room = -1;
        Camera main, portalCam;
        /// <summary>
        /// Copies of lit torches, yours and other players', placed where a beam would be seen across an open doorway:
        /// a torch in your room is copied into the room a doorway shows while that view is drawn, and a torch in a
        /// room your doorways show is copied into your room, so its beam comes through the doorway. Rooms are far
        /// apart, so without these a beam stops dead at every doorway.
        /// </summary>
        readonly List<Light> copies = new List<Light>();
        int used;
        /// <summary>The lit torches this frame, and the room each is in.</summary>
        readonly List<Light> torches = new List<Light>();
        readonly List<int> torchRooms = new List<int>();
        readonly List<RenderTexture> textures = new List<RenderTexture>();
        readonly List<DoorView> nested = new List<DoorView>();
        readonly Plane[] planes = new Plane[6];
        const float ClipOffset = 0.05f, ClipLimit = 0.2f;
        /// <summary>Nested views are drawn at this fraction of the screen size: they're small and far away.</summary>
        const int NestedDivisor = 2;

        void Awake()
        {
            main = GetComponent<Camera>();
            var go = new GameObject("PortalCam");
            portalCam = go.AddComponent<Camera>();
            portalCam.enabled = false;
            portalCam.clearFlags = CameraClearFlags.SolidColor;
            portalCam.backgroundColor = Color.black;
        }

        /// <summary>Gathers every lit torch with the room it's in.</summary>
        void FindTorches(Level level)
        {
            torches.Clear();
            torchRooms.Clear();
            foreach (var pl in PlayerNet.All)
            {
                var torch = pl != null ? pl.Torch : null;
                if (torch == null || !torch.enabled || !torch.gameObject.activeInHierarchy) continue;
                torches.Add(torch);
                torchRooms.Add(level.RoomAt(pl.transform.position));
            }
        }

        /// <summary>Lights the next free copy as <paramref name="torch"/>, at <paramref name="pos"/>/<paramref name="rot"/>.</summary>
        void Copy(Light torch, Vector3 pos, Quaternion rot)
        {
            if (used == copies.Count)
            {
                var l = new GameObject("Torch (through doorways)").AddComponent<Light>();
                l.enabled = false;
                copies.Add(l);
            }
            var c = copies[used++];
            c.type = torch.type;
            c.spotAngle = torch.spotAngle;
            c.innerSpotAngle = torch.innerSpotAngle;
            c.range = torch.range;
            c.intensity = torch.intensity;
            c.color = torch.color;
            c.shadows = torch.shadows;
            c.shadowStrength = torch.shadowStrength;
            c.shadowBias = torch.shadowBias;
            c.shadowNormalBias = torch.shadowNormalBias;
            c.cookie = torch.cookie;
            c.cullingMask = torch.cullingMask;
            c.renderMode = LightRenderMode.ForcePixel;
            c.transform.SetPositionAndRotation(pos, rot);
            c.enabled = true;
        }

        /// <summary>Turns off every copy.</summary>
        void ReleaseAll()
        {
            for (int i = 0; i < used; i++) copies[i].enabled = false;
            used = 0;
        }

        /// <summary>Copies the torches in your room through the doorway <paramref name="from"/> → <paramref name="to"/>, then optionally a second one.</summary>
        void CopyMine(Transform from, Transform to, Transform from2 = null, Transform to2 = null)
        {
            for (int i = 0; i < torches.Count; i++)
            {
                if (torchRooms[i] != Room) continue;
                var p = K.MapPoint(from, to, torches[i].transform.position);
                var r = K.MapRot(from, to, torches[i].transform.rotation);
                if (from2 != null) { p = K.MapPoint(from2, to2, p); r = K.MapRot(from2, to2, r); }
                Copy(torches[i], p, r);
            }
        }

        void OnDestroy()
        {
            foreach (var rt in textures) if (rt) rt.Release();
            if (portalCam) Destroy(portalCam.gameObject);
            foreach (var l in copies) if (l) Destroy(l.gameObject);
        }

        RenderTexture Texture(int slot, int divisor)
        {
            while (textures.Count <= slot) textures.Add(null);
            int w = Screen.width / divisor, h = Screen.height / divisor;
            var rt = textures[slot];
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt) rt.Release();
                rt = new RenderTexture(w, h, 24);
                textures[slot] = rt;
            }
            return rt;
        }

        /// <summary>Doorways show a view only while open, linked and in the room you're standing in.</summary>
        void LateUpdate()
        {
            var house = House.I;
            if (house == null || house.Level == null || house.Doors.Count != house.Level.Doors.Count) return;
            var level = house.Level;
            for (int i = 0; i < level.Doors.Count; i++)
                level.Doors[i].view.portal.enabled = level.Doors[i].room == Room && level.Doors[i].view.ViewLink >= 0;
        }

        void OnPreCull()
        {
            var house = House.I;
            if (house == null || house.Level == null || house.Doors.Count != house.Level.Doors.Count) return;
            var level = house.Level;
            int slot = 0;

            ReleaseAll();
            FindTorches(level);
            GeometryUtility.CalculateFrustumPlanes(main, planes);
            var mainPos = main.transform.position;
            var mainRot = main.transform.rotation;
            var visible = new List<DoorDef>();
            foreach (var door in level.Doors)
                if (door.view.portal.enabled && door.view.ViewLink >= 0 && GeometryUtility.TestPlanesAABB(planes, door.view.portal.bounds))
                    visible.Add(door);

            foreach (var door in visible)
            {
                var from = door.frame;
                int viewLink = door.view.ViewLink;
                var to = level.Doors[viewLink].frame;
                var pos = K.MapPoint(from, to, mainPos);
                var rot = K.MapRot(from, to, mainRot);

                // One level deeper: open doors in the room this doorway shows, seen from where this view looks from.
                nested.Clear();
                Place(pos, rot, to);
                GeometryUtility.CalculateFrustumPlanes(portalCam, planes);
                foreach (int d2 in level.Rooms[level.Doors[viewLink].room].doors)
                {
                    if (d2 == viewLink) continue; // the far side of this same doorway
                    var v2 = level.Doors[d2].view;
                    int link2 = v2.ViewLink;
                    if (link2 < 0 || !GeometryUtility.TestPlanesAABB(planes, PortalBounds(v2))) continue;
                    var f2 = level.Doors[d2].frame;
                    var t2 = level.Doors[link2].frame;
                    Place(K.MapPoint(f2, t2, pos), K.MapRot(f2, t2, rot), t2);
                    var rt2 = Texture(slot++, NestedDivisor);
                    portalCam.targetTexture = rt2;
                    CopyMine(from, to, f2, t2); // torches in your room shine through both doorways
                    portalCam.Render();
                    ReleaseAll();
                    v2.portal.sharedMaterial.mainTexture = rt2;
                    v2.portal.enabled = true;
                    nested.Add(v2);
                }

                Place(pos, rot, to);
                var rt = Texture(slot++, 1);
                portalCam.targetTexture = rt;
                // Torches in your room shine in through this doorway; those already in that room light it themselves.
                CopyMine(from, to);
                portalCam.Render();
                ReleaseAll();
                door.view.portal.sharedMaterial.mainTexture = rt;
                foreach (var v in nested) v.portal.enabled = false;
            }

            // Your own view: torches in the rooms your open doorways show, copied into your room so their beams
            // come through the doorway. They stay on while your camera draws, and go off at the next frame.
            for (int d = 0; d < level.Doors.Count; d++)
            {
                var door = level.Doors[d];
                int link = door.view.ViewLink;
                if (door.room != Room || link < 0) continue;
                int far = level.Doors[link].room;
                if (far == Room) continue;
                var farFrame = level.Doors[link].frame;
                for (int i = 0; i < torches.Count; i++)
                    if (torchRooms[i] == far)
                        Copy(torches[i], K.MapPoint(farFrame, door.frame, torches[i].transform.position), K.MapRot(farFrame, door.frame, torches[i].transform.rotation));
            }
        }

        /// <summary>A disabled renderer reports empty bounds, so work out where the doorway's view surface is.</summary>
        static Bounds PortalBounds(DoorView v)
        {
            var t = v.portal.transform;
            return new Bounds(t.position, new Vector3(K.DoorW, K.DoorH, K.DoorW));
        }

        /// <summary>
        /// Puts the portal camera at <paramref name="pos"/>/<paramref name="rot"/>, matching the main camera's lens,
        /// and clips away everything between it and the far doorway <paramref name="to"/>.
        /// </summary>
        void Place(Vector3 pos, Quaternion rot, Transform to)
        {
            portalCam.fieldOfView = main.fieldOfView;
            portalCam.nearClipPlane = main.nearClipPlane;
            portalCam.farClipPlane = main.farClipPlane;
            portalCam.aspect = main.aspect;
            portalCam.transform.SetPositionAndRotation(pos, rot);

            portalCam.ResetProjectionMatrix();
            int dot = System.Math.Sign(Vector3.Dot(to.forward, to.position - pos));
            var w2c = portalCam.worldToCameraMatrix;
            Vector3 camPos = w2c.MultiplyPoint(to.position);
            Vector3 camNormal = w2c.MultiplyVector(to.forward) * dot;
            float camDist = -Vector3.Dot(camPos, camNormal) + ClipOffset;
            // Very close to the doorway an oblique clip plane breaks down; skip it there.
            if (Mathf.Abs(camDist) > ClipLimit)
                portalCam.projectionMatrix = portalCam.CalculateObliqueMatrix(new Vector4(camNormal.x, camNormal.y, camNormal.z, camDist));
        }
    }
}
