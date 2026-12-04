using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Звивисті траси і ландшафт на весь світ:
    ///  • траса — плавна крива (біля міст пряма, щоб переходити у вулицю), дорога — суцільна сітка з розміткою,
    ///    відбійниками (з розривами-з'їздами в ліс) і ліхтарями;
    ///  • один великий Terrain під усім світом: ліс смугами вздовж трас і великий ліс неправильної форми на північному заході,
    ///    пагорби лише в лісі, ґрунтові стежки з трамплінами, з'їзди з траси на стежки.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        class Highway
        {
            public List<Vector3> pts = new List<Vector3>();   // кожні ~4 м
            public List<Vector3> tan = new List<Vector3>();
            public List<(int from, int to, int side)> gaps = new List<(int, int, int)>(); // розриви відбійника (side: −1 ліво, +1 право)
            public float Length => (pts.Count - 1) * Step;
        }

        const float HwWidth = 17f, Step = 4f;
        static readonly List<Highway> highways = new List<Highway>();
        static readonly Vector2 WorldMin = new Vector2(-1650f, -250f), WorldMax = new Vector2(1650f, 1750f);
        static readonly Vector3 BigForestCenter = new Vector3(-640f, 0f, 880f);
        static readonly Vector2 BigForestRadii = new Vector2(430f, 330f);

        // ------------------------------------------------------------ Крива траси

        static Highway PlanHighway(Vector3 a, Vector3 b, int seed)
        {
            var rng = new System.Random(seed);
            Vector3 d = (b - a).normalized, side = Vector3.Cross(Vector3.up, d);
            float L = Vector3.Distance(a, b);
            var ctrl = new List<Vector3> { a, a + d * 70f };
            int n = Mathf.Max(1, Mathf.RoundToInt((L - 140f) / 230f));
            float sign = rng.Next(2) == 0 ? -1f : 1f;
            for (int i = 1; i <= n; i++)
            {
                float t = 70f + (L - 140f) * i / (n + 1f);
                float off = sign * Mathf.Min(120f, 0.16f * L) * (0.55f + 0.45f * (float)rng.NextDouble());
                sign = -sign;
                ctrl.Add(a + d * t + side * off);
            }
            ctrl.Add(b - d * 70f);
            ctrl.Add(b);

            // Catmull-Rom → дрібні точки → рівномірно кожні Step метрів.
            var fine = new List<Vector3>();
            for (int i = 0; i < ctrl.Count - 1; i++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(ctrl.Count - 1, i + 2)];
                for (int k = 0; k < 40; k++)
                {
                    float t = k / 40f, t2 = t * t, t3 = t2 * t;
                    fine.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            fine.Add(b);
            var hw = new Highway();
            hw.pts.Add(fine[0]);
            float acc = 0f;
            for (int i = 1; i < fine.Count; i++)
            {
                float seg = Vector3.Distance(fine[i - 1], fine[i]);
                acc += seg;
                while (acc >= Step)
                {
                    acc -= Step;
                    hw.pts.Add(Vector3.Lerp(fine[i - 1], fine[i], 1f - acc / Mathf.Max(seg, 1e-4f)));
                }
            }
            if (Vector3.Distance(hw.pts[hw.pts.Count - 1], b) > 0.5f) hw.pts.Add(b);
            for (int i = 0; i < hw.pts.Count; i++)
            {
                Vector3 t = hw.pts[Mathf.Min(hw.pts.Count - 1, i + 1)] - hw.pts[Mathf.Max(0, i - 1)];
                t.y = 0f;
                hw.tan.Add(t.normalized);
            }
            return hw;
        }

        static Vector3 Side(Highway h, int i) => Vector3.Cross(Vector3.up, h.tan[i]);

        // ------------------------------------------------------------ Сітки траси

        /// <summary>Стрічка вздовж траси: від зсуву o0 до o1 від осі, висота y; UV у метрах / tile.</summary>
        static Mesh Ribbon(Highway h, float o0, float o1, float y, float tile, int from = 0, int to = -1)
        {
            if (to < 0) to = h.pts.Count - 1;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            for (int i = from; i <= to; i++)
            {
                Vector3 s = Side(h, i), p = h.pts[i];
                v.Add(new Vector3(p.x, y, p.z) + s * o0);
                v.Add(new Vector3(p.x, y, p.z) + s * o1);
                float along = i * Step / tile;
                uv.Add(new Vector2(o0 / tile, along));
                uv.Add(new Vector2(o1 / tile, along));
                if (i > from)
                {
                    int k = v.Count - 4;
                    tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
                }
            }
            return FinishUp(v, uv, tri);
        }

        /// <summary>Вертикальна стрічка (відбійник) по зсуву o, від y0 до y1, двобічна; з розривами.</summary>
        static Mesh Wall(Highway h, float o, float y0, float y1, int sideSign)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            for (int i = 0; i < h.pts.Count - 1; i++)
            {
                if (InGap(h, i, sideSign) || InGap(h, i + 1, sideSign)) continue;
                Vector3 a = h.pts[i] + Side(h, i) * o, b = h.pts[i + 1] + Side(h, i + 1) * o;
                // Дві окремі сторони (свої вершини) — інакше нормалі взаємно гасяться і світло «вигорає».
                for (int face = 0; face < 2; face++)
                {
                    int k = v.Count;
                    v.Add(new Vector3(a.x, y0, a.z)); v.Add(new Vector3(a.x, y1, a.z));
                    v.Add(new Vector3(b.x, y0, b.z)); v.Add(new Vector3(b.x, y1, b.z));
                    if (face == 0) tri.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 });
                    else tri.AddRange(new[] { k, k + 2, k + 1, k + 2, k + 3, k + 1 });
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static bool InGap(Highway h, int i, int side)
        {
            foreach (var g in h.gaps)
                if (g.side == side && i >= g.from && i <= g.to) return true;
            return false;
        }

        static Mesh FinishUp(List<Vector3> v, List<Vector2> uv, List<int> tri)
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            // Нормалі вгору (усе пласке).
            var n = new Vector3[v.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
            m.normals = n;
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        static GameObject MeshGo(string name, Transform parent, Mesh m, Material mat, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = m;
            go.isStatic = true;
            return go;
        }

        /// <summary>Будує трасу за планом: дорога, узбіччя, розмітка, відбійники з розривами, стовпчики, ліхтарі.</summary>
        static void BuildCurvyHighway(Transform parent, Highway h)
        {
            var root = new GameObject("Highway").transform;
            root.SetParent(parent, false);
            float W = HwWidth;
            MeshGo("HighwayRoad", root, Ribbon(h, -W * 0.5f, W * 0.5f, 0.02f, 3.5f), asphalt, true);
            MeshGo("ShoulderL", root, Ribbon(h, -W * 0.5f - 2.6f, -W * 0.5f, 0.015f, 3f), curb, true);
            MeshGo("ShoulderR", root, Ribbon(h, W * 0.5f, W * 0.5f + 2.6f, 0.015f, 3f), curb, true);

            // Розмітка.
            MeshGo("CenterL", root, Ribbon(h, -0.25f, -0.11f, 0.03f, 1f), lineYellow, false);
            MeshGo("CenterR", root, Ribbon(h, 0.11f, 0.25f, 0.03f, 1f), lineYellow, false);
            MeshGo("EdgeL", root, Ribbon(h, -W * 0.5f + 0.4f, -W * 0.5f + 0.58f, 0.03f, 1f), roadMark, false);
            MeshGo("EdgeR", root, Ribbon(h, W * 0.5f - 0.58f, W * 0.5f - 0.4f, 0.03f, 1f), roadMark, false);
            var dashes = new MeshKit();
            for (int i = 1; i < h.pts.Count - 2; i += 3)
                foreach (float o in new[] { -4f, 4f })
                    dashes.Add(Ribbon(h, o - 0.075f, o + 0.075f, 0.03f, 1f, i, i + 1), roadMark);
            if (!dashes.Empty) dashes.Attach(new GameObject("LaneDashes") { isStatic = true }, "LaneDashes").transform.SetParent(root, false);

            // Відбійники (з розривами) і стовпчики.
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (int s in new[] { -1, 1 })
            {
                float o = s * (W * 0.5f + 0.5f);
                MeshGo(s < 0 ? "RailL" : "RailR", root, Wall(h, o, 0.46f, 0.78f, s), metal, true);
                var posts = new MeshKit();
                for (int i = 0; i < h.pts.Count; i++)
                {
                    if (InGap(h, i, s)) continue;
                    Vector3 p = h.pts[i] + Side(h, i) * (o + s * 0.08f);
                    posts.Add(cube, Matrix4x4.TRS(new Vector3(p.x, 0.4f, p.z), Quaternion.LookRotation(h.tan[i]), new Vector3(0.1f, 0.8f, 0.1f)), metal);
                }
                if (!posts.Empty) posts.Attach(new GameObject("Posts") { isStatic = true }, "Posts").transform.SetParent(root, false);
            }

            // Ліхтарі через ~60 м по черзі з боків (з колайдером стовпа).
            var lamps = new MeshKit();
            var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            int k = 0;
            for (int i = 8; i < h.pts.Count - 4; i += 15, k++)
            {
                int s = k % 2 == 0 ? 1 : -1;
                if (InGap(h, i, s)) continue;
                Vector3 sd = Side(h, i);
                Vector3 p = h.pts[i] + sd * s * (W * 0.5f + 1.8f);
                var rot = Quaternion.LookRotation(h.tan[i]);
                lamps.Add(cyl, Matrix4x4.TRS(p + Vector3.up * 4.5f, Quaternion.identity, new Vector3(0.18f, 4.5f, 0.18f)), poleMat);
                lamps.Add(cube, Matrix4x4.TRS(p + Vector3.up * 8.9f - sd * s * 1.4f, rot, new Vector3(0.15f, 0.12f, 2.8f)), poleMat);
                lamps.Add(cube, Matrix4x4.TRS(p + Vector3.up * 8.8f - sd * s * 2.7f, rot, new Vector3(0.35f, 0.15f, 0.7f)), LampGlow());
                nightLampPoints.Add(p + Vector3.up * 8.7f - sd * s * 2.7f);
                var colGo = new GameObject("LampCollider");
                colGo.transform.SetParent(root, false);
                colGo.transform.position = p + Vector3.up * 4.5f;
                var cc = colGo.AddComponent<CapsuleCollider>();
                cc.radius = 0.15f;
                cc.height = 9f;
                colGo.isStatic = true;
            }
            if (!lamps.Empty) lamps.Attach(new GameObject("Lamps") { isStatic = true }, "Lamps").transform.SetParent(root, false);
        }

        // ------------------------------------------------------------ Ландшафт

        /// <summary>
        /// Terrain під усім світом. dist — відстань до найближчої дороги/міста (для лісових смуг, плоских узбіч);
        /// ліс: великий масив + смуги вздовж трас; пагорби лише в лісі; стежки — кільця у великому лісі й петлі
        /// вздовж кожної траси з двома з'їздами (розриви у відбійнику).
        /// </summary>
        static WorldSpawn BuildLandscape(List<TrafficSystem> cities)
        {
            EnsureTrees();
            float sx = WorldMax.x - WorldMin.x, sz = WorldMax.y - WorldMin.y;
            var size = new Vector3(sx, 40f, sz);

            // --- Сітка відстаней до доріг і міст (крок 5 м) ---
            const float G = 5f;
            int gw = Mathf.CeilToInt(sx / G) + 1, gh = Mathf.CeilToInt(sz / G) + 1;
            var dist = new float[gh, gw];
            for (int y = 0; y < gh; y++)
            for (int x = 0; x < gw; x++)
            {
                Vector3 wp = new Vector3(WorldMin.x + x * G, 0f, WorldMin.y + y * G);
                float d = 999f;
                foreach (var c in cities)
                {
                    Vector3 n0 = c.Node(0, 0), n1 = c.Node(c.nx - 1, c.nz - 1);
                    float half = (Mathf.Max(n1.x - n0.x, n1.z - n0.z) + c.roadWidth + 40f) * 0.5f;
                    Vector3 cc = (n0 + n1) * 0.5f;
                    float dx = Mathf.Max(0f, Mathf.Abs(wp.x - cc.x) - half), dz = Mathf.Max(0f, Mathf.Abs(wp.z - cc.z) - half);
                    d = Mathf.Min(d, Mathf.Sqrt(dx * dx + dz * dz));
                }
                // Парковка і дорога до міста.
                float px = Mathf.Max(0f, Mathf.Abs(wp.x) - 75f), pz = Mathf.Max(0f, Mathf.Abs(wp.z) - 55f);
                d = Mathf.Min(d, Mathf.Sqrt(px * px + pz * pz));
                if (wp.z > 40f && wp.z < 110f) d = Mathf.Min(d, Mathf.Max(0f, Mathf.Abs(wp.x) - 8f));
                dist[y, x] = d;
            }
            foreach (var h in highways)
                foreach (var p in h.pts)
                {
                    int cx = Mathf.RoundToInt((p.x - WorldMin.x) / G), cz = Mathf.RoundToInt((p.z - WorldMin.y) / G);
                    const int R = 36;
                    for (int dz = -R; dz <= R; dz++)
                    for (int dx = -R; dx <= R; dx++)
                    {
                        int xx = cx + dx, zz = cz + dz;
                        if (xx < 0 || zz < 0 || xx >= gw || zz >= gh) continue;
                        float d = Mathf.Max(0f, Mathf.Sqrt(dx * dx + dz * dz) * G - HwWidth * 0.5f);
                        if (d < dist[zz, xx]) dist[zz, xx] = d;
                    }
                }
            float Dist(Vector3 w)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt((w.x - WorldMin.x) / G), 0, gw - 1), z = Mathf.Clamp(Mathf.RoundToInt((w.z - WorldMin.y) / G), 0, gh - 1);
                return dist[z, x];
            }
            // Великий ліс: еліпс з «пошарпаним» шумом краєм.
            float Blob(Vector3 w)
            {
                Vector2 q = new Vector2((w.x - BigForestCenter.x) / BigForestRadii.x, (w.z - BigForestCenter.z) / BigForestRadii.y);
                float e = q.magnitude + (Mathf.PerlinNoise(w.x * 0.004f + 5f, w.z * 0.004f + 2f) - 0.5f) * 0.55f;
                return 1f - SStep(0.8f, 1.02f, e);
            }
            float Density(Vector3 w)
            {
                float d = Dist(w);
                if (d < 14f) return 0f;
                float noise = Mathf.PerlinNoise(w.x * 0.012f + 1f, w.z * 0.012f + 4f);
                float belt = SStep(14f, 26f, d) * (1f - SStep(100f, 170f, d)) * Mathf.Clamp01(0.25f + noise);
                float big = Blob(w) * SStep(14f, 30f, d) * Mathf.Clamp01(0.45f + noise);
                // Окремі гаї в полях.
                float grove = SStep(0.62f, 0.72f, Mathf.PerlinNoise(w.x * 0.006f + 9f, w.z * 0.006f + 1f)) * SStep(20f, 40f, d);
                return Mathf.Max(big, Mathf.Max(belt, grove * 0.8f));
            }

            // --- Стежки ---
            var rng = new System.Random(808);
            var trails = new List<List<Vector3>>();
            for (int t = 0; t < 3; t++)
            {
                Vector3 c = BigForestCenter + new Vector3(-170f + 170f * t, 0f, (t % 2 == 0 ? -60f : 70f));
                float rx = 120f + (float)rng.NextDouble() * 50f, rz = 95f + (float)rng.NextDouble() * 45f;
                var pts = new List<Vector3>();
                for (int i = 0; i <= 64; i++)
                {
                    float a = i / 64f * Mathf.PI * 2f;
                    float wob = 1f + 0.18f * Mathf.Sin(a * 3f + t) + 0.1f * Mathf.Sin(a * 5f + 2f * t);
                    pts.Add(c + new Vector3(Mathf.Cos(a) * rx * wob, 0f, Mathf.Sin(a) * rz * wob));
                }
                trails.Add(pts);
            }
            // Петлі вздовж трас: з'їзд → звивиста ґрунтовка в лісовій смузі → виїзд назад на трасу.
            int hwIndex = 0;
            foreach (var h in highways)
            {
                int n = h.pts.Count;
                int i0 = Mathf.RoundToInt(n * 0.3f), i1 = Mathf.RoundToInt(n * 0.62f);
                int s = (hwIndex % 2 == 0) ? 1 : -1;
                // Північна траса: з'їзд у бік великого лісу (на захід).
                if (Mathf.Abs(h.tan[n / 2].z) > 0.7f) s = h.tan[n / 2].z > 0f ? -1 : 1;
                var loop = new List<Vector3>();
                float off = 65f;
                for (int i = i0; i <= i1; i += 2)
                {
                    float t = (i - i0) / (float)(i1 - i0);
                    float bulge = Mathf.Sin(t * Mathf.PI);                    // від траси й назад
                    float wig = Mathf.Sin(t * Mathf.PI * 5f) * 14f * bulge;    // звивистість
                    loop.Add(h.pts[i] + Side(h, i) * s * (HwWidth * 0.5f + 3f + (off + wig) * Mathf.Clamp01(bulge * 2.2f)));
                }
                trails.Add(loop);
                h.gaps.Add((i0 - 3, i0 + 3, s));
                h.gaps.Add((i1 - 3, i1 + 3, s));
                // Від середини петлі північної траси — стежка до кільця великого лісу.
                if (Mathf.Abs(h.tan[n / 2].z) > 0.7f)
                {
                    Vector3 from = loop[loop.Count / 2];
                    Vector3 to = trails[2][0];
                    float bestD = 1e9f;
                    foreach (var tp in trails[2]) { float dd = (tp - from).sqrMagnitude; if (dd < bestD) { bestD = dd; to = tp; } }
                    var link = new List<Vector3>();
                    for (int i = 0; i <= 24; i++)
                    {
                        float t = i / 24f;
                        link.Add(Vector3.Lerp(from, to, t) + Vector3.Cross(Vector3.up, (to - from).normalized) * Mathf.Sin(t * Mathf.PI * 3f) * 12f);
                    }
                    trails.Add(link);
                }
                hwIndex++;
            }
            mapTrails.Clear();
            mapTrails.AddRange(trails);

            // --- Terrain ---
            const int res = 1025;
            var data = new TerrainData { heightmapResolution = res, alphamapResolution = 2048 };
            data.size = size;
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            AssetDatabase.DeleteAsset(GeneratedDir + "/ForestTerrain.asset");
            AssetDatabase.CreateAsset(data, GeneratedDir + "/ForestTerrain.asset");

            Vector3 ToWorld(float u, float v) => new Vector3(WorldMin.x + u * sx, 0f, WorldMin.y + v * sz);
            var hts = new float[res, res];
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                Vector3 w = ToWorld(x / (res - 1f), y / (res - 1f));
                float d = Dist(w);
                float flat = SStep(35f, 80f, d);
                // Плавні пагорби: довгі пологі хвилі (без дрібних горбиків).
                float hills = (Mathf.PerlinNoise(w.x * 0.0038f + 11f, w.z * 0.0038f + 7f) * 0.8f + Mathf.PerlinNoise(w.x * 0.009f, w.z * 0.009f) * 0.2f) * 12f * Blob(w);
                float roll = Mathf.PerlinNoise(w.x * 0.003f + 3f, w.z * 0.003f + 8f) * 2f;
                hts[y, x] = Mathf.Max(0f, (hills + roll) * flat) / size.y;
            }
            // Стежки: згладжують рельєф; трамплін кожні ~70 м (не біля траси).
            foreach (var tr in trails)
            {
                float along = 0f;
                for (int i = 0; i < tr.Count - 1; i++)
                {
                    float segLen = Vector3.Distance(tr[i], tr[i + 1]);
                    for (float s2 = 0f; s2 < segLen; s2 += 2f)
                    {
                        Vector3 p = Vector3.Lerp(tr[i], tr[i + 1], s2 / segLen);
                        along += 2f;
                        int cx = Mathf.RoundToInt((p.x - WorldMin.x) / sx * (res - 1)), cz = Mathf.RoundToInt((p.z - WorldMin.y) / sz * (res - 1));
                        if (cx < 2 || cz < 2 || cx >= res - 2 || cz >= res - 2) continue;
                        float baseH = hts[cz, cx];
                        for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                            hts[cz + dz, cx + dx] = Mathf.Lerp(hts[cz + dz, cx + dx], baseH, 0.4f);
                        float phase = along % 70f;
                        if (phase > 52f && phase < 66f && Dist(p) > 40f)
                        {
                            // Трамплін: плавний розгін угору (S-крива), обрив у кінці.
                            float r01 = (phase - 52f) / 14f;
                            float add = r01 * r01 * (3f - 2f * r01) * 1.5f / size.y;
                            for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                                hts[cz + dz, cx + dx] = Mathf.Max(hts[cz + dz, cx + dx], baseH + add);
                        }
                    }
                }
            }
            // Згладжування рельєфу (два проходи) — схили без різких зламів.
            for (int pass = 0; pass < 2; pass++)
            {
                var tmp = (float[,])hts.Clone();
                for (int y = 1; y < res - 1; y++)
                for (int x = 1; x < res - 1; x++)
                {
                    float sum = 0f;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++) sum += tmp[y + dy, x + dx];
                    hts[y, x] = sum / 9f;
                }
            }
            data.SetHeights(0, 0, hts);

            // --- Текстури ---
            var grassLayer = TerrainLayerFor("ForestGrass", grass.GetTexture("_BaseMap") as Texture2D, grass.GetTexture("_BumpMap") as Texture2D, 5f);
            var floorLayer = TerrainLayerFor("ForestFloor", ForestTexture("ForestFloor", new Color(0.2f, 0.17f, 0.1f), new Color(0.28f, 0.33f, 0.14f)), null, 4f);
            var dirtLayer = TerrainLayerFor("Dirt", ForestTexture("Dirt", new Color(0.33f, 0.24f, 0.16f), new Color(0.45f, 0.36f, 0.25f)), null, 3f);
            data.terrainLayers = new[] { grassLayer, floorLayer, dirtLayer };
            int ar = data.alphamapResolution;
            var trailMask = new float[ar, ar];
            foreach (var tr in trails)
                for (int i = 0; i < tr.Count - 1; i++)
                {
                    float segLen = Vector3.Distance(tr[i], tr[i + 1]);
                    for (float s2 = 0f; s2 < segLen; s2 += 0.8f)
                    {
                        Vector3 p = Vector3.Lerp(tr[i], tr[i + 1], s2 / segLen);
                        int cx = Mathf.RoundToInt((p.x - WorldMin.x) / sx * (ar - 1)), cz = Mathf.RoundToInt((p.z - WorldMin.y) / sz * (ar - 1));
                        for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = cx + dx, zz = cz + dz;
                            if (xx < 0 || zz < 0 || xx >= ar || zz >= ar) continue;
                            float dd = Mathf.Sqrt(dx * dx + dz * dz);
                            trailMask[zz, xx] = Mathf.Max(trailMask[zz, xx], Mathf.Clamp01(1.5f - dd / 1.6f));
                        }
                    }
                }
            var alpha = new float[ar, ar, 3];
            for (int y = 0; y < ar; y++)
            for (int x = 0; x < ar; x++)
            {
                Vector3 w = ToWorld(x / (ar - 1f), y / (ar - 1f));
                float floor = Mathf.Clamp01(Density(w) * 1.4f) * Mathf.Clamp01(0.6f + Mathf.PerlinNoise(w.x * 0.05f, w.z * 0.05f) * 0.6f);
                float dirt = trailMask[y, x];
                float g = 1f - floor;
                float sum = g * (1 - dirt) + floor * (1 - dirt) + dirt + 1e-5f;
                alpha[y, x, 0] = g * (1 - dirt) / sum;
                alpha[y, x, 1] = floor * (1 - dirt) / sum;
                alpha[y, x, 2] = dirt / sum;
            }
            data.SetAlphamaps(0, 0, alpha);

            // --- Дерева ---
            var protos = new List<TreePrototype>();
            for (int i = 0; i < treeMeshes.Length; i++) protos.Add(new TreePrototype { prefab = TreePrefab(i) });
            data.treePrototypes = protos.ToArray();
            var trees = new List<TreeInstance>();
            mapTreePositions.Clear();
            int tries = 0;
            while (trees.Count < 40000 && tries++ < 500000)
            {
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
                Vector3 w = ToWorld(u, v);
                if (rng.NextDouble() > Density(w) * 0.95f) continue;
                int ax = Mathf.RoundToInt(u * (ar - 1)), az = Mathf.RoundToInt(v * (ar - 1));
                if (NearTrail(trailMask, ax, az, ar, 3)) continue;
                float sc = 1.15f + (float)rng.NextDouble() * 0.75f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0f, v),
                    prototypeIndex = rng.Next(protos.Count),
                    widthScale = sc, heightScale = sc * (0.9f + (float)rng.NextDouble() * 0.3f),
                    rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                    color = Color.white, lightmapColor = Color.white,
                });
                mapTreePositions.Add(w);
            }
            data.treeInstances = trees.ToArray();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Landscape";
            go.transform.position = new Vector3(WorldMin.x, -0.05f, WorldMin.y);
            go.isStatic = true;
            var terrain = go.GetComponent<Terrain>();
            var tmat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.DeleteAsset(GeneratedDir + "/ForestTerrain.mat");
            AssetDatabase.CreateAsset(tmat, GeneratedDir + "/ForestTerrain.mat");
            terrain.materialTemplate = tmat;
            terrain.treeDistance = 280f;
            terrain.treeBillboardDistance = 280f;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 250f;

            // Старт «Ліс» — на кільці великого лісу.
            var sp = trails[1][0];
            sp.y = terrain.SampleHeight(sp) + 0.05f;
            Vector3 dirT = (trails[1][2] - trails[1][0]).normalized;
            return new WorldSpawn { name = "Ліс", position = sp, yaw = Mathf.Atan2(dirT.x, dirT.z) * Mathf.Rad2Deg };
        }

        static readonly List<Vector3> mapTreePositions = new List<Vector3>();

        /// <summary>Плавний перехід 0→1 між a і b (як smoothstep у шейдерах; Mathf.SmoothStep працює інакше).</summary>
        static float SStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
