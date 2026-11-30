using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Великий світ: центральне місто + Східне, Північне і Західне міста, з'єднані чотирисмуговими трасами
    /// (розмітка, відбійники, ліхтарі), і ліс на північному заході — пагорби, ґрунтові стежки з трамплінами
    /// й тисячі дерев (Unity Terrain).
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        public struct WorldSpawn
        {
            public string name;
            public Vector3 position;
            public float yaw;
        }

        static readonly Vector3 ForestMin = new Vector3(-1050f, 0f, 500f), ForestMax = new Vector3(-180f, 0f, 1230f);

        /// <summary>Будує всі міста, траси й ліс. Повертає системи трафіку і точки старту (крім парковки).</summary>
        static List<TrafficSystem> BuildWorld(out List<WorldSpawn> spawns)
        {
            spawns = new List<WorldSpawn>();
            var cities = new List<TrafficSystem>();

            // Велика трав'яна рівнина під усім світом.
            var lawn = Cube("Grass", null, new Vector3(0f, -0.52f, 700f), new Vector3(4200f, 1f, 4200f), grass, true);
            lawn.isStatic = true;
            Tile(lawn, 5f);

            var center = BuildCity(new CityConfig { name = "City", origin = new Vector3(-144f, 0f, 100f), connectorFromParking = true });
            var east = BuildCity(new CityConfig
            {
                name = "City_East", origin = new Vector3(1056f, 0f, 100f), seed = 7301,
                tallCenter = 85f, tallEdge = 28f, brickShare = 0.2f, parkChance = 0.08f, cars = 36,
            });
            var north = BuildCity(new CityConfig
            {
                name = "City_North", origin = new Vector3(-144f, 0f, 1300f), seed = 9157,
                tallCenter = 24f, tallEdge = 11f, brickShare = 0.85f, parkChance = 0.2f, cars = 30,
            });
            var west = BuildCity(new CityConfig
            {
                name = "City_West", origin = new Vector3(-1308f, 0f, 172f), nx = 4, nz = 4, seed = 4423,
                tallCenter = 18f, tallEdge = 8f, brickShare = 0.4f, parkChance = 0.35f, cars = 20, pedsPerBlock = 3,
            });
            cities.AddRange(new[] { center, east, north, west });

            WorldSpawn CitySpawn(string n, TrafficSystem t) => new WorldSpawn
            {
                name = n,
                position = t.Node(1, 0) + new Vector3(t.laneOffset, 0f, t.roadWidth * 0.5f + 12f),
                yaw = 0f,
            };
            spawns.Add(CitySpawn("Місто", center));
            spawns.Add(CitySpawn("Східне місто", east));
            spawns.Add(CitySpawn("Північне місто", north));
            spawns.Add(CitySpawn("Західне місто", west));

            // Траси: до кожного міста від центрального, по лінії його вулиці.
            var roads = new GameObject("Highways").transform;
            float CityHalf(TrafficSystem t) => (Mathf.Max(t.nx, t.nz) - 1) * t.spacing * 0.5f + (t.roadWidth + 40f) * 0.5f;
            Vector3 cC = center.Center, cE = east.Center, cN = north.Center, cW = west.Center;
            BuildHighway(roads, new Vector3(cC.x + CityHalf(center), 0f, 244f), new Vector3(cE.x - CityHalf(east), 0f, 244f));
            BuildHighway(roads, new Vector3(0f, 0f, cC.z + CityHalf(center)), new Vector3(0f, 0f, cN.z - CityHalf(north)));
            BuildHighway(roads, new Vector3(cC.x - CityHalf(center), 0f, 244f), new Vector3(cW.x + CityHalf(west), 0f, 244f));

            // Ліс з офроадом.
            var forestSpawn = BuildForest();
            spawns.Add(forestSpawn);
            return cities;
        }

        // ------------------------------------------------------------ Траса

        /// <summary>Пряма чотирисмугова траса: подвійна суцільна по центру, пунктир між смугами, краї, відбійники, ліхтарі.</summary>
        static void BuildHighway(Transform parent, Vector3 a, Vector3 b)
        {
            var root = new GameObject("Highway").transform;
            root.SetParent(parent, false);
            Vector3 dir = (b - a);
            float len = dir.magnitude;
            dir /= len;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            var rot = Quaternion.LookRotation(dir);
            Vector3 mid = (a + b) * 0.5f;
            const float W = 17f;

            var road = Cube("HighwayRoad", root, mid + Vector3.down * 0.5f, new Vector3(W, 1f, len + 2f), asphalt, true, rot);
            road.isStatic = true;
            Tile(road, 3.5f);
            // Узбіччя з гравію (трохи світліше), щоб траса не «висіла» на траві.
            foreach (int s in new[] { -1, 1 })
                StaticCube("Shoulder", root, mid + right * s * (W * 0.5f + 1.2f) + Vector3.down * 0.49f, new Vector3(2.4f, 1f, len), curb).transform.rotation = rot;

            // Розмітка.
            foreach (float off in new[] { -0.18f, 0.18f })
                StaticCube("CenterLine", root, mid + right * off + Vector3.up * 0.006f, new Vector3(0.14f, 0.01f, len), lineYellow).transform.rotation = rot;
            foreach (float off in new[] { -W * 0.5f + 0.5f, W * 0.5f - 0.5f })
                StaticCube("EdgeLine", root, mid + right * off + Vector3.up * 0.006f, new Vector3(0.18f, 0.01f, len), roadMark).transform.rotation = rot;
            for (float t = 4f; t < len - 4f; t += 12f)
                foreach (float off in new[] { -4f, 4f })
                    StaticCube("LaneDash", root, a + dir * (t + 2f) + right * off + Vector3.up * 0.006f, new Vector3(0.15f, 0.01f, 4f), roadMark).transform.rotation = rot;

            // Відбійники: стовпчики і стрічка по обох краях.
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 edge = right * s * (W * 0.5f + 0.4f);
                var rail = Cube("GuardRail", root, mid + edge + Vector3.up * 0.62f, new Vector3(0.08f, 0.32f, len), metal, true, rot);
                rail.isStatic = true;
                for (float t = 0f; t <= len; t += 4f)
                    StaticCube("RailPost", root, a + dir * t + edge + Vector3.up * 0.38f + right * s * 0.08f, new Vector3(0.1f, 0.76f, 0.1f), metal);
            }

            // Ліхтарі через 60 м по черзі з боків.
            int k = 0;
            for (float t = 30f; t < len; t += 60f, k++)
            {
                int s = k % 2 == 0 ? 1 : -1;
                Vector3 p = a + dir * t + right * s * (W * 0.5f + 1.6f);
                var pole = Primitive(PrimitiveType.Cylinder, "HwLampPole", root, p + Vector3.up * 4.5f, new Vector3(0.18f, 4.5f, 0.18f), poleMat, true);
                pole.isStatic = true;
                StaticCube("HwLampArm", root, p + Vector3.up * 8.9f - right * s * 1.4f, new Vector3(2.8f, 0.12f, 0.15f), poleMat).transform.rotation = rot;
                StaticCube("HwLamp", root, p + Vector3.up * 8.8f - right * s * 2.7f, new Vector3(0.7f, 0.15f, 0.35f), lineWhite).transform.rotation = rot;
            }
        }

        // ------------------------------------------------------------ Ліс

        /// <summary>
        /// Ліс: пагорби (шум), що м'яко сходять нанівець до країв; три кільцеві ґрунтові стежки з трамплінами;
        /// дерева всюди, крім стежок. Повертає точку старту на стежці.
        /// </summary>
        static WorldSpawn BuildForest()
        {
            EnsureTrees();
            var size = new Vector3(ForestMax.x - ForestMin.x, 40f, ForestMax.z - ForestMin.z);
            const int res = 257;
            var data = new TerrainData { heightmapResolution = res, alphamapResolution = 512 };
            data.size = size;
            // Ассет створюємо одразу: тоді карти текстур (стежки) зберігаються разом з ним.
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            AssetDatabase.DeleteAsset(GeneratedDir + "/ForestTerrain.asset");
            AssetDatabase.CreateAsset(data, GeneratedDir + "/ForestTerrain.asset");

            // --- Стежки: кільця навколо кількох центрів, з'єднані з трасою на сході ---
            var rng = new System.Random(808);
            var trails = new List<List<Vector2>>();
            for (int t = 0; t < 3; t++)
            {
                var c = new Vector2(size.x * (0.25f + 0.25f * t), size.z * (0.35f + 0.15f * (t % 2)));
                float rx = 140f + (float)rng.NextDouble() * 60f, rz = 110f + (float)rng.NextDouble() * 60f;
                var pts = new List<Vector2>();
                for (int i = 0; i <= 64; i++)
                {
                    float a = i / 64f * Mathf.PI * 2f;
                    float wob = 1f + 0.18f * Mathf.Sin(a * 3f + t) + 0.1f * Mathf.Sin(a * 5f + 2f * t);
                    pts.Add(new Vector2(c.x + Mathf.Cos(a) * rx * wob, c.y + Mathf.Sin(a) * rz * wob));
                }
                trails.Add(pts);
            }
            // Вхідна стежка від траси (східний край) до найближчого кільця.
            var entry = new List<Vector2>();
            Vector2 target = trails[2][0];
            for (int i = 0; i <= 20; i++) entry.Add(Vector2.Lerp(new Vector2(size.x + 5f, size.z * 0.45f), target, i / 20f));
            trails.Add(entry);

            // --- Висоти ---
            var h = new float[res, res];
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float u = x / (res - 1f), v = y / (res - 1f);
                float wx = u * size.x, wz = v * size.z;
                float n = Mathf.PerlinNoise(wx * 0.006f + 11f, wz * 0.006f + 7f) * 0.7f + Mathf.PerlinNoise(wx * 0.02f, wz * 0.02f) * 0.3f;
                float edge = Mathf.Min(Mathf.Min(wx, size.x - wx), Mathf.Min(wz, size.z - wz));
                float fall = Mathf.SmoothStep(0f, 1f, edge / 80f);
                h[y, x] = n * 14f * fall / size.y;
            }
            // Стежки трохи згладжують рельєф; через кожні ~70 м — трамплін.
            float cell = size.x / (res - 1f);
            foreach (var tr in trails)
            {
                float along = 0f;
                for (int i = 0; i < tr.Count - 1; i++)
                {
                    Vector2 p0 = tr[i], p1 = tr[i + 1];
                    float segLen = Vector2.Distance(p0, p1);
                    for (float s = 0f; s < segLen; s += 2f)
                    {
                        Vector2 p = Vector2.Lerp(p0, p1, s / segLen);
                        along += 2f;
                        int cx = Mathf.RoundToInt(p.x / size.x * (res - 1)), cz = Mathf.RoundToInt(p.y / size.z * (res - 1));
                        if (cx < 1 || cz < 1 || cx >= res - 1 || cz >= res - 1) continue;
                        float baseH = h[cz, cx];
                        for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = cx + dx, zz = cz + dz;
                            if (xx < 0 || zz < 0 || xx >= res || zz >= res) continue;
                            h[zz, xx] = Mathf.Lerp(h[zz, xx], baseH, 0.35f);
                        }
                        // Трамплін: плавний підйом і різкий обрив по ходу стежки.
                        float phase = along % 70f;
                        if (phase > 54f && phase < 66f)
                        {
                            float ramp = (phase - 54f) / 12f;
                            float add = ramp * 1.6f / size.y;
                            for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                                h[cz + dz, cx + dx] = Mathf.Max(h[cz + dz, cx + dx], baseH + add);
                        }
                    }
                }
            }
            data.SetHeights(0, 0, h);

            // --- Текстури: трава, лісова підстилка, ґрунт стежок ---
            var grassLayer = TerrainLayerFor("ForestGrass", grass.GetTexture("_BaseMap") as Texture2D, grass.GetTexture("_BumpMap") as Texture2D, 5f);
            var floorLayer = TerrainLayerFor("ForestFloor", ForestTexture("ForestFloor", new Color(0.2f, 0.17f, 0.1f), new Color(0.28f, 0.33f, 0.14f)), null, 4f);
            var dirtLayer = TerrainLayerFor("Dirt", ForestTexture("Dirt", new Color(0.33f, 0.24f, 0.16f), new Color(0.45f, 0.36f, 0.25f)), null, 3f);
            data.terrainLayers = new[] { grassLayer, floorLayer, dirtLayer };
            int ar = data.alphamapResolution;
            var alpha = new float[ar, ar, 3];
            var trailMask = new float[ar, ar];
            foreach (var tr in trails)
                for (int i = 0; i < tr.Count - 1; i++)
                {
                    float segLen = Vector2.Distance(tr[i], tr[i + 1]);
                    for (float s = 0f; s < segLen; s += 1f)
                    {
                        Vector2 p = Vector2.Lerp(tr[i], tr[i + 1], s / segLen);
                        int cx = Mathf.RoundToInt(p.x / size.x * (ar - 1)), cz = Mathf.RoundToInt(p.y / size.z * (ar - 1));
                        for (int dz = -3; dz <= 3; dz++)
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            int xx = cx + dx, zz = cz + dz;
                            if (xx < 0 || zz < 0 || xx >= ar || zz >= ar) continue;
                            float d = Mathf.Sqrt(dx * dx + dz * dz);
                            trailMask[zz, xx] = Mathf.Max(trailMask[zz, xx], Mathf.Clamp01(1.4f - d / 2.5f));
                        }
                    }
                }
            for (int y = 0; y < ar; y++)
            for (int x = 0; x < ar; x++)
            {
                float u = x / (ar - 1f), v = y / (ar - 1f);
                float edge = Mathf.Min(Mathf.Min(u * size.x, (1 - u) * size.x), Mathf.Min(v * size.z, (1 - v) * size.z));
                float floor = Mathf.Clamp01(edge / 60f) * Mathf.Clamp01(0.6f + Mathf.PerlinNoise(u * 30f, v * 30f) * 0.6f);
                float dirt = trailMask[y, x];
                float g = Mathf.Clamp01(1f - floor);
                float sum = g * (1 - dirt) + floor * (1 - dirt) + dirt;
                alpha[y, x, 0] = g * (1 - dirt) / sum;
                alpha[y, x, 1] = floor * (1 - dirt) / sum;
                alpha[y, x, 2] = dirt / sum;
            }
            data.SetAlphamaps(0, 0, alpha);

            // --- Дерева (префаби з колайдерами; поза стежками й узліссям) ---
            var protos = new List<TreePrototype>();
            for (int i = 0; i < treeMeshes.Length; i++) protos.Add(new TreePrototype { prefab = TreePrefab(i) });
            data.treePrototypes = protos.ToArray();
            var trees = new List<TreeInstance>();
            int tries = 0;
            while (trees.Count < 5200 && tries++ < 60000)
            {
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
                float wx = u * size.x, wz = v * size.z;
                float edge = Mathf.Min(Mathf.Min(wx, size.x - wx), Mathf.Min(wz, size.z - wz));
                if (edge < 25f && rng.NextDouble() < 0.6) continue;
                // Галявини: місцями дерев менше.
                if (Mathf.PerlinNoise(wx * 0.01f + 3f, wz * 0.01f + 9f) < 0.32f && rng.NextDouble() < 0.8) continue;
                int ax = Mathf.RoundToInt(u * (ar - 1)), az = Mathf.RoundToInt(v * (ar - 1));
                if (NearTrail(trailMask, ax, az, ar, 5)) continue;
                float sc = 0.8f + (float)rng.NextDouble() * 0.6f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0f, v),
                    prototypeIndex = rng.Next(protos.Count),
                    widthScale = sc, heightScale = sc * (0.9f + (float)rng.NextDouble() * 0.3f),
                    rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                    color = Color.white, lightmapColor = Color.white,
                });
            }
            data.treeInstances = trees.ToArray();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Forest";
            go.transform.position = new Vector3(ForestMin.x, -0.01f, ForestMin.z);
            go.isStatic = true;
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.DeleteAsset(GeneratedDir + "/ForestTerrain.mat");
            AssetDatabase.CreateAsset(terrain.materialTemplate, GeneratedDir + "/ForestTerrain.mat");
            terrain.treeDistance = 320f;
            terrain.treeBillboardDistance = 400f;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 300f;

            // Старт — на вхідній стежці біля траси, обличчям у ліс.
            Vector2 s0 = entry[3], s1 = entry[6];
            var start = new Vector3(ForestMin.x + s0.x, 0f, ForestMin.z + s0.y);
            start.y = terrain.SampleHeight(start) + 0.05f;
            Vector2 dir = (s1 - s0).normalized;
            return new WorldSpawn { name = "Ліс", position = start, yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg };
        }

        static bool NearTrail(float[,] mask, int x, int z, int res, int r)
        {
            for (int dz = -r; dz <= r; dz += 2)
            for (int dx = -r; dx <= r; dx += 2)
            {
                int xx = x + dx, zz = z + dz;
                if (xx < 0 || zz < 0 || xx >= res || zz >= res) continue;
                if (mask[zz, xx] > 0.05f) return true;
            }
            return false;
        }

        static TerrainLayer TerrainLayerFor(string name, Texture2D albedo, Texture2D normal, float tile)
        {
            string path = $"{GeneratedDir}/{name}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null)
            {
                l = new TerrainLayer();
                AssetDatabase.CreateAsset(l, path);
            }
            // Альфа текстури в URP-терені = гладкість; без неї земля «мокро» блищить.
            if (albedo != null)
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(albedo));
                if (imp != null && imp.alphaSource != TextureImporterAlphaSource.None)
                {
                    imp.alphaSource = TextureImporterAlphaSource.None;
                    imp.SaveAndReimport();
                }
            }
            l.diffuseTexture = albedo;
            l.normalMapTexture = normal;
            l.tileSize = new Vector2(tile, tile);
            l.smoothness = 0f;
            l.metallic = 0f;
            EditorUtility.SetDirty(l);
            return l;
        }

        /// <summary>Шумова текстура для ґрунту / лісової підстилки (два кольори, камінчики).</summary>
        static Texture2D ForestTexture(string name, Color a, Color b)
        {
            string path = $"{TexturesDir}/{name}.png";
            if (!File.Exists(path))
            {
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var big = Fbm(n, 8, 4, 0.55f, name.Length * 7);
                var fine = Fbm(n, 64, 2, 0.5f, name.Length * 13);
                var r = new System.Random(name.Length);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float t = big[y * n + x] * 0.7f + fine[y * n + x] * 0.3f;
                    var c = Color.Lerp(a, b, t);
                    if (r.NextDouble() < 0.01) c *= 1.4f;
                    tex.SetPixel(x, y, c);
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.anisoLevel = 4;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Префаб дерева для Terrain: сітка, LOD (далеко — не малювати), колайдер стовбура.</summary>
        static GameObject TreePrefab(int i)
        {
            string dir = "Assets/Prefabs/Trees";
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Trees");
            var go = new GameObject("Tree" + i);
            go.AddComponent<MeshFilter>().sharedMesh = treeMeshes[i];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = treeMats;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.25f;
            col.height = 4f;
            col.center = new Vector3(0f, 2f, 0f);
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.012f, new Renderer[] { mr }) });
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{dir}/Tree{i}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }
    }
}
