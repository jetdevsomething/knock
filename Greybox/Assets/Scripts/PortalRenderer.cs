using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Lives on the local player's camera. Before the main camera draws, it renders the view through every
    /// open door in the player's room into a texture, so the doorway shows the room it currently leads to.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PortalRenderer : MonoBehaviour
    {
        public int Room = -1;
        Camera main, portalCam;
        readonly List<RenderTexture> textures = new List<RenderTexture>();
        const float ClipOffset = 0.05f, ClipLimit = 0.2f;

        void Awake()
        {
            main = GetComponent<Camera>();
            var go = new GameObject("PortalCam");
            portalCam = go.AddComponent<Camera>();
            portalCam.enabled = false;
            portalCam.clearFlags = CameraClearFlags.SolidColor;
            portalCam.backgroundColor = Color.black;
        }

        void OnDestroy()
        {
            foreach (var rt in textures) if (rt) rt.Release();
            if (portalCam) Destroy(portalCam.gameObject);
        }

        RenderTexture Texture(int slot)
        {
            while (textures.Count <= slot) textures.Add(null);
            var rt = textures[slot];
            if (rt == null || rt.width != Screen.width || rt.height != Screen.height)
            {
                if (rt) rt.Release();
                rt = new RenderTexture(Screen.width, Screen.height, 24);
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
            {
                var state = house.Doors[i];
                level.Doors[i].view.portal.enabled = level.Doors[i].room == Room && state.Has(DoorState.Open) && state.Link >= 0;
            }
        }

        void OnPreCull()
        {
            var house = House.I;
            if (house == null || house.Level == null || house.Doors.Count != house.Level.Doors.Count) return;
            var level = house.Level;
            int slot = 0;

            for (int i = 0; i < level.Doors.Count; i++)
            {
                var door = level.Doors[i];
                var state = house.Doors[i];
                if (!door.view.portal.enabled) continue;

                var from = door.frame;
                var to = level.Doors[state.Link].frame;

                portalCam.fieldOfView = main.fieldOfView;
                portalCam.nearClipPlane = main.nearClipPlane;
                portalCam.farClipPlane = main.farClipPlane;
                portalCam.aspect = main.aspect;
                portalCam.transform.SetPositionAndRotation(
                    K.MapPoint(from, to, main.transform.position),
                    K.MapRot(from, to, main.transform.rotation));

                // Clip everything between the portal camera and the far doorway.
                portalCam.ResetProjectionMatrix();
                int dot = System.Math.Sign(Vector3.Dot(to.forward, to.position - portalCam.transform.position));
                var w2c = portalCam.worldToCameraMatrix;
                Vector3 camPos = w2c.MultiplyPoint(to.position);
                Vector3 camNormal = w2c.MultiplyVector(to.forward) * dot;
                float camDist = -Vector3.Dot(camPos, camNormal) + ClipOffset;
                if (Mathf.Abs(camDist) > ClipLimit)
                    portalCam.projectionMatrix = main.CalculateObliqueMatrix(new Vector4(camNormal.x, camNormal.y, camNormal.z, camDist));

                var rt = Texture(slot++);
                portalCam.targetTexture = rt;
                portalCam.Render();
                door.view.portal.sharedMaterial.mainTexture = rt;
            }
        }
    }
}
