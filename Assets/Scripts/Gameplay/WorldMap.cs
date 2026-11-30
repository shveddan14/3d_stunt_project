using System;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Дані карти світу: намальована генератором картинка (вид згори) і межі світу, які вона покриває,
    /// плюс підписи місць. Нею користуються міні-мапа й велика карта (M).
    /// </summary>
    public class WorldMap : MonoBehaviour
    {
        [Serializable]
        public class Label
        {
            public string name;
            public Vector3 position;
            [Tooltip("Індекс у Progress.Places (−1 — не місце для старту).")]
            public int place = -1;
        }

        public static WorldMap Instance { get; private set; }

        public Texture2D texture;
        public Vector2 worldMin, worldMax;   // x, z
        public Label[] labels;

        void Awake() => Instance = this;

        /// <summary>Світова точка → UV картинки (0..1).</summary>
        public Vector2 ToUV(Vector3 world) =>
            new Vector2(Mathf.InverseLerp(worldMin.x, worldMax.x, world.x), Mathf.InverseLerp(worldMin.y, worldMax.y, world.z));

        public float MetersPerUV_X => worldMax.x - worldMin.x;
        public float MetersPerUV_Y => worldMax.y - worldMin.y;
    }
}
