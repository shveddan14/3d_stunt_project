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

        // Для карти: траси й стежки (світові координати).
        static readonly List<List<Vector3>> mapTrails = new List<List<Vector3>>();

        /// <summary>Будує всі міста, траси й ліс. Повертає системи трафіку і точки старту (крім парковки).</summary>
        static List<TrafficSystem> BuildWorld(out List<WorldSpawn> spawns)
        {
            spawns = new List<WorldSpawn>();
            var cities = new List<TrafficSystem>();
            mapTrails.Clear();
            highways.Clear();

            // Запасна трав'яна рівнина далеко за краями ландшафту (під ним).
            var lawn = Cube("Grass", null, new Vector3(0f, -0.65f, 700f), new Vector3(6000f, 1f, 6000f), grass, true);
            lawn.isStatic = true;
            Tile(lawn, 5f);

            // Міста більші (7 × 7 перехресть, Західне 6 × 6), з кривими вулицями й пагорбами.
            var center = BuildCity(new CityConfig
            {
                name = "City", origin = new Vector3(-144f, 0f, 100f), nx = 7, nz = 7, connectorFromParking = true,
                pedsPerBlock = 4, cars = 60, curveAmp = 10f, hillAmp = 6f,
            });
            var east = BuildCity(new CityConfig
            {
                name = "City_East", origin = new Vector3(1056f, 0f, 100f), nx = 7, nz = 7, seed = 7301,
                tallCenter = 85f, tallEdge = 28f, brickShare = 0.2f, parkChance = 0.08f, cars = 56, pedsPerBlock = 3,
                curveAmp = 7f, hillAmp = 4f,
            });
            var north = BuildCity(new CityConfig
            {
                name = "City_North", origin = new Vector3(-144f, 0f, 1250f), nx = 7, nz = 7, seed = 9157,
                tallCenter = 24f, tallEdge = 11f, brickShare = 0.85f, parkChance = 0.2f, cars = 46, pedsPerBlock = 3,
                curveAmp = 13f, hillAmp = 8f,
            });
            var west = BuildCity(new CityConfig
            {
                name = "City_West", origin = new Vector3(-1308f, 0f, 172f), nx = 6, nz = 6, seed = 4423,
                tallCenter = 18f, tallEdge = 8f, brickShare = 0.4f, parkChance = 0.35f, cars = 34, pedsPerBlock = 3, trolley = false,
                curveAmp = 14f, hillAmp = 6f,
            });
            cities.AddRange(new[] { center, east, north, west });

            WorldSpawn CitySpawn(string n, TrafficSystem t)
            {
                Vector3 flat = t.Node(1, 0) + new Vector3(t.laneOffset, 0f, t.roadWidth * 0.5f + 12f);
                Vector3 f = t.WarpDir(flat, Vector3.forward);
                return new WorldSpawn { name = n, position = t.Warp(flat), yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg };
            }
            spawns.Add(CitySpawn("Місто", center));
            spawns.Add(CitySpawn("Східне місто", east));
            spawns.Add(CitySpawn("Північне місто", north));
            spawns.Add(CitySpawn("Західне місто", west));

            // Траси: від центрального міста до кожного — плавні криві (біля міст прямі, по лінії вулиці).
            float CityHalf(TrafficSystem t) => (Mathf.Max(t.nx, t.nz) - 1) * t.spacing * 0.5f + (t.roadWidth + 40f) * 0.5f;
            Vector3 cC = center.Center, cE = east.Center, cN = north.Center, cW = west.Center;
            highways.Add(PlanHighway(new Vector3(cC.x + CityHalf(center), 0f, 244f), new Vector3(cE.x - CityHalf(east), 0f, 244f), 11));
            highways.Add(PlanHighway(new Vector3(0f, 0f, cC.z + CityHalf(center)), new Vector3(0f, 0f, cN.z - CityHalf(north)), 22));
            highways.Add(PlanHighway(new Vector3(cC.x - CityHalf(center), 0f, 244f), new Vector3(cW.x + CityHalf(west), 0f, 244f), 33));

            // Ландшафт: ліс уздовж трас і великий ліс, стежки, з'їзди (додає розриви у відбійниках).
            var forestSpawn = BuildLandscape(cities);
            spawns.Add(forestSpawn);

            var roads = new GameObject("Highways").transform;
            foreach (var h in highways) BuildCurvyHighway(roads, h);
            BuildHighwayTraffic(null); // окремо від «Highways»: їх оптимізатор зливає в одну сітку
            return cities;
        }

        /// <summary>Машини на трасах: по обидва боки, в обох смугах, з проміжками 110–190 м.</summary>
        static void BuildHighwayTraffic(Transform parent)
        {
            var root = new GameObject("HighwayTraffic");
            root.transform.SetParent(parent, false);
            var traffic = root.AddComponent<HighwayTraffic>();
            var rng = new System.Random(5150);
            var roadList = new List<HighwayTraffic.Road>();
            var cars = new List<HighwayCar>();
            for (int r = 0; r < highways.Count; r++)
            {
                var h = highways[r];
                roadList.Add(new HighwayTraffic.Road { points = h.pts.ToArray() });
                float L = h.Length;
                foreach (int dir in new[] { 1, -1 })
                for (int slot = 0; slot < 2; slot++)
                {
                    float s = 20f + (float)rng.NextDouble() * 80f;
                    while (s < L - 40f)
                    {
                        var go = new GameObject("HighwayCar");
                        go.transform.SetParent(root.transform, false);
                        var paint = carPaints[rng.Next(carPaints.Length)];
                        var wheels = BuildCarModel(go.transform, rng.NextDouble() < 0.1, paint, out float carLength, out float wr);
                        var box = go.AddComponent<BoxCollider>();
                        box.size = new Vector3(1.8f, 1.3f, carLength);
                        box.center = new Vector3(0f, 0.92f, 0f);
                        var rb = go.AddComponent<Rigidbody>();
                        rb.isKinematic = true;
                        rb.mass = 1400f;
                        var car = go.AddComponent<HighwayCar>();
                        car.road = r;
                        car.dir = dir;
                        car.slot = slot;
                        car.s = s;
                        // Ліва смуга швидша: 95–115 км/год, права 75–95.
                        car.cruise = (slot == 0 ? 26.5f : 21f) + (float)rng.NextDouble() * 5.5f;
                        car.length = carLength;
                        car.wheels = wheels;
                        car.wheelRadius = wr;
                        SceneOptimizer.CombineDynamic(go.transform, t => t.name == "Wheel");
                        var lod = go.AddComponent<LODGroup>();
                        lod.SetLODs(new[] { new LOD(0.01f, go.GetComponentsInChildren<Renderer>()) });
                        cars.Add(car);
                        s += 110f + (float)rng.NextDouble() * 80f;
                    }
                }
            }
            traffic.roads = roadList.ToArray();
            traffic.cars = cars.ToArray();
            Debug.Log($"[Stunt] Машин на трасах: {cars.Count}");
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
            var far = new GameObject("LOD1");
            far.transform.SetParent(go.transform, false);
            far.AddComponent<MeshFilter>().sharedMesh = treeLodMeshes[i];
            var mr1 = far.AddComponent<MeshRenderer>();
            mr1.sharedMaterials = treeMats;
            mr1.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.05f, new Renderer[] { mr }), new LOD(0.006f, new Renderer[] { mr1 }) });
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{dir}/Tree{i}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }
    }
}
