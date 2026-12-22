using System.Collections.Generic;
using UnityEngine;

namespace Knock
{
    /// <summary>Shows room rot: the walls redden and the lamp starts to fail.</summary>
    public class RoomView : MonoBehaviour
    {
        public int index;
        Material wall;
        Color baseCol;
        Light lamp;
        float baseIntensity;
        int stage;
        Transform pedestal;
        readonly List<GameObject> placed = new List<GameObject>();
        Material pieceMat;

        public void Init(int i, Material wallMat, Color col, Light l, Transform pedestalT)
        {
            index = i;
            wall = wallMat;
            baseCol = col;
            lamp = l;
            baseIntensity = l != null ? l.intensity : 0f;
            pedestal = pedestalT;
        }

        public void SetStage(int s) => stage = s;

        /// <summary>Foyer only: shows how many relic pieces have been placed.</summary>
        public void SetPlaced(int n)
        {
            if (pedestal == null) return;
            if (pieceMat == null) pieceMat = LevelBuilder.Glow(new Color(1f, 0.8f, 0.3f), 1.5f);
            while (placed.Count < n)
            {
                var cube = LevelBuilder.Box(transform, pedestal.localPosition + new Vector3(-0.5f + placed.Count * 0.5f, 0.75f, 0f),
                    Vector3.one * 0.35f, pieceMat, "Placed piece", false);
                placed.Add(cube);
            }
            while (placed.Count > n)
            {
                Destroy(placed[placed.Count - 1]);
                placed.RemoveAt(placed.Count - 1);
            }
        }

        void Update()
        {
            Color target = stage switch
            {
                0 => baseCol,
                1 => Color.Lerp(baseCol, new Color(0.42f, 0.33f, 0.27f), 0.5f),
                2 => Color.Lerp(baseCol, new Color(0.35f, 0.1f, 0.08f), 0.6f),
                _ => new Color(0.3f, 0.03f, 0.03f),
            };
            if (wall != null) wall.color = Color.Lerp(wall.color, target, Time.deltaTime * 0.8f);

            float flicker = stage >= 2 ? (Mathf.PerlinNoise(Time.time * 8f, index * 3.1f) > 0.35f ? 1f : 0.1f) : 1f;
            if (lamp != null) lamp.intensity = baseIntensity * flicker * (stage >= 3 ? 0.3f : 1f);
        }
    }
}
