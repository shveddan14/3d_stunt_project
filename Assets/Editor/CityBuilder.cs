using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Місто для PrototypeSceneBuilder: сітка доріг з розміткою і зебрами, тротуари, квартали з будинками
    /// і сквериками, світлофори, ліхтарі і машини трафіку. Все з простих форм — потім можна замінити
    /// будинки й машини на готові моделі, логіка трафіку від цього не зміниться.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const string TexturesDir = "Assets/Textures";

        static Material sidewalk, roadMark, glass, roofMat, trunk, leaves, carDark, headlight, taillight, rimMetal, poleMat;
        static Material[] facades, carPaints, shirts, trousers, skins, hairs;
        static Material sneakerBlack;

        /// <summary>Параметри одного міста.</summary>
        class CityConfig
        {
            public string name = "City";
            public Vector3 origin = new Vector3(-144f, 0f, 100f);
            public int nx = 5, nz = 5;
            public int seed = 20261129;
            public float tallCenter = 55f, tallEdge = 14f;   // висота будинків у центрі й на околиці
            public float parkChance = 0.15f;
            public float brickShare = 0.5f;                   // частка цегляних фасадів
            public int cars = 36;
            public int pedsPerBlock = 4;
            public bool connectorFromParking;
            public bool trolley = true;                        // тролейбусні дроти над вулицями
            public float curveAmp = 10f;                       // наскільки вигинаються вулиці, м
            public float hillAmp = 6f;                         // висота пагорбів, м
        }

        static CityConfig curCity = new CityConfig();
        static bool cityAssetsReady;

        /// <summary>Будує місто (сітка вулиць, квартали, світлофори, трафік, пішоходи) і повертає його систему трафіку.</summary>
        static TrafficSystem BuildCity(CityConfig cfg)
        {
            curCity = cfg;
            if (!cityAssetsReady)
            {
                CreateCityMaterials();
                sidewalk = PolyHavenSetup.Surface("concrete_pavement", 0.8f);
                TexturizeSurfaces(null, null, grass);
                cityAssetsReady = true;
            }
            var root = new GameObject(cfg.name).transform;
            root.gameObject.AddComponent<CityMarker>();

            var sysGo = new GameObject("TrafficSystem");
            sysGo.transform.SetParent(root, false);
            var sys = sysGo.AddComponent<TrafficSystem>();
            sys.origin = cfg.origin;
            sys.nx = cfg.nx;
            sys.nz = cfg.nz;
            // Криві вулиці й пагорби — свої для кожного міста.
            var wr = new System.Random(cfg.seed * 31 + 7);
            float Ph() => (float)wr.NextDouble() * Mathf.PI * 2f;
            sys.curveAmp = cfg.curveAmp;
            sys.hillAmp = cfg.hillAmp;
            sys.warpPhase = new Vector4(Ph(), Ph(), Ph(), Ph());
            sys.hillPhase = new Vector4(Ph(), Ph(), Ph(), Ph());
            sys.redOn = Lamp("LightRedOn", new Color(1f, 0.1f, 0.05f), true);
            sys.redOff = Lamp("LightRedOff", new Color(0.25f, 0.04f, 0.03f), false);
            sys.yellowOn = Lamp("LightYellowOn", new Color(1f, 0.75f, 0.05f), true);
            sys.yellowOff = Lamp("LightYellowOff", new Color(0.25f, 0.2f, 0.03f), false);
            sys.greenOn = Lamp("LightGreenOn", new Color(0.1f, 1f, 0.3f), true);
            sys.greenOff = Lamp("LightGreenOff", new Color(0.03f, 0.22f, 0.08f), false);

            float W = sys.roadWidth, S = sys.spacing;
            Vector3 min = sys.Node(0, 0), max = sys.Node(sys.nx - 1, sys.nz - 1);
            Vector3 center = (min + max) * 0.5f;
            float extent = Mathf.Max(max.x - min.x, max.z - min.z) + W + 40f;
            sys.activeRadius = extent * 0.5f + 300f;
            int lampPointsFrom = nightLampPoints.Count;

            // Асфальт під усім містом; квартали — підняті тротуарні плити.
            var ground = Cube("CityAsphalt", root, new Vector3(center.x, -0.5f, center.z),
                new Vector3(extent, 1f, extent), asphalt, true);
            ground.isStatic = true;
            Tile(ground, 3.5f);

            if (cfg.connectorFromParking)
            {
                // Дорога від парковки (північний край z = 50) до південної вулиці міста.
                float connLen = min.z - W * 0.5f - 50f;
                var conn = Cube("ConnectorRoad", root, new Vector3(0f, -0.5f, 50f + connLen * 0.5f),
                    new Vector3(W, 1f, connLen + 1f), asphalt, true);
                conn.isStatic = true;
                Tile(conn, 3.5f);
                for (float z = 53f; z < 50f + connLen - 2f; z += 6f)
                    StaticCube("Dash", root, new Vector3(0f, 0.006f, z + 1.5f), new Vector3(0.15f, 0.01f, 3f), roadMark);
            }

            var blocks = new GameObject("Blocks").transform;
            blocks.SetParent(root, false);
            var marks = new GameObject("RoadMarkings").transform;
            marks.SetParent(root, false);
            var lightsRoot = new GameObject("TrafficLights").transform;
            lightsRoot.SetParent(root, false);
            var lamps = new GameObject("StreetLamps").transform;
            lamps.SetParent(root, false);

            var rng = new System.Random(cfg.seed);

            // --- Квартали: у центрі — готель-вежа, ближче до краю — площа з дзвіницею ---
            int hi = (sys.nx - 2) / 2, hj = (sys.nz - 2) / 2;
            int ci = Mathf.Max(0, hi - 1), cj = Mathf.Min(sys.nz - 2, hj + 1);
            for (int i = 0; i < sys.nx - 1; i++)
            for (int j = 0; j < sys.nz - 1; j++)
            {
                Vector3 c = (sys.Node(i, j) + sys.Node(i + 1, j + 1)) * 0.5f;
                float size = S - W;
                var landmark = i == hi && j == hj && cfg.tallCenter > 30f ? Landmark.Hotel
                    : i == ci && j == cj && (i != hi || j != hj) ? Landmark.Church : Landmark.None;
                if (i == 0 && j == 0 && sys.nx >= 4 && sys.nz >= 4)
                    BuildDepot(blocks, c, size, cfg.trolley, new System.Random(cfg.seed * 13 + 5)); // депо: тут заробляють гроші
                else BuildBlock(blocks, c, size, rng, Vector3.Distance(c, center) / (extent * 0.5f), landmark);
            }

            // --- Розмітка: пунктир по осі і зебри перед перехрестями ---
            for (int i = 0; i < sys.nx; i++)
            for (int j = 0; j < sys.nz; j++)
            for (int d = 0; d < 2; d++) // лише північ і схід, щоб кожна дорога рахувалась раз
            {
                if (!sys.HasRoad(i, j, d)) continue;
                Vector3 a = sys.Node(i, j), dir = TrafficSystem.Dir(d);
                Vector3 right = TrafficSystem.Right(d);
                float len = S - W;
                for (float t = 6f; t < len - 6f; t += 6f)
                {
                    Vector3 p = a + dir * (W * 0.5f + t + 1.5f);
                    var dash = StaticCube("Dash", marks, new Vector3(p.x, 0.006f, p.z), new Vector3(0.15f, 0.01f, 3f), roadMark);
                    dash.transform.rotation = Quaternion.LookRotation(dir);
                }
                // Каналізаційний люк десь на смузі.
                Vector3 mh = a + dir * (W * 0.5f + 10f + (float)rng.NextDouble() * (len - 20f))
                             + right * (rng.Next(2) == 0 ? sys.laneOffset : -sys.laneOffset);
                PlaceProp(PolyHavenSetup.Prefab("Manhole"), marks, new Vector3(mh.x, -0.035f, mh.z), rng.Next(360));
            }
            for (int i = 0; i < sys.nx; i++)
            for (int j = 0; j < sys.nz; j++)
            for (int d = 0; d < 4; d++)
            {
                if (!sys.HasRoad(i, j, d)) continue;
                Vector3 dir = TrafficSystem.Dir(d), right = TrafficSystem.Right(d);
                Vector3 mid = sys.Node(i, j) + dir * (W * 0.5f + 1.6f);
                for (int k = 0; k < 6; k++)
                {
                    Vector3 p = mid + right * (-W * 0.5f + 1f + k * (W - 2f) / 5f);
                    var stripe = StaticCube("Zebra", marks, new Vector3(p.x, 0.006f, p.z), new Vector3(0.55f, 0.01f, 2.6f), roadMark);
                    stripe.transform.rotation = Quaternion.LookRotation(dir);
                }
            }

            // --- Світлофори: для кожного під'їзду до перехрестя, на правому розі ---
            var lightList = new System.Collections.Generic.List<TrafficLightVisual>();
            for (int i = 0; i < sys.nx; i++)
            for (int j = 0; j < sys.nz; j++)
            for (int d = 0; d < 4; d++)
            {
                // Машина під'їжджає з напрямком d, якщо є дорога з протилежного боку.
                if (!sys.HasRoad(i, j, (d + 2) & 3)) continue;
                lightList.Add(BuildTrafficLight(lightsRoot, sys, i, j, d));
            }
            sys.lights = lightList.ToArray();

            // --- Ліхтарі вздовж тротуарів ---
            for (int i = 0; i < sys.nx - 1; i++)
            for (int j = 0; j < sys.nz - 1; j++)
            {
                if (i == 0 && j == 0 && sys.nx >= 4 && sys.nz >= 4) continue; // двір депо — без ліхтарів на виїзді
                Vector3 c = (sys.Node(i, j) + sys.Node(i + 1, j + 1)) * 0.5f;
                float h = (S - W) * 0.5f - 0.8f;
                foreach (var off in new[] { new Vector3(h, 0, 0), new Vector3(-h, 0, 0), new Vector3(0, 0, h), new Vector3(0, 0, -h) })
                    BuildStreetLamp(lamps, c + off, -off.normalized);
            }

            if (cfg.trolley) BuildTrolleyWires(root, sys);

            // Міський транспорт: маршрути й зупинки (зупинки гнуться разом з вулицями).
            var transitRng = new System.Random(cfg.seed * 17 + 3);
            var routes = PlanTransit(root, sys, transitRng, out var stopsRoot);

            // Криві вулиці й пагорби: гнемо все збудоване (машини й пішоходи гнуться самі на ходу).
            WarpCityStatic(root, sys, lightsRoot, lamps, stopsRoot);
            for (int k = lampPointsFrom; k < nightLampPoints.Count; k++) nightLampPoints[k] = sys.Warp(nightLampPoints[k]);

            // --- Машини ---
            EnsureCarMeshes();
            var carsRoot = new GameObject("Traffic").transform;
            carsRoot.SetParent(root, false);
            int placed = 0;
            for (int i = 0; i < sys.nx && placed < cfg.cars; i++)
            for (int j = 0; j < sys.nz && placed < cfg.cars; j++)
            for (int d = 0; d < 4 && placed < cfg.cars; d++)
            {
                if (!sys.HasRoad(i, j, d) || rng.NextDouble() < 0.55) continue;
                BuildCar(carsRoot, sys, i, j, d, 0.15f + (float)rng.NextDouble() * 0.6f, rng);
                placed++;
            }
            BuildTransitVehicles(carsRoot, sys, routes, cfg.trolley, transitRng);
            if (routes.Count > 0) BuildPlayerBus(root, sys, routes[0], cfg.trolley, transitRng);

            // --- Пішоходи: по кілька на кожен квартал ---
            var pedRoot = new GameObject("Pedestrians").transform;
            pedRoot.SetParent(root, false);
            for (int i = 0; i < sys.nx - 1; i++)
            for (int j = 0; j < sys.nz - 1; j++)
            for (int k = 0; k < cfg.pedsPerBlock; k++)
                BuildPedestrian(pedRoot, sys, i, j, k % 2 == 0 ? 1 : -1, (k / 2) % 2 == 0 ? 1 : -1, (float)rng.NextDouble(), rng);

            sys.carsRoot = carsRoot.gameObject;
            sys.pedsRoot = pedRoot.gameObject;
            return sys;
        }

        // ------------------------------------------------------------ Пішохід

        static readonly string[] PersonPartNames = { "Body", "Leg_L", "Leg_R", "Arm_L", "Arm_R" };

        class PersonVariant
        {
            public Mesh[] meshes = new Mesh[5];
            public Material[][] mats = new Material[5][];
            public Vector3[] pivots = new Vector3[5];
            public bool phone, pockets;
        }

        static PersonVariant[] personVariants;

        /// <summary>Кілька статур/зачісок (спільні сітки); кольори одягу кожному пішоходу свої.</summary>
        static void EnsurePersonVariants()
        {
            if (personVariants != null && personVariants[0].meshes[0] != null) return;
            // Як на вулиці з референсу: пуховики й худі, джинси, білі кросівки, дехто з телефоном у руці.
            var specs = new (Outfit outfit, bool longHair, bool skirt, bool phone, bool beanie, bool hood, bool backpack, bool pockets, bool filming, bool hoodUp)[]
            {
                (Outfit.Puffer, false, false, false, false, false, false, true, false, false),
                (Outfit.Puffer, false, false, true, true, true, false, false, false, false),
                (Outfit.Puffer, true, false, true, false, false, false, false, false, false),
                (Outfit.Puffer, true, true, false, false, false, false, true, false, false),
                (Outfit.Hoodie, false, false, false, false, true, false, true, false, true),
                (Outfit.Puffer, false, false, true, false, true, true, false, false, false),
                (Outfit.Puffer, false, false, false, false, false, true, true, false, false),
                (Outfit.Hoodie, false, false, false, false, true, true, false, true, false),
                (Outfit.Puffer, false, false, false, false, true, false, false, true, false),
            };
            personVariants = new PersonVariant[specs.Length];
            for (int v = 0; v < specs.Length; v++)
            {
                var sp = specs[v];
                var tmp = new GameObject("PersonTemplate");
                var (l, r, a, b) = BuildPerson(tmp.transform, shirts[0], trousers[0], skins[0], hairs[0], sneakerMat, sp.longHair, sp.skirt,
                    sp.outfit, sp.phone, sp.beanie, sp.hood, false, sp.backpack, sp.pockets, sp.filming, sp.hoodUp);
                var pv = personVariants[v] = new PersonVariant { phone = sp.phone || sp.filming, pockets = sp.pockets };
                var ts = new[] { tmp.transform, l, r, a, b };
                for (int i = 0; i < 5; i++)
                {
                    pv.meshes[i] = SaveMesh(ts[i].GetComponent<MeshFilter>().sharedMesh, $"Person{v}_{PersonPartNames[i]}");
                    pv.mats[i] = ts[i].GetComponent<MeshRenderer>().sharedMaterials;
                    pv.pivots[i] = ts[i].localPosition;
                }
                Object.DestroyImmediate(tmp);
            }
        }

        static void BuildPedestrian(Transform parent, TrafficSystem sys, int bi, int bj, int sx, int sz, float progress, System.Random rng)
        {
            var go = new GameObject("Pedestrian");
            go.transform.SetParent(parent, false);
            float h = 0.92f + (float)rng.NextDouble() * 0.16f; // зріст 1.65–1.9 м
            var body = Empty("Body", go.transform, Vector3.zero);
            body.localScale = Vector3.one * h;

            EnsurePersonVariants();
            var pv = personVariants[rng.Next(personVariants.Length)];
            var shirt = shirts[rng.Next(shirts.Length)];
            var pantsM = trousers[rng.Next(trousers.Length)];
            var skin = skins[rng.Next(skins.Length)];
            var hair = hairs[rng.Next(hairs.Length)];
            var shoe = rng.NextDouble() < 0.75 ? sneakerMat : sneakerBlack;
            Material Map(Material m) => m == shirts[0] ? shirt : m == trousers[0] ? pantsM : m == skins[0] ? skin : m == hairs[0] ? hair
                : m == sneakerMat ? shoe : m;
            var parts = new Transform[5];
            var renderers = new List<Renderer>();
            for (int i = 0; i < 5; i++)
            {
                var t = i == 0 ? body : Empty(PersonPartNames[i], body, pv.pivots[i]);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = pv.meshes[i];
                var mr = t.gameObject.AddComponent<MeshRenderer>();
                var mats = new Material[pv.mats[i].Length];
                for (int k = 0; k < mats.Length; k++) mats[k] = Map(pv.mats[i][k]);
                mr.sharedMaterials = mats;
                renderers.Add(mr);
                parts[i] = t;
            }
            var legL = parts[1]; var legR = parts[2]; var armL = parts[3]; var armR = parts[4];
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.02f, renderers.ToArray()) });

            var cap = go.AddComponent<CapsuleCollider>();
            cap.isTrigger = true;
            cap.radius = 0.3f;
            cap.height = 1.8f * h;
            cap.center = new Vector3(0f, 0.9f * h, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = 70f;

            var ped = go.AddComponent<Pedestrian>();
            ped.system = sys;
            ped.startBi = bi;
            ped.startBj = bj;
            ped.startSx = sx;
            ped.startSz = sz;
            ped.startProgress = progress;
            ped.walkSpeed = 1.1f + (float)rng.NextDouble() * 0.5f;
            ped.legL = legL;
            ped.legR = legR;
            // Рука з телефоном і руки в кишенях не махають.
            ped.armL = pv.pockets ? null : armL;
            ped.armR = pv.phone || pv.pockets ? null : armR;
        }

        // ------------------------------------------------------------ Квартал

        static void BuildBlock(Transform parent, Vector3 c, float size, System.Random rng, float edge01, Landmark landmark)
        {
            var block = new GameObject("Block").transform;
            block.SetParent(parent, false);
            block.localPosition = c;

            // Тротуарна плита з бордюром 15 см.
            var slab = StaticCube("Sidewalk", block, new Vector3(0f, 0.075f, 0f), new Vector3(size, 0.15f, size), sidewalk, true);
            Tile(slab, 2.5f);

            // Квартал-сквер (2 × 2 газони з деревами) або суцільна забудова старого міста.
            if (landmark == Landmark.None && rng.NextDouble() < curCity.parkChance)
            {
                float lot = (size - 8f) * 0.5f - 1f;
                for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                    BuildPark(block, new Vector3((a - 0.5f) * (lot + 2f), 0f, (b - 0.5f) * (lot + 2f)), lot, rng);
            }
            else BuildClassicBlock(block, size, rng, edge01, landmark);

            // Вулична дрібнота (Poly Haven): гідрант, лавки, електрощиток.
            float e = size * 0.5f;
            int sx = rng.Next(2) * 2 - 1, sz = rng.Next(2) * 2 - 1;
            PlaceProp(PolyHavenSetup.Prefab("Hydrant"), block, c + new Vector3(sx * (e - 0.7f), 0.15f, sz * (e - 10f)), rng.Next(360));
            PlaceProp(PolyHavenSetup.Prefab("UtilityBox"), block, c + new Vector3(-sx * (e - 9f), 0.15f, -sz * (e - 0.8f)), sz > 0 ? 180f : 0f);
            var bench = PolyHavenSetup.Prefab("Bench");
            // Лавки між доріжкою і будинками, обличчям до дороги.
            PlaceProp(bench, block, c + new Vector3(e - 3.4f, 0.15f, ((float)rng.NextDouble() - 0.5f) * 20f), 90f);
            PlaceProp(bench, block, c + new Vector3(-(e - 3.4f), 0.15f, ((float)rng.NextDouble() - 0.5f) * 20f), -90f);
            PlaceProp(bench, block, c + new Vector3(((float)rng.NextDouble() - 0.5f) * 20f, 0.15f, e - 3.4f), 0f);
        }

        static void BuildPark(Transform block, Vector3 lc, float lot, System.Random rng)
        {
            Tile(StaticCube("Lawn", block, lc + new Vector3(0f, 0.16f, 0f), new Vector3(lot, 0.03f, lot), grass), 5f);
            var bench = PolyHavenSetup.Prefab("Bench");
            Vector3 bc = block.position + lc;
            PlaceProp(bench, block, bc + new Vector3(-lot * 0.25f, 0.18f, -lot * 0.5f + 1.2f), 180f);
            PlaceProp(bench, block, bc + new Vector3(lot * 0.25f, 0.18f, lot * 0.5f - 1.2f), 0f);
            for (int k = 0; k < 5; k++)
            {
                Vector3 p = lc + new Vector3(((float)rng.NextDouble() - 0.5f) * lot * 0.8f, 0.16f, ((float)rng.NextDouble() - 0.5f) * lot * 0.8f);
                PlaceTree(block, block.position + p, rng);
            }
        }

        // ------------------------------------------------------------ Вулиця

        static TrafficLightVisual BuildTrafficLight(Transform parent, TrafficSystem sys, int i, int j, int d)
        {
            float W = sys.roadWidth;
            Vector3 dir = TrafficSystem.Dir(d), right = TrafficSystem.Right(d);
            // Правий кут перед перехрестям, на тротуарі.
            Vector3 basePos = sys.Node(i, j) - dir * (W * 0.5f + 3.6f) + right * (W * 0.5f + 1.2f);
            var go = new GameObject($"TrafficLight_{i}_{j}_{d}");
            go.transform.SetParent(parent, false);
            go.transform.position = basePos;
            go.transform.rotation = Quaternion.LookRotation(-dir); // обличчям до машин
            var pole = Primitive(PrimitiveType.Cylinder, "Pole", go.transform, new Vector3(0f, 2.15f, 0f),
                new Vector3(0.14f, 2.0f, 0.14f), carDark, true);
            pole.isStatic = true;
            Cube("Head", go.transform, new Vector3(0f, 4.6f, 0f), new Vector3(0.38f, 1.1f, 0.3f), carDark, false);
            var vis = go.AddComponent<TrafficLightVisual>();
            vis.i = i;
            vis.j = j;
            vis.dir = d;
            vis.red = Lens(go.transform, 4.95f, sys.redOff);
            vis.yellow = Lens(go.transform, 4.6f, sys.yellowOff);
            vis.green = Lens(go.transform, 4.25f, sys.greenOff);
            return vis;
        }

        static Renderer Lens(Transform light, float y, Material m)
        {
            var lens = Primitive(PrimitiveType.Sphere, "Lens", light, new Vector3(0f, y, 0.16f), new Vector3(0.24f, 0.24f, 0.08f), m, false);
            return lens.GetComponent<Renderer>();
        }

        static void BuildStreetLamp(Transform parent, Vector3 pos, Vector3 towardRoad)
        {
            var go = new GameObject("StreetLamp");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(-towardRoad);
            var pole = Primitive(PrimitiveType.Cylinder, "Pole", go.transform, new Vector3(0f, 2.9f, 0f),
                new Vector3(0.16f, 2.75f, 0.16f), poleMat, true);
            pole.isStatic = true;
            Primitive(PrimitiveType.Cylinder, "Base", go.transform, new Vector3(0f, 0.35f, 0f), new Vector3(0.3f, 0.2f, 0.3f), poleMat, false);
            var head = PolyHavenSetup.Prefab("LampHead");
            if (head != null)
            {
                var h = (GameObject)PrefabUtility.InstantiatePrefab(head, go.transform);
                h.transform.localPosition = new Vector3(0f, 4.6f, 0.02f);
                h.transform.localRotation = Quaternion.identity;
                h.transform.localScale = Vector3.one * 1.25f;
                // Де лампа — для нічного світла.
                var rs = h.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    // Плафон має свою лампу (street_lamp_02_bulb) — вона й світиться; тут лише точка для світла.
                    nightLampPoints.Add(new Vector3(b.center.x, b.min.y, b.center.z));
                }
            }
            else
            {
                Cube("Arm", go.transform, new Vector3(0f, 6.1f, 0.6f), new Vector3(0.12f, 0.12f, 1.3f), metal, false);
                Cube("Lamp", go.transform, new Vector3(0f, 6.0f, 1.2f), new Vector3(0.35f, 0.15f, 0.6f), LampGlow(), false);
                nightLampPoints.Add(go.transform.TransformPoint(new Vector3(0f, 5.9f, 1.2f)));
            }
        }

        // ------------------------------------------------------------ Машина

        static void BuildCar(Transform parent, TrafficSystem sys, int i, int j, int d, float progress, System.Random rng)
        {
            var go = new GameObject("Car");
            go.transform.SetParent(parent, false);
            go.transform.position = sys.LaneStart(i, j, d);
            go.transform.rotation = Quaternion.LookRotation(TrafficSystem.Dir(d));

            var paint = carPaints[rng.Next(carPaints.Length)];
            var wheels = BuildCarModel(go.transform, rng.NextDouble() < 0.15, paint, out float carLength, out float r);

            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1.8f, 1.3f, carLength);
            box.center = new Vector3(0f, 0.92f, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = 1300f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var car = go.AddComponent<TrafficCar>();
            car.system = sys;
            car.startI = i;
            car.startJ = j;
            car.startDir = d;
            car.startProgress = progress;
            car.maxSpeed = 9f + (float)rng.NextDouble() * 4f; // 32–47 км/год
            car.wheels = wheels;
            car.length = carLength;
            car.wheelRadius = r;

            // Оптимізація: нерухомі частини машини — одна сітка, кожне колесо — одна сітка; далеко — не малюється.
            SceneOptimizer.CombineDynamic(go.transform, t => t.name == "Wheel");
            var carLod = go.AddComponent<LODGroup>();
            carLod.SetLODs(new[] { new LOD(0.012f, go.GetComponentsInChildren<Renderer>()) });
        }

        // ------------------------------------------------------------ Матеріали

        static void CreateCityMaterials()
        {
            EnsureFolder(TexturesDir);
            var windowTex = WindowTexture();
            sidewalk = Mat("Sidewalk", new Color(0.6f, 0.6f, 0.58f), 0.15f);
            roadMark = Mat("RoadMark", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            glass = Mat("CarGlass", new Color(0.12f, 0.15f, 0.2f), 0.9f, 0.2f);
            roofMat = Mat("Roof", new Color(0.3f, 0.3f, 0.32f), 0.1f);
            trunk = Mat("Trunk", new Color(0.32f, 0.22f, 0.14f), 0.1f);
            leaves = Mat("Leaves", new Color(0.2f, 0.42f, 0.16f), 0.1f);
            carDark = Mat("CarDark", new Color(0.06f, 0.06f, 0.07f), 0.4f);
            headlight = Mat("CarHeadlight", new Color(1f, 0.97f, 0.85f), 0.9f);
            taillight = Mat("CarTaillight", new Color(0.8f, 0.05f, 0.05f), 0.8f);
            // Габарити світяться і вдень (як на фото); уночі DayNight робить їх яскравішими.
            taillight.EnableKeyword("_EMISSION");
            taillight.SetColor("_EmissionColor", new Color(0.9f, 0.04f, 0.03f));
            taillight.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            rimMetal = Mat("RimMetal", new Color(0.72f, 0.73f, 0.75f), 0.85f, 1f);
            poleMat = Mat("LampPole", new Color(0.16f, 0.17f, 0.18f), 0.45f, 0.6f);

            var tints = new[]
            {
                new Color(0.82f, 0.78f, 0.7f), new Color(0.7f, 0.72f, 0.75f), new Color(0.62f, 0.5f, 0.42f),
                new Color(0.88f, 0.86f, 0.82f), new Color(0.55f, 0.6f, 0.66f), new Color(0.75f, 0.62f, 0.52f),
            };
            // Стіни: справжня цегла або штукатурка (Poly Haven) поверх сітки вікон; скло блищить.
            var brick = PolyHavenSetup.Surface("factory_brick");
            var plaster = PolyHavenSetup.Surface("grey_plaster");
            var (facadeTex, facadeMask) = FacadeTextures();
            tints = new[]
            {
                new Color(0.95f, 0.93f, 0.9f), new Color(0.92f, 0.9f, 0.86f), new Color(0.8f, 0.82f, 0.86f),
                new Color(0.9f, 0.82f, 0.72f), new Color(1f, 0.98f, 0.95f), new Color(0.86f, 0.78f, 0.7f),
            };
            facades = new Material[tints.Length];
            for (int k = 0; k < tints.Length; k++)
            {
                var m = facades[k] = Mat($"Facade{k}", tints[k], 1f);
                var detail = k % 2 == 0 ? brick : plaster;
                m.SetTexture("_BaseMap", facadeTex);
                m.mainTexture = facadeTex;
                m.SetFloat("_SmoothnessTextureChannel", 1f);
                m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                m.SetTexture("_DetailMask", facadeMask);
                m.SetTexture("_DetailAlbedoMap", detail.GetTexture("_BaseMap"));
                m.SetTextureScale("_DetailAlbedoMap", k % 2 == 0 ? new Vector2(2f, 2f) : new Vector2(1f, 1f));
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                m.SetTexture("_DetailNormalMap", detail.GetTexture("_BumpMap"));
                m.SetFloat("_DetailNormalMapScale", 1f);
                m.EnableKeyword("_DETAIL_MULX2");
                EditorUtility.SetDirty(m);
            }

            // Як на вулиці з референсу: переважно білі, чорні й темні машини, трохи сріблястих і темно-синіх.
            var paints = new[]
            {
                new Color(0.9f, 0.9f, 0.91f), new Color(0.025f, 0.025f, 0.03f), new Color(0.04f, 0.04f, 0.045f),
                new Color(0.06f, 0.09f, 0.2f), new Color(0.2f, 0.21f, 0.22f), new Color(0.58f, 0.6f, 0.62f),
                new Color(0.94f, 0.93f, 0.89f),
            };
            carPaints = new Material[paints.Length];
            for (int k = 0; k < paints.Length; k++)
                carPaints[k] = Mat($"CarPaint{k}", paints[k], 0.9f, k == 1 || k == 2 ? 0.15f : 0.45f);

            Material[] Set(string prefix, float smooth, params Color[] cs)
            {
                var arr = new Material[cs.Length];
                for (int k = 0; k < cs.Length; k++) arr[k] = Mat($"{prefix}{k}", cs[k], smooth);
                return arr;
            }
            // Верхній одяг — темні пуховики/худі (нейлон трохи блищить), джинси різних відтінків.
            shirts = Set("Shirt", 0.42f, new Color(0.035f, 0.035f, 0.04f), new Color(0.12f, 0.12f, 0.13f), new Color(0.05f, 0.07f, 0.14f),
                new Color(0.2f, 0.22f, 0.14f), new Color(0.55f, 0.48f, 0.38f), new Color(0.25f, 0.17f, 0.11f), new Color(0.04f, 0.04f, 0.045f),
                new Color(0.8f, 0.8f, 0.78f), new Color(0.3f, 0.32f, 0.34f), new Color(0.6f, 0.6f, 0.6f));
            trousers = Set("Trousers", 0.12f, new Color(0.14f, 0.2f, 0.33f), new Color(0.07f, 0.09f, 0.14f),
                new Color(0.05f, 0.05f, 0.055f), new Color(0.3f, 0.37f, 0.5f), new Color(0.2f, 0.2f, 0.21f), new Color(0.5f, 0.5f, 0.51f),
                new Color(0.62f, 0.62f, 0.62f));
            sneakerBlack = Mat("SneakerBlack", new Color(0.05f, 0.05f, 0.055f), 0.3f);
            skins = Set("Skin", 0.3f, new Color(0.95f, 0.78f, 0.65f), new Color(0.8f, 0.6f, 0.45f),
                new Color(0.55f, 0.38f, 0.26f), new Color(0.36f, 0.24f, 0.17f));
            hairs = Set("Hair", 0.2f, new Color(0.08f, 0.06f, 0.05f), new Color(0.35f, 0.22f, 0.12f),
                new Color(0.8f, 0.68f, 0.4f), new Color(0.6f, 0.6f, 0.6f));
        }

        /// <summary>Матеріал лінзи світлофора: увімкнена — світиться.</summary>
        static Material Lamp(string name, Color c, bool on)
        {
            var m = Mat(name, c, 0.8f);
            if (on)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 2.5f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Текстура одного «вікна» фасаду (стіна навколо, скло всередині), генерується кодом.</summary>
        /// <summary>
        /// Одна «клітинка» фасаду: нейтрально-сіра стіна (на неї лягає цегла/штукатурка), вікно з рамою.
        /// Альфа = гладкість (скло блищить, стіна матова). Маска: де стіна — там деталь.
        /// </summary>
        static (Texture2D tex, Texture2D mask) FacadeTextures()
        {
            string path = TexturesDir + "/FacadeCell.png", maskPath = TexturesDir + "/FacadeCellMask.png";
            if (!File.Exists(path) || !File.Exists(maskPath))
            {
                const int n = 128;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var mask = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool frame = x >= 22 && x < 106 && y >= 26 && y < 110;
                    bool window = x >= 26 && x < 102 && y >= 30 && y < 106;
                    bool sill = x >= 18 && x < 110 && y >= 20 && y < 26;
                    Color c;
                    float smooth, wall;
                    if (window)
                    {
                        bool mullion = (x >= 62 && x < 66) || (y >= 74 && y < 78);
                        float g = 0.16f + 0.2f * (y - 30) / 76f;
                        c = mullion ? new Color(0.85f, 0.85f, 0.84f) : new Color(g * 0.75f, g * 0.88f, g * 1.05f);
                        smooth = mullion ? 0.4f : 0.93f;
                        wall = 0f;
                    }
                    else if (frame || sill)
                    {
                        c = sill ? new Color(0.78f, 0.77f, 0.75f) : new Color(0.88f, 0.88f, 0.86f);
                        smooth = 0.35f;
                        wall = 0f;
                    }
                    else
                    {
                        c = new Color(0.73f, 0.73f, 0.73f); // нейтрально для ×2 деталі
                        smooth = 0.08f;
                        wall = 1f;
                    }
                    tex.SetPixel(x, y, new Color(c.r, c.g, c.b, smooth));
                    mask.SetPixel(x, y, new Color(wall, wall, wall, wall));
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                File.WriteAllBytes(maskPath, mask.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(mask);
                foreach (var (p, srgb) in new[] { (path, true), (maskPath, false) })
                {
                    AssetDatabase.ImportAsset(p);
                    var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                    imp.wrapMode = TextureWrapMode.Repeat;
                    imp.sRGBTexture = srgb;
                    imp.alphaIsTransparency = false;
                    imp.mipmapEnabled = true;
                    imp.anisoLevel = 4;
                    imp.SaveAndReimport();
                }
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(path), AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
        }

        static Texture2D WindowTexture()
        {
            string path = TexturesDir + "/FacadeWindow.png";
            if (!File.Exists(path))
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool window = x >= 12 && x < 52 && y >= 14 && y < 54;
                    Color c;
                    if (window)
                    {
                        float g = 0.22f + 0.18f * (y - 14) / 40f; // відблиск неба вгорі
                        bool frame = x == 31 || x == 32 || y == 33;
                        c = frame ? new Color(0.35f, 0.35f, 0.36f) : new Color(g * 0.8f, g * 0.95f, g * 1.25f);
                    }
                    else
                    {
                        float noise = 0.94f + 0.06f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                        c = new Color(noise, noise, noise);
                        if (y < 6) c *= 0.85f; // карниз між поверхами
                    }
                    tex.SetPixel(x, y, c);
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static GameObject StaticCube(string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool collider = false)
        {
            var go = Cube(name, parent, localPos, scale, m, collider);
            go.isStatic = true;
            return go;
        }
    }
}
