using System;
using UnityEngine;

namespace Stunt
{
    /// <summary>Точки старту (парковка, місто). T перемикає: байк переноситься туди, і R тепер респавнить там.</summary>
    public class SpawnSelector : MonoBehaviour
    {
        [Serializable]
        public class SpawnPoint
        {
            public string name;
            public Vector3 position;
            public float yaw;
        }

        public WheelieBike bike;
        public SpawnPoint[] points;

        const string KeySpawn = "stunt.spawn";
        int current;

        public string CurrentName => points != null && points.Length > 0 ? points[current].name : "";

        void Start()
        {
            if (points == null || points.Length == 0) return;
            current = Mathf.Clamp(PlayerPrefs.GetInt(KeySpawn, 0), 0, points.Length - 1);
            var p = points[current];
            bike.SetSpawn(p.position, p.yaw);
            if (current != 0) bike.Respawn();
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.Snap();
        }

        void Update()
        {
            if (points == null || points.Length == 0 || !bike.input.ConsumeTeleport()) return;
            current = (current + 1) % points.Length;
            PlayerPrefs.SetInt(KeySpawn, current);
            PlayerPrefs.Save();
            var p = points[current];
            bike.SetSpawn(p.position, p.yaw);
            bike.Respawn();
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.Snap();
            var hud = FindFirstObjectByType<StuntHUD>();
            if (hud != null) hud.ShowMessage(p.name, true);
        }
    }
}
