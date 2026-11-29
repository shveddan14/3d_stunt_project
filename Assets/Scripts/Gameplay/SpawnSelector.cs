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
        public int Current => current;

        void Start()
        {
            if (points == null || points.Length == 0) return;
            current = Mathf.Clamp(PlayerPrefs.GetInt(KeySpawn, 0), 0, points.Length - 1);
            if (!Progress.PlaceUnlocked(current)) current = 0;
            var p = points[current];
            bike.SetSpawn(p.position, p.yaw);
            if (current != 0) bike.Respawn();
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.Snap();
        }

        void Update()
        {
            if (points == null || points.Length == 0 || !bike.input.ConsumeTeleport()) return;
            // T — наступна відкрита локація.
            for (int k = 1; k < points.Length; k++)
            {
                int next = (current + k) % points.Length;
                if (!Progress.PlaceUnlocked(next)) continue;
                Select(next);
                var hud = FindFirstObjectByType<StuntHUD>();
                if (hud != null) hud.ShowMessage(points[next].name, true);
                return;
            }
            var h = FindFirstObjectByType<StuntHUD>();
            if (h != null) h.ShowMessage("Інші локації закриті — відкрий у меню (Esc)", false);
        }

        /// <summary>Перенестись на локацію i (R тепер респавнить там).</summary>
        public void Select(int i) => Select(i, true);

        /// <summary>remember = false — не запам'ятовувати вибір (для тестового заміру).</summary>
        public void Select(int i, bool remember)
        {
            if (points == null || i < 0 || i >= points.Length) return;
            current = i;
            if (remember)
            {
                PlayerPrefs.SetInt(KeySpawn, current);
                PlayerPrefs.Save();
            }
            var p = points[current];
            bike.SetSpawn(p.position, p.yaw);
            bike.Respawn();
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.Snap();
        }
    }
}
