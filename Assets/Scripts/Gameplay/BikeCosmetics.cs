using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Фарба рами, колір шолома і куртки. Знаходить частини моделей за матеріалом (BikeBody, Helmet, ...),
    /// дає їм власні копії матеріалів і перефарбовує за вибором у Progress.
    /// </summary>
    [RequireComponent(typeof(WheelieBike))]
    public class BikeCosmetics : MonoBehaviour
    {
        static readonly string[] PaintMaterials = { "BikeBody", "PitBikeBody", "ScooterBody" };

        /// <summary>Заводські кольори рами за іменем матеріалу (для чужих байків у мультиплеєрі).</summary>
        public static readonly Dictionary<string, Color> Stock = new Dictionary<string, Color>();

        /// <summary>Фарба рами: BikeBody, BikeBody_Volt, PitBikeBody_190, ScooterBody_Dual …</summary>
        public static bool IsPaint(string n)
        {
            foreach (var p in PaintMaterials)
                if (n == p || n.StartsWith(p + "_")) return true;
            return false;
        }
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // Для кожного заводського матеріалу — його копія і заводський колір.
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        readonly List<(Material mat, Color stock)> paint = new List<(Material, Color)>();
        readonly List<Material> helmet = new List<Material>(), jacket = new List<Material>();

        void Start()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string n = src.name;
                    bool isPaint = IsPaint(n);
                    bool isHelmet = n == "Helmet";
                    bool isJacket = n == "RiderJacket";
                    if (!isPaint && !isHelmet && !isJacket) continue;
                    if (!copies.TryGetValue(src, out var copy))
                    {
                        copy = new Material(src) { name = n + " (колір)" };
                        copies[src] = copy;
                        if (isPaint) { paint.Add((copy, src.GetColor(BaseColor))); Stock[n] = src.GetColor(BaseColor); }
                        else if (isHelmet) helmet.Add(copy);
                        else jacket.Add(copy);
                    }
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            Apply();
        }

        /// <summary>Перефарбувати за поточним вибором.</summary>
        public void Apply()
        {
            var p = Progress.Paints[Progress.Paint];
            foreach (var (mat, stock) in paint) mat.SetColor(BaseColor, Progress.Paint == 0 ? stock : p.color);
            foreach (var m in helmet) m.SetColor(BaseColor, Progress.Helmets[Progress.Helmet].color);
            foreach (var m in jacket) m.SetColor(BaseColor, Progress.Jackets[Progress.Jacket].color);
        }

        void OnDestroy()
        {
            foreach (var c in copies.Values) Destroy(c);
        }
    }
}
