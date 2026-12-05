using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Карта світу «як у навігаторі»: малюється з тих самих даних, що й світ (вулиці міст, квартали,
    /// сквери, траси, ліс зі стежками, парковка) у картинку Assets/Textures/WorldMap.png.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        static readonly Color MapGrass = new Color(0.27f, 0.36f, 0.22f), MapForest = new Color(0.14f, 0.25f, 0.13f),
            MapTrail = new Color(0.62f, 0.46f, 0.3f), MapRoad = new Color(0.2f, 0.2f, 0.22f), MapBlock = new Color(0.62f, 0.58f, 0.52f),
            MapPark = new Color(0.33f, 0.5f, 0.26f), MapHighway = new Color(0.16f, 0.16f, 0.18f), MapLine = new Color(0.95f, 0.78f, 0.2f);

        static void BuildWorldMap(List<TrafficSystem> cities, List<WorldSpawn> spawns)
        {
            var min = WorldMin;
            var max = WorldMax;
            const float mpp = 1.6f; // метрів на піксель
            int w = Mathf.CeilToInt((max.x - min.x) / mpp), h = Mathf.CeilToInt((max.y - min.y) / mpp);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = MapGrass;

            Vector2Int P(Vector3 world) => new Vector2Int(Mathf.RoundToInt((world.x - min.x) / mpp), Mathf.RoundToInt((world.z - min.y) / mpp));
            void Rect(Vector3 center, float sx, float sz, Color c)
            {
                var a = P(center - new Vector3(sx, 0f, sz) * 0.5f);
                var b = P(center + new Vector3(sx, 0f, sz) * 0.5f);
                for (int y = Mathf.Max(0, a.y); y <= Mathf.Min(h - 1, b.y); y++)
                for (int x = Mathf.Max(0, a.x); x <= Mathf.Min(w - 1, b.x); x++)
                    px[y * w + x] = c;
            }
            // Прямокутник на пласкій сітці міста, намальований вигнутим (криві вулиці).
            void WarpedRect(TrafficSystem sys, Vector3 center, float sx, float sz, Color c)
            {
                float step = mpp * 0.5f;
                for (float z = -sz * 0.5f; z <= sz * 0.5f; z += step)
                for (float x = -sx * 0.5f; x <= sx * 0.5f; x += step)
                {
                    var q = P(sys.Warp(center + new Vector3(x, 0f, z)));
                    if (q.x >= 0 && q.y >= 0 && q.x < w && q.y < h) px[q.y * w + q.x] = c;
                }
            }
            void Line(Vector3 a, Vector3 b, float widthMeters, Color c)
            {
                float len = Vector3.Distance(a, b);
                int steps = Mathf.CeilToInt(len / (mpp * 0.5f));
                int r = Mathf.Max(0, Mathf.RoundToInt(widthMeters / mpp * 0.5f));
                for (int i = 0; i <= steps; i++)
                {
                    var p = P(Vector3.Lerp(a, b, i / (float)steps));
                    for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dy * dy > r * r + 1) continue;
                        int x = p.x + dx, y = p.y + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = c;
                    }
                }
            }

            // Ліс: кожне дерево — темна пляма (форма лісу — справжня).
            var forestDark = Color.Lerp(MapForest, Color.black, 0.2f);
            foreach (var t in mapTreePositions)
            {
                var q = P(t);
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (dx * dx + dy * dy > 5) continue;
                    int x = q.x + dx, y = q.y + dy;
                    if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = (dx == 0 && dy == 0) ? forestDark : MapForest;
                }
            }
            foreach (var tr in mapTrails)
                for (int i = 0; i < tr.Count - 1; i++) Line(tr[i], tr[i + 1], 4f, MapTrail);

            // Траси (криві).
            foreach (var hw in highways)
                for (int i = 0; i < hw.pts.Count - 1; i++) Line(hw.pts[i], hw.pts[i + 1], 17f, MapHighway);
            foreach (var hw in highways)
                for (int i = 0; i < hw.pts.Count - 1; i++) Line(hw.pts[i], hw.pts[i + 1], 1.2f, MapLine);

            // Парковка і дорога до міста.
            Rect(Vector3.zero, 140f, 100f, new Color(0.3f, 0.3f, 0.32f));
            Line(new Vector3(0f, 0f, 50f), new Vector3(0f, 0f, 94f), 12f, MapRoad);

            // Міста: асфальт, квартали, сквери (з тих самих даних, що й генератор).
            foreach (var c in cities)
            {
                Vector3 n0 = c.Node(0, 0), n1 = c.Node(c.nx - 1, c.nz - 1);
                float ext = Mathf.Max(n1.x - n0.x, n1.z - n0.z) + c.roadWidth + 40f;
                WarpedRect(c, (n0 + n1) * 0.5f, ext, ext, MapRoad);
                for (int i = 0; i < c.nx - 1; i++)
                for (int j = 0; j < c.nz - 1; j++)
                {
                    Vector3 bc = c.BlockCenter(i, j);
                    float size = c.spacing - c.roadWidth;
                    WarpedRect(c, bc, size, size, MapBlock);
                }
            }
            // Сквери — з об'єктів газонів у сцені.
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.name == "Lawn") Rect(r.bounds.center, r.bounds.size.x, r.bounds.size.z, MapPark);

            // Кольори задані «як на екрані» — у лінійному просторі проєкту переводимо, щоб карта не вийшла блідою.
            // Інтерфейс показує цю текстуру світлішою (≈ корінь із кольору), тож зберігаємо квадрат — на екрані вийде задуманий колір.
            for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].r * px[i].r, px[i].g * px[i].g, px[i].b * px[i].b, 1f);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(px);
            tex.Apply();
            EnsureFolder(TexturesDir);
            string path = TexturesDir + "/WorldMap.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 4096;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();

            var go = new GameObject("WorldMap");
            var map = go.AddComponent<WorldMap>();
            map.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            map.worldMin = min;
            map.worldMax = max;
            var labels = new List<WorldMap.Label> { new WorldMap.Label { name = "Парковка", position = Vector3.zero, place = 0 } };
            for (int i = 0; i < spawns.Count; i++)
            {
                Vector3 pos = spawns[i].position;
                if (i < cities.Count) pos = cities[i].Center;
                else if (spawns[i].name == "Ліс") pos = BigForestCenter;
                labels.Add(new WorldMap.Label { name = spawns[i].name, position = pos, place = i + 1 });
            }
            map.labels = labels.ToArray();
        }
    }
}
