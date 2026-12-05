using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Міський транспорт: тролейбуси (у містах з контактною мережею) або автобуси, маршрути по колу кварталів,
    /// зупинки з павільйонами й людьми. Крізь великі вікна видно пасажирів; на зупинках люди виходять і заходять.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        class TransitRoute
        {
            public Vector2Int[] corners;
            public string number;
            public readonly List<BusStop> stops = new List<BusStop>();
        }

        static Material busWindshield, busGlass, busRoof, busSeat, busFloor, busTrolleyPaint, busPaint, stopFrame, stopSignMat, stopBench;

        static void EnsureTransitMaterials()
        {
            EnsureClassicAssets();
            busGlass = GlassMat("BusGlass", new Color(0.12f, 0.17f, 0.2f, 0.3f));
            busWindshield = GlassMat("BusWindshield", new Color(0.08f, 0.12f, 0.15f, 0.55f));
            busRoof = Mat("BusRoof", new Color(0.92f, 0.93f, 0.92f), 0.55f);
            busSeat = Mat("BusSeat", new Color(0.12f, 0.2f, 0.45f), 0.2f);
            busFloor = Mat("BusFloor", new Color(0.18f, 0.18f, 0.19f), 0.3f);
            busTrolleyPaint = Mat("TrolleyPaint", new Color(0.1f, 0.38f, 0.78f), 0.6f);
            busPaint = Mat("BusPaint", new Color(0.95f, 0.72f, 0.1f), 0.6f);
            stopFrame = Mat("StopFrame", new Color(0.2f, 0.22f, 0.24f), 0.5f, 0.6f);
            stopSignMat = Mat("StopSign", new Color(0.1f, 0.35f, 0.75f), 0.5f);
            stopBench = Mat("StopBench", new Color(0.45f, 0.3f, 0.18f), 0.3f);
        }

        /// <summary>Прозоре скло (URP Lit, Transparent).</summary>
        static Material GlassMat(string name, Color c)
        {
            var m = Mat(name, c, 0.95f, 0.1f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ================================================================ Маршрути й зупинки

        /// <summary>Два кільцеві маршрути на місто і зупинки на них (до вигину вулиць — зупинки гнуться разом з містом).</summary>
        static List<TransitRoute> PlanTransit(Transform root, TrafficSystem sys, System.Random rng, out Transform stopsRoot)
        {
            EnsureTransitMaterials();
            var routes = new List<TransitRoute>();
            stopsRoot = new GameObject("BusStops").transform;
            stopsRoot.SetParent(root, false);
            int nx = sys.nx, nz = sys.nz;
            if (nx < 4 || nz < 4) return routes;
            int mid = nz / 2;
            var plans = new[]
            {
                new[] { new Vector2Int(1, 1), new Vector2Int(nx - 2, 1), new Vector2Int(nx - 2, nz - 2), new Vector2Int(1, nz - 2) },
                new[] { new Vector2Int(0, mid), new Vector2Int(0, nz - 1), new Vector2Int(nx - 1, nz - 1), new Vector2Int(nx - 1, mid) },
            };
            var byKey = new Dictionary<(int, int, int), BusStop>();
            var numbers = new List<string>();
            foreach (var corners in plans)
            {
                string num;
                do num = (2 + rng.Next(38)).ToString(); while (numbers.Contains(num));
                numbers.Add(num);
                var r = new TransitRoute { corners = corners, number = num };
                for (int c = 0; c < corners.Length; c++)
                {
                    Vector2Int a = corners[c], b = corners[(c + 1) % corners.Length];
                    int d = b.x > a.x ? 1 : b.x < a.x ? 3 : b.y > a.y ? 0 : 2;
                    TrafficSystem.Step(d, out int di, out int dj);
                    int len = Mathf.Abs(b.x - a.x) + Mathf.Abs(b.y - a.y);
                    for (int k = 0; k < len; k++)
                    {
                        if (len > 1 && k % 2 == 0) continue; // зупинка через ділянку
                        int i = a.x + di * k, j = a.y + dj * k;
                        if (!byKey.TryGetValue((i, j, d), out var stop))
                            byKey[(i, j, d)] = stop = BuildBusStop(stopsRoot, sys, i, j, d, rng);
                        r.stops.Add(stop);
                    }
                }
                routes.Add(r);
            }
            // Номери маршрутів на табличках зупинок.
            foreach (var kv in byKey)
            {
                var nums = new List<string>();
                foreach (var r in routes) if (r.stops.Contains(kv.Value)) nums.Add(r.number);
                var g = new Geom();
                string label = string.Join("  ", nums);
                AddText(g, signMats[0], label, new Vector3(2.55f, 2.44f, 0.93f), Vector3.left, Vector3.forward, 0.15f, 0.6f);
                AddText(g, signMats[0], label, new Vector3(2.55f, 2.44f, 0.87f), Vector3.right, Vector3.back, 0.15f, 0.6f);
                g.Emit(kv.Value.transform, "RouteNumbers", true);
            }
            return routes;
        }

        /// <summary>Павільйон: дах, скляні стінки, лавка, табличка «Зупинка» і люди, що чекають.</summary>
        static BusStop BuildBusStop(Transform parent, TrafficSystem sys, int i, int j, int d, System.Random rng)
        {
            float W = sys.roadWidth;
            Vector3 dir = TrafficSystem.Dir(d), right = TrafficSystem.Right(d);
            const float fromNode = 30f;
            Vector3 pos = sys.Node(i, j) + dir * fromNode + right * (W * 0.5f + 3.4f) + Vector3.up * TrafficSystem.CurbHeight;

            var go = new GameObject("BusStop");
            go.transform.SetParent(parent, false);
            // Обличчям до дороги: локальна +Z — до дороги, +X — уздовж вулиці (за рухом).
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-right, Vector3.up));
            var t = go.transform;

            Cube("Roof", t, new Vector3(0f, 2.62f, -0.05f), new Vector3(4.4f, 0.1f, 1.8f), stopFrame, false);
            Cube("BackGlass", t, new Vector3(0f, 1.4f, -0.8f), new Vector3(4.1f, 2.2f, 0.03f), busGlass, false);
            Cube("SideGlassL", t, new Vector3(-2.05f, 1.4f, -0.3f), new Vector3(0.03f, 2.2f, 1.0f), busGlass, false);
            Cube("SideGlassR", t, new Vector3(2.05f, 1.4f, -0.3f), new Vector3(0.03f, 2.2f, 1.0f), busGlass, false);
            foreach (float x in new[] { -2.1f, 2.1f })
            foreach (float z in new[] { -0.82f, 0.7f })
                Cube("Post", t, new Vector3(x, 1.3f, z), new Vector3(0.07f, 2.6f, 0.07f), stopFrame, false);
            Cube("BenchSeat", t, new Vector3(0f, 0.46f, -0.45f), new Vector3(2.6f, 0.06f, 0.42f), stopBench, false);
            Cube("BenchBack", t, new Vector3(0f, 0.75f, -0.66f), new Vector3(2.6f, 0.4f, 0.05f), stopBench, false);
            foreach (float x in new[] { -1.15f, 1.15f })
                Cube("BenchLeg", t, new Vector3(x, 0.22f, -0.45f), new Vector3(0.06f, 0.44f, 0.38f), stopFrame, false);
            // Табличка на стовпчику біля краю тротуару.
            Cube("SignPole", t, new Vector3(2.55f, 1.3f, 0.9f), new Vector3(0.07f, 2.6f, 0.07f), stopFrame, false);
            var board = Cube("SignBoard", t, new Vector3(2.55f, 2.55f, 0.9f), new Vector3(0.7f, 0.55f, 0.04f), stopSignMat, false);
            var g = new Geom();
            AddText(g, signMats[0], "ЗУПИНКА", new Vector3(2.55f, 2.68f, 0.93f), Vector3.left, Vector3.forward, 0.09f, 0.62f);
            AddText(g, signMats[0], "ЗУПИНКА", new Vector3(2.55f, 2.68f, 0.87f), Vector3.right, Vector3.back, 0.09f, 0.62f);
            g.Emit(t, "StopText", true);

            var stop = go.AddComponent<BusStop>();
            stop.i = i;
            stop.j = j;
            stop.dir = d;
            stop.along = fromNode - W * 0.5f;
            stop.spots = new[]
            {
                new Vector3(-1.3f, 0f, 0.45f), new Vector3(0.2f, 0f, 0.7f), new Vector3(1.2f, 0f, 0.35f), new Vector3(-0.4f, 0f, 1.2f),
            };
            const int pool = 5;
            var people = new Transform[pool];
            int waiting = 1 + rng.Next(3);
            for (int k = 0; k < pool; k++)
            {
                var p = BuildPersonFigure(t, "StopPerson", rng, false, 0f);
                if (k < waiting)
                {
                    p.localPosition = stop.spots[k];
                    p.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() - 0.5) * 50f, 0f);
                }
                p.gameObject.SetActive(k < waiting);
                people[k] = p;
            }
            stop.people = people;
            return stop;
        }

        /// <summary>
        /// Людина з тих самих сіток, що й пішоходи (свій одяг). Сидяча — ноги вперед, таз на висоті seatY.
        /// </summary>
        static Transform BuildPersonFigure(Transform parent, string name, System.Random rng, bool seated, float seatY)
        {
            EnsurePersonVariants();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            float h = 0.92f + (float)rng.NextDouble() * 0.16f;
            var pv = personVariants[rng.Next(personVariants.Length)];
            var body = Empty("Body", go.transform, Vector3.zero);
            body.localScale = Vector3.one * h;
            var shirt = shirts[rng.Next(shirts.Length)];
            var pantsM = trousers[rng.Next(trousers.Length)];
            var skin = skins[rng.Next(skins.Length)];
            var hair = hairs[rng.Next(hairs.Length)];
            var shoe = rng.NextDouble() < 0.75 ? sneakerMat : sneakerBlack;
            Material Map(Material m) => m == shirts[0] ? shirt : m == trousers[0] ? pantsM : m == skins[0] ? skin : m == hairs[0] ? hair
                : m == sneakerMat ? shoe : m;
            for (int i = 0; i < 5; i++)
            {
                var t = i == 0 ? body : Empty(PersonPartNames[i], body, pv.pivots[i]);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = pv.meshes[i];
                var mats = new Material[pv.mats[i].Length];
                for (int k = 0; k < mats.Length; k++) mats[k] = Map(pv.mats[i][k]);
                var mr = t.gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = seated ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (seated && (i == 1 || i == 2)) t.localRotation = Quaternion.Euler(-88f, 0f, 0f); // ноги вперед
            }
            if (seated) body.localPosition = new Vector3(0f, seatY - pv.pivots[1].y * h, 0f);
            return go.transform;
        }

        // ================================================================ Транспорт

        /// <summary>По два тролейбуси (автобуси) на маршрут, на протилежних кінцях кола.</summary>
        static void BuildTransitVehicles(Transform carsRoot, TrafficSystem sys, List<TransitRoute> routes, bool trolley, System.Random rng)
        {
            foreach (var r in routes)
                for (int v = 0; v < 2; v++)
                {
                    int c0 = (v * 2) % r.corners.Length;
                    Vector2Int a = r.corners[c0], b = r.corners[(c0 + 1) % r.corners.Length];
                    int d = b.x > a.x ? 1 : b.x < a.x ? 3 : b.y > a.y ? 0 : 2;
                    var go = new GameObject(trolley ? "Trolleybus" : "Bus");
                    go.transform.SetParent(carsRoot, false);
                    go.transform.position = sys.LaneStart(a.x, a.y, d);
                    go.transform.rotation = Quaternion.LookRotation(TrafficSystem.Dir(d));
                    var model = BuildBusModel(go.transform, trolley, r.number, rng, out var wheels, out var seats, out var doors, out float length);

                    var box = go.AddComponent<BoxCollider>();
                    box.size = new Vector3(2.5f, 3f, length);
                    box.center = new Vector3(0f, 1.6f, 0f);
                    var rb = go.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    rb.mass = 12000f;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;

                    var car = go.AddComponent<TrafficCar>();
                    car.system = sys;
                    car.startI = a.x;
                    car.startJ = a.y;
                    car.startDir = d;
                    car.startProgress = 0.05f;
                    car.maxSpeed = 8f;
                    car.accel = 1.6f;
                    car.length = length;
                    car.wheels = wheels;
                    car.wheelRadius = 0.5f;
                    var route = new Vector2Int[r.corners.Length];
                    for (int k = 0; k < route.Length; k++) route[k] = r.corners[(c0 + k) % r.corners.Length];
                    car.route = route;
                    car.stops = r.stops.ToArray();
                    car.seats = seats;
                    car.doors = doors;

                    SceneOptimizer.CombineDynamic(go.transform, t => t.name == "Wheel" || t.name == "Passenger");
                    // Пасажири зливаються кожен в одну сітку — видимість перемикається цілим об'єктом.
                    for (int k = 0; k < seats.Length; k++) seats[k].SetActive(rng.NextDouble() < 0.6);
                }
        }

        /// <summary>
        /// Тролейбус або автобус 11.6 м: пофарбований низ з колісними арками, суцільна смуга великих вікон,
        /// білий дах, табло з номером маршруту спереду й збоку, троє дверей праворуч, сидіння й пасажири всередині,
        /// у тролейбуса — дві штанги до контактних дротів.
        /// </summary>
        static Transform BuildBusModel(Transform root, bool trolley, string number, System.Random rng,
            out Transform[] wheels, out GameObject[] seats, out Vector3[] doors, out float length, bool passengers = true)
        {
            const float L = 11.6f, Wd = 2.5f, R = 0.5f;
            float hl = L * 0.5f, hw = Wd * 0.5f;
            length = L;
            var paint = trolley ? busTrolleyPaint : busPaint;
            var t = Empty("Model", root, Vector3.zero);
            float zf = 3.4f, zr = -2.6f;           // осі коліс
            float[] doorZ = { 4.75f, 0.55f, -4.25f };

            // Низ з арками: шматки між колесами + смуга над ними.
            var lower = new[] { (-hl, zr - 0.66f), (zr + 0.66f, zf - 0.66f), (zf + 0.66f, hl) };
            foreach (var (z0, z1) in lower)
                Cube("Lower", t, new Vector3(0f, 0.72f, (z0 + z1) * 0.5f), new Vector3(Wd, 0.8f, z1 - z0), paint, false);
            Cube("ArchBand", t, new Vector3(0f, 1.14f, 0f), new Vector3(Wd, 0.16f, L), paint, false);
            foreach (float z in new[] { zf, zr })
                Cube("Well", t, new Vector3(0f, 0.75f, z), new Vector3(Wd - 0.5f, 0.75f, 1.3f), carDark, false);
            // Вікна: суцільна скляна смуга, стійки між вікнами, білий верх і дах.
            Cube("Glass", t, new Vector3(0f, 1.88f, -0.05f), new Vector3(Wd - 0.02f, 1.36f, L - 0.12f), busGlass, false);
            for (float z = -hl + 0.35f; z <= hl - 1.1f; z += 1.55f)
                foreach (float sx in new[] { -1f, 1f })
                    Cube("Pillar", t, new Vector3(sx * (hw + 0.005f), 1.88f, z), new Vector3(0.05f, 1.36f, 0.09f), carDark, false);
            Cube("Upper", t, new Vector3(0f, 2.66f, 0f), new Vector3(Wd, 0.2f, L), busRoof, false);
            Cube("Roof", t, new Vector3(0f, 2.82f, 0f), new Vector3(Wd - 0.16f, 0.12f, L - 0.3f), busRoof, false);
            Cube("RoofBox", t, new Vector3(0f, 3.0f, trolley ? 1.6f : -1.5f), new Vector3(1.7f, 0.26f, 2.6f), busRoof, false);
            // Перед: велике лобове скло до низу, бампер, фари; зад: заднє скло, ліхтарі.
            Cube("Windshield", t, new Vector3(0f, 1.72f, hl - 0.02f), new Vector3(Wd - 0.12f, 1.68f, 0.05f), busWindshield, false);
            Cube("Dash", t, new Vector3(0f, 1.0f, hl - 0.4f), new Vector3(Wd - 0.15f, 0.22f, 0.6f), carDark, false);
            Cube("RearWindowFrame", t, new Vector3(0f, 2.5f, -hl + 0.02f), new Vector3(Wd, 0.12f, 0.06f), paint, false);
            Cube("FrontLow", t, new Vector3(0f, 0.62f, hl - 0.02f), new Vector3(Wd, 0.6f, 0.06f), paint, false);
            Cube("Bumper", t, new Vector3(0f, 0.38f, hl + 0.02f), new Vector3(Wd - 0.05f, 0.2f, 0.1f), carDark, false);
            Cube("RearLow", t, new Vector3(0f, 0.72f, -hl + 0.02f), new Vector3(Wd, 0.8f, 0.06f), paint, false);
            foreach (float sx in new[] { -1f, 1f })
            {
                Cube("Head", t, new Vector3(sx * (hw - 0.3f), 0.66f, hl + 0.01f), new Vector3(0.36f, 0.16f, 0.05f), headlight, false);
                Cube("Tail", t, new Vector3(sx * (hw - 0.18f), 0.95f, -hl - 0.01f), new Vector3(0.14f, 0.42f, 0.05f), taillight, false);
                Cube("Mirror", t, new Vector3(sx * (hw + 0.18f), 2.1f, hl - 0.1f), new Vector3(0.06f, 0.36f, 0.2f), carDark, false);
            }
            // Табло з номером маршруту.
            var sign = Cube("RouteBoard", t, new Vector3(0f, 2.66f, hl + 0.01f), new Vector3(1.6f, 0.26f, 0.04f), carDark, false);
            Cube("SideBoard", t, new Vector3(hw + 0.01f, 2.66f, 2.4f), new Vector3(0.04f, 0.24f, 1.4f), carDark, false);
            var g = new Geom();
            string label = trolley ? $"{number}" : $"{number}";
            AddText(g, signMats[0], label, new Vector3(0f, 2.66f, hl + 0.04f), Vector3.left, Vector3.forward, 0.17f, 1.4f);
            AddText(g, signMats[0], label, new Vector3(hw + 0.04f, 2.66f, 2.4f), Vector3.forward, Vector3.right, 0.17f, 1.2f);
            AddText(g, signMats[0], label, new Vector3(0f, 2.66f, -hl - 0.04f), Vector3.right, Vector3.back, 0.17f, 1.4f);
            g.Emit(t, "RouteText", false);
            Cube("RearBoard", t, new Vector3(0f, 2.66f, -hl - 0.01f), new Vector3(0.9f, 0.26f, 0.04f), carDark, false);

            // Двері праворуч: темні рамки зі склом.
            var doorList = new List<Vector3>();
            foreach (float z in doorZ)
            {
                Cube("DoorFrame", t, new Vector3(hw + 0.01f, 1.4f, z), new Vector3(0.04f, 2.25f, 1.25f), carDark, false);
                Cube("DoorGlass", t, new Vector3(hw + 0.035f, 1.55f, z), new Vector3(0.02f, 1.75f, 1.05f), busGlass, false);
                doorList.Add(new Vector3(hw + 0.7f, 0f, z));
            }
            doors = doorList.ToArray();

            // Салон: підлога, сидіння, поручні.
            Cube("Floor", t, new Vector3(0f, 0.4f, 0f), new Vector3(Wd - 0.12f, 0.06f, L - 0.2f), busFloor, false);
            var seatList = new List<GameObject>();
            for (float z = -hl + 0.8f; z <= hl - 1.6f; z += 0.92f)
            {
                foreach (float sx in new[] { -0.72f, 0.72f })
                {
                    bool nearDoor = false;
                    if (sx > 0f) foreach (float dz in doorZ) if (Mathf.Abs(z - dz) < 0.85f) nearDoor = true;
                    bool overWheel = Mathf.Abs(z - zf) < 0.7f || Mathf.Abs(z - zr) < 0.7f;
                    if (nearDoor) continue;
                    float seatTop = overWheel ? 1.12f : 0.86f;
                    Cube("Seat", t, new Vector3(sx, seatTop - 0.06f, z), new Vector3(0.82f, 0.12f, 0.45f), busSeat, false);
                    Cube("SeatBack", t, new Vector3(sx, seatTop + 0.28f, z - 0.24f), new Vector3(0.82f, 0.6f, 0.08f), busSeat, false);
                    if (!overWheel) Cube("SeatLeg", t, new Vector3(sx, 0.62f, z), new Vector3(0.1f, 0.42f, 0.1f), stopFrame, false);
                    if (passengers)
                    foreach (float px in new[] { -0.2f, 0.2f })
                    {
                        var p = BuildPersonFigure(t, "Passenger", rng, true, seatTop);
                        p.localPosition = new Vector3(sx + px, 0f, z + 0.02f);
                        seatList.Add(p.gameObject);
                    }
                }
            }
            for (float z = -3.2f; z <= 3.2f; z += 2.1f)
            {
                Cube("Pole", t, new Vector3(0f, 1.6f, z), new Vector3(0.04f, 2.4f, 0.04f), chromeMat ?? carDark, false);
                if (!passengers) continue;
                var p = BuildPersonFigure(t, "Passenger", rng, false, 0f);
                p.localPosition = new Vector3(0.18f, 0.43f, z + 0.25f);
                p.localRotation = Quaternion.Euler(0f, rng.Next(2) == 0 ? 90f : -90f, 0f);
                seatList.Add(p.gameObject);
            }
            seats = seatList.ToArray();

            // Колеса: шина і диск; крутиться вузол «Wheel».
            var wl = new List<Transform>();
            foreach (float z in new[] { zf, zr })
            foreach (float sx in new[] { -1f, 1f })
            {
                var w = Empty("Wheel", t, new Vector3(sx * (hw - 0.16f), R, z));
                var kit = new MeshKit();
                kit.Add(Geo.Cylinder(new Vector3(-0.16f, 0f, 0f), new Vector3(0.16f, 0f, 0f), R, 20), tireSide ?? carDark);
                kit.Add(Geo.Cylinder(new Vector3(sx * 0.15f, 0f, 0f), new Vector3(sx * 0.17f, 0f, 0f), R * 0.6f, 16), rimMetal);
                kit.Attach(w.gameObject, "BusWheel");
                wl.Add(w);
            }
            wheels = wl.ToArray();

            if (trolley)
            {
                // Штанги: від даху назад угору до двох контактних дротів над смугою (6.5 м).
                var kit = new MeshKit();
                foreach (float sx in new[] { -0.3f, 0.3f })
                {
                    Vector3 a = new Vector3(sx * 0.6f, 3.0f, -0.6f), b = new Vector3(sx, 6.47f, -5.4f);
                    kit.Add(Geo.Cylinder(a, b, 0.025f, 6), carDark);
                    kit.Add(Geo.Cylinder(b + (b - a).normalized * -0.2f, b, 0.04f, 6), stopFrame);
                }
                kit.Add(Geo.Cylinder(new Vector3(-0.3f, 3.0f, -0.6f), new Vector3(0.3f, 3.0f, -0.6f), 0.07f, 8), carDark);
                kit.Attach(Empty("Poles", t, Vector3.zero).gameObject, "TrolleyPoles");
            }
            else
                Cube("Exhaust", t, new Vector3(-hw + 0.3f, 0.3f, -hl + 0.2f), new Vector3(0.1f, 0.1f, 0.3f), carDark, false);
            return t;
        }

        // ================================================================ Депо й тролейбус гравця

        static Material depotWall, depotRoof, markerMat;

        /// <summary>
        /// Депо на кутовому кварталі (0, 0): двір з асфальтом, відкритий на північну вулицю, ангар на три
        /// ворота з вивіскою, два тролейбуси (автобуси) на стоянці. Ліхтарів і будинків на цьому кварталі немає.
        /// </summary>
        static void BuildDepot(Transform parent, Vector3 c, float size, bool trolley, System.Random rng)
        {
            EnsureTransitMaterials();
            depotWall = Mat("DepotWall", new Color(0.55f, 0.42f, 0.33f), 0.15f);
            depotRoof = Mat("DepotRoof", new Color(0.32f, 0.34f, 0.36f), 0.3f, 0.4f);
            var block = new GameObject("Block").transform;
            block.SetParent(parent, false);
            block.localPosition = c;
            // Двір депо — суцільний асфальт на висоті тротуару (виїзд на північну вулицю).
            var slab = StaticCube("DepotYard", block, new Vector3(0f, 0.075f, 0f), new Vector3(size, 0.15f, size), asphalt, true);
            Tile(slab, 3.5f);
            float e = size * 0.5f;

            // Ангар: задня й бічні стіни, стовпи між воротами, перемичка над воротами, дах.
            float x0 = -e + 6f, x1 = e - 6f, z0 = -e + 2f, z1 = -6f, H = 7.5f, wall = 0.4f;
            float wx = x1 - x0, cz = (z0 + z1) * 0.5f, dz = z1 - z0;
            StaticCube("DepotWall", block, new Vector3(0f, H * 0.5f, z0), new Vector3(wx, H, wall), depotWall, true);
            StaticCube("DepotWall", block, new Vector3(x0, H * 0.5f, cz), new Vector3(wall, H, dz), depotWall, true);
            StaticCube("DepotWall", block, new Vector3(x1, H * 0.5f, cz), new Vector3(wall, H, dz), depotWall, true);
            for (int k = 0; k <= 3; k++)
            {
                float x = Mathf.Lerp(x0, x1, k / 3f);
                StaticCube("DepotPillar", block, new Vector3(x, H * 0.5f, z1), new Vector3(0.8f, H, 0.8f), depotWall, true);
            }
            StaticCube("DepotLintel", block, new Vector3(0f, H - 1.0f, z1), new Vector3(wx, 2.0f, wall + 0.1f), depotWall, true);
            StaticCube("DepotRoof", block, new Vector3(0f, H + 0.2f, cz), new Vector3(wx + 1.2f, 0.4f, dz + 1.2f), depotRoof, true);

            // Вивіска над воротами.
            StaticCube("DepotBoard", block, new Vector3(0f, H - 1.0f, z1 + 0.32f), new Vector3(wx * 0.62f, 1.3f, 0.08f), busRoof);
            var g = new Geom();
            AddText(g, signMats[1], trolley ? "ТРОЛЕЙБУСНЕ ДЕПО" : "АВТОБУСНЕ ДЕПО",
                new Vector3(0f, H - 1.0f, z1 + 0.37f), Vector3.left, Vector3.forward, 0.75f, wx * 0.58f);
            g.Emit(block, "DepotText", true);

            // Низький паркан по боках двору.
            foreach (float sx in new[] { -1f, 1f })
                StaticCube("DepotFence", block, new Vector3(sx * (e - 1.2f), 0.95f, (z1 + e - 8f) * 0.5f), new Vector3(0.12f, 1.6f, e - 8f - z1), stopFrame, true);

            // Тролейбуси (автобуси) на стоянці в ангарі.
            for (int k = 0; k < 2; k++)
            {
                float bx = Mathf.Lerp(x0, x1, (k + 0.5f) / 3f);
                var bgo = new GameObject(trolley ? "DepotTrolleybus" : "DepotBus");
                bgo.transform.SetParent(block, false);
                bgo.transform.localPosition = new Vector3(bx, 0.16f, cz + 0.5f);
                BuildBusModel(bgo.transform, trolley, "", rng, out _, out _, out _, out _, passengers: false);
                foreach (var tr in bgo.GetComponentsInChildren<Transform>()) tr.gameObject.isStatic = true;
            }
        }

        /// <summary>Тролейбус гравця: стоїть у дворі депо, носом до виїзду.</summary>
        static void BuildPlayerBus(Transform root, TrafficSystem sys, TransitRoute route, bool trolley, System.Random rng)
        {
            if (route == null) return;
            Vector3 c = (sys.Node(0, 0) + sys.Node(1, 1)) * 0.5f;
            Vector3 flat = c + new Vector3(3f, 0.16f, 14f);
            var go = new GameObject(trolley ? "PlayerTrolleybus" : "PlayerBus");
            go.transform.SetParent(root, false);
            Vector3 pos = sys.Warped ? sys.Warp(flat) : flat;
            Vector3 fwd = sys.Warped ? sys.WarpDir(flat, Vector3.forward) : Vector3.forward;
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.z).normalized));
            BuildBusModel(go.transform, trolley, route.number, rng, out var wheels, out var seats, out var doors, out float length);

            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(2.5f, 2.55f, length);
            box.center = new Vector3(0f, 1.78f, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 12000f;
            rb.isKinematic = true;
            rb.useGravity = false;

            var bus = go.AddComponent<PlayerBus>();
            bus.routeNumber = route.number;
            bus.trolley = trolley;
            bus.stops = route.stops.ToArray();
            bus.wheels = wheels;
            bus.seats = seats;
            bus.doors = doors;
            bus.length = length;

            SceneOptimizer.CombineDynamic(go.transform, t => t.name == "Wheel" || t.name == "Passenger");
            for (int k = 0; k < seats.Length; k++) seats[k].SetActive(rng.NextDouble() < 0.3);

            // Позначка наступної зупинки: світний зелений стовп (крутиться над місцем, де стати).
            if (markerMat == null)
            {
                markerMat = GlassMat("StopMarker", new Color(0.2f, 1f, 0.35f, 0.35f));
                markerMat.EnableKeyword("_EMISSION");
                markerMat.SetColor("_EmissionColor", new Color(0.15f, 0.9f, 0.3f) * 1.5f);
                markerMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(markerMat);
            }
            var marker = Primitive(PrimitiveType.Cylinder, "NextStopMarker", go.transform, Vector3.zero, new Vector3(3.2f, 4f, 3.2f), markerMat, false);
            marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var mk = new GameObject("NextStop");
            mk.transform.SetParent(go.transform, false);
            marker.transform.SetParent(mk.transform, false);
            marker.transform.localPosition = new Vector3(0f, 4f, 0f);
            bus.stopMarker = mk.transform;
        }
    }
}
