using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Детальні машини, побудовані кодом: кузов — «видавлений» боковий силует з вирізами під колеса,
    /// заокругленими ребрами і звуженим дахом; окремо скло, фари, ґрати, дзеркала, номери, колеса з дисками.
    /// Сітки зберігаються як ассети (Assets/Generated) і спільні для всіх машин одного типу.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const string GeneratedDir = "Assets/Generated";

        /// <summary>
        /// Тип кузова. Кузов будується як гладка «оболонка» з поперечних перерізів уздовж машини:
        /// верх по центру (top), плечова лінія (belt), низ, ширина зі звуженими в плані носом і кормою,
        /// колісні арки з нішами. Скло — частина тієї ж сітки (окремий матеріал).
        /// </summary>
        class CarShape
        {
            public string name;
            public float length, width, wheelBase, wheelR, tumble = 0.27f, bottom = 0.3f;
            public Vector2[] top;   // (z, y) верх по осі машини, ззаду наперед
            public Vector2[] belt;  // (z, y) плечова лінія (низ вікон)
            public float zWs0, zRoofF, zRoofR, zRw0, zBPillar; // низ і верх лобового, верх і низ заднього скла, центральна стійка

            static float Lin(Vector2[] pts, float z)
            {
                if (z <= pts[0].x) return pts[0].y;
                for (int i = 1; i < pts.Length; i++)
                    if (z <= pts[i].x) return Mathf.Lerp(pts[i - 1].y, pts[i].y, Mathf.InverseLerp(pts[i - 1].x, pts[i].x, z));
                return pts[pts.Length - 1].y;
            }

            static float Soft(Vector2[] pts, float z) => (Lin(pts, z - 0.07f) + 2f * Lin(pts, z) + Lin(pts, z + 0.07f)) * 0.25f;
            public float Top(float z) => Soft(top, z);
            public float Belt(float z) => Mathf.Min(Soft(belt, z), Top(z));
            public float Half => length * 0.5f;

            /// <summary>Напівширина: ніс і корма заокруглені в плані.</summary>
            public float HW(float z)
            {
                float t = Mathf.Clamp01((Mathf.Abs(z) - (Half - 0.7f)) / 0.72f);
                return width * 0.5f - 0.2f * (1f - Mathf.Sqrt(1f - t * t)) - (z > 0f ? 0.01f : 0f);
            }

            public float Bottom(float z)
            {
                float e = Mathf.Abs(z) - (Half - 0.45f);
                return e > 0f ? bottom + 0.09f * (e / 0.45f) * (e / 0.45f) : bottom;
            }

            /// <summary>Висота стелі колісної ніші (або низ кузова, якщо тут не арка).</summary>
            public float Well(float z)
            {
                float aR = wheelR + 0.075f, yb = Bottom(z);
                foreach (float zc in new[] { -wheelBase * 0.5f, wheelBase * 0.5f })
                {
                    float d = Mathf.Abs(z - zc);
                    if (d < aR) return Mathf.Max(yb, wheelR + Mathf.Sqrt(aR * aR - d * d));
                }
                return yb;
            }

            /// <summary>Наскільки тут є «скляний будиночок» (0 — капот/багажник, 1 — вікна).</summary>
            public float Greenhouse(float z) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.2f, Top(z) - Belt(z)));

            /// <summary>Правий бік перерізу від низу по центру до верху по центру (12 точок).</summary>
            public Vector2[] Section(float z)
            {
                float hw = HW(z), yb = Bottom(z), yw = Well(z), belt = Belt(z), top = Top(z), gh = Greenhouse(z);
                float wellX = Mathf.Max(0.2f, hw - 0.3f), yA = Mathf.Max(yw, yb) + 0.05f, yM = Mathf.Max(yA + 0.03f, belt - 0.2f);
                float roofHW = hw - tumble;
                Vector2 g1 = new Vector2(hw - 0.045f, belt + 0.025f), c = new Vector2(0f, top);
                Vector2 Hood(float f) => new Vector2(g1.x * (1f - f), g1.y + (top - g1.y) * (1f - (1f - f) * (1f - f)));
                Vector2 g2 = Vector2.Lerp(Hood(0.3f), new Vector2(Mathf.Lerp(hw - 0.06f, roofHW, 0.5f) + 0.012f, Mathf.Lerp(g1.y, top - 0.05f, 0.5f)), gh);
                Vector2 g3 = Vector2.Lerp(Hood(0.6f), new Vector2(roofHW, top - 0.05f), gh);
                Vector2 g4 = Vector2.Lerp(Hood(0.85f), new Vector2(roofHW - 0.08f, top - 0.012f), gh);
                return new[]
                {
                    new Vector2(0f, yb), new Vector2(wellX, yb), new Vector2(wellX, yw), new Vector2(hw - 0.05f, yw),
                    new Vector2(hw - 0.025f, yA), new Vector2(hw, yM), new Vector2(hw - 0.012f, belt), g1, g2, g3, g4, c,
                };
            }
        }

        /// <summary>Довгий бізнес-седан: довгий капот, плавний дах, що стікає на короткий багажник.</summary>
        static readonly CarShape Sedan = new CarShape
        {
            name = "Sedan", length = 5.1f, width = 1.9f, wheelBase = 3.1f, wheelR = 0.36f,
            top = new[]
            {
                new Vector2(-2.55f, 0.86f), new Vector2(-2.5f, 0.97f), new Vector2(-2.38f, 1.02f), new Vector2(-2.1f, 1.045f), new Vector2(-1.8f, 1.06f),
                new Vector2(-1.55f, 1.17f), new Vector2(-1.2f, 1.37f), new Vector2(-0.95f, 1.445f), new Vector2(-0.6f, 1.47f), new Vector2(0.15f, 1.47f),
                new Vector2(0.45f, 1.43f), new Vector2(0.8f, 1.26f), new Vector2(1.2f, 1.06f), new Vector2(1.5f, 1.01f), new Vector2(2.0f, 0.96f),
                new Vector2(2.35f, 0.9f), new Vector2(2.5f, 0.84f), new Vector2(2.55f, 0.77f),
            },
            belt = new[]
            {
                new Vector2(-2.55f, 0.84f), new Vector2(-2.45f, 0.95f), new Vector2(-2.2f, 1.0f), new Vector2(-1.6f, 1.02f), new Vector2(0f, 1.0f),
                new Vector2(1.2f, 0.975f), new Vector2(2.0f, 0.92f), new Vector2(2.4f, 0.87f), new Vector2(2.55f, 0.77f),
            },
            zWs0 = 1.2f, zRoofF = 0.45f, zRoofR = -0.95f, zRw0 = -1.75f, zBPillar = -0.25f,
        };

        static readonly CarShape Hatch = new CarShape
        {
            name = "Hatch", length = 4.2f, width = 1.8f, wheelBase = 2.6f, wheelR = 0.33f, tumble = 0.24f,
            top = new[]
            {
                new Vector2(-2.1f, 0.9f), new Vector2(-2.08f, 1.05f), new Vector2(-2.0f, 1.3f), new Vector2(-1.9f, 1.42f), new Vector2(-1.7f, 1.47f),
                new Vector2(0.1f, 1.49f), new Vector2(0.4f, 1.44f), new Vector2(0.75f, 1.25f), new Vector2(1.05f, 1.05f), new Vector2(1.4f, 0.98f),
                new Vector2(1.85f, 0.9f), new Vector2(2.05f, 0.8f), new Vector2(2.1f, 0.7f),
            },
            belt = new[]
            {
                new Vector2(-2.1f, 0.88f), new Vector2(-2.0f, 1.0f), new Vector2(-1.0f, 1.0f), new Vector2(1.05f, 0.97f), new Vector2(1.8f, 0.9f), new Vector2(2.1f, 0.7f),
            },
            zWs0 = 1.05f, zRoofF = 0.4f, zRoofR = -1.75f, zRw0 = -2.06f, zBPillar = -0.35f,
        };

        static Mesh carBodySedan, carBodyHatch, rimMesh;
        static Material chromeMat, rimDark, tireSide;
        static readonly System.Random plateRng = new System.Random(3107);

        static void EnsureCarMeshes()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            chromeMat = Mat("CarChrome", new Color(0.82f, 0.83f, 0.85f), 0.92f, 1f);
            rimDark = Mat("RimDark", new Color(0.13f, 0.13f, 0.14f), 0.8f, 1f);
            tireSide = Mat("TireSide", new Color(0.05f, 0.05f, 0.055f), 0.25f);
            carBodySedan = SaveMesh(BuildBody(Sedan), "CarBody_Sedan");
            carBodyHatch = SaveMesh(BuildBody(Hatch), "CarBody_Hatch");
            rimMesh = SaveMesh(BuildRim(), "CarRim");
        }

        /// <summary>
        /// Кузов: підсітки 0 — фарба, 1 — скло, 2 — чорні деталі (ніші, низ, центральна стійка), 3 — хром (рамка вікон).
        /// </summary>
        static Mesh BuildBody(CarShape c)
        {
            const int stations = 64;
            int N = 12, M = 2 * N - 2;
            var zs = new float[stations];
            for (int i = 0; i < stations; i++) zs[i] = -c.Half + c.length * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / (stations - 1)));
            var rings = new Vector2[stations][];
            for (int i = 0; i < stations; i++) rings[i] = c.Section(zs[i]);

            var verts = new List<Vector3>();
            var centers = new List<Vector3>();
            var subs = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            var map = new Dictionary<(int, int, int), int>();
            int R(int j) => j < N ? j : M - j;
            Vector3 Pos(int i, int j)
            {
                var p = rings[i][R(j)];
                return new Vector3(j < N ? p.x : -p.x, p.y, zs[i]);
            }
            int V(int i, int j, int grp)
            {
                if (j == M) j = 0;
                if (!map.TryGetValue((i, j, grp), out int idx))
                {
                    idx = verts.Count;
                    verts.Add(Pos(i, j));
                    var ring = rings[i];
                    centers.Add(new Vector3(0f, (ring[0].y + ring[N - 1].y) * 0.5f, zs[i]));
                    map[(i, j, grp)] = idx;
                }
                return idx;
            }

            for (int i = 0; i < stations - 1; i++)
            {
                float zm = (zs[i] + zs[i + 1]) * 0.5f, gh = c.Greenhouse(zm);
                for (int j = 0; j < M; j++)
                {
                    int seg = Mathf.Min(R(j), R(j + 1 == M ? 0 : j + 1));
                    int mat = 0;
                    if (seg <= 2) mat = 2;
                    else if (seg == 7 || seg == 8)
                    {
                        if (gh > 0.5f) mat = Mathf.Abs(zm - c.zBPillar) < 0.05f ? 2 : 1;
                    }
                    else if (seg == 10 && gh > 0.3f && ((zm > c.zRoofF && zm < c.zWs0) || (zm > c.zRw0 && zm < c.zRoofR))) mat = 1;
                    int grp = mat == 2 && seg <= 2 ? 1 : 0;
                    int a = V(i, j, grp), b = V(i, j + 1, grp), d = V(i + 1, j, grp), e = V(i + 1, j + 1, grp);
                    subs[mat].AddRange(new[] { a, d, b, b, d, e });
                }
            }
            // Торці (корма й ніс) — віялом від центру.
            foreach (int i in new[] { 0, stations - 1 })
            {
                var ctr = Vector3.zero;
                for (int j = 0; j < M; j++) ctr += Pos(i, j);
                ctr /= M;
                int ci = verts.Count;
                verts.Add(ctr);
                centers.Add(new Vector3(0f, 0.8f, 0f));
                for (int j = 0; j < M; j++)
                {
                    int a = V(i, j, 2), b = V(i, j + 1, 2);
                    centers[a] = centers[b] = new Vector3(0f, 0.8f, 0f);
                    subs[0].AddRange(new[] { ci, a, b });
                }
            }
            // Трикутники — нормаллю назовні від осі перерізу.
            foreach (var t in subs)
                for (int k = 0; k < t.Count; k += 3)
                {
                    Vector3 p0 = verts[t[k]], p1 = verts[t[k + 1]], p2 = verts[t[k + 2]];
                    Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                    if (n.sqrMagnitude < 1e-12f) continue;
                    Vector3 cc = (centers[t[k]] + centers[t[k + 1]] + centers[t[k + 2]]) / 3f;
                    if (Vector3.Dot(n, (p0 + p1 + p2) / 3f - cc) < 0f) { int tmp = t[k + 1]; t[k + 1] = t[k + 2]; t[k + 2] = tmp; }
                }

            var body = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            body.SetVertices(verts);
            body.subMeshCount = 4;
            for (int m = 0; m < 3; m++) body.SetTriangles(subs[m], m);
            body.RecalculateNormals();

            // Хромова рамка вікон: по низу (плечова лінія) і по верхньому краю скла.
            var nrm = new List<Vector3>(body.normals);
            var chromeT = new List<int>();
            foreach (float sx in new[] { -1f, 1f })
                foreach (int edge in new[] { 7, 9 })
                {
                    var path = new List<Vector3>();
                    var rad = new List<float>();
                    for (int i = 0; i < stations; i++)
                    {
                        if (c.Greenhouse(zs[i]) < 0.6f || zs[i] < c.zRw0 - 0.3f || zs[i] > c.zWs0 + 0.3f) continue;
                        var p = rings[i][edge];
                        path.Add(new Vector3(sx * (p.x + 0.006f), p.y + (edge == 7 ? 0.003f : 0.006f), zs[i]));
                        rad.Add(0.008f);
                    }
                    if (path.Count < 2) continue;
                    var tube = Geo.Tube(path, rad, 5, true);
                    int baseV = verts.Count;
                    verts.AddRange(tube.vertices);
                    nrm.AddRange(tube.normals);
                    foreach (int ti in tube.triangles) chromeT.Add(baseV + ti);
                    Object.DestroyImmediate(tube);
                }
            body.SetVertices(verts);
            body.SetNormals(nrm);
            body.SetTriangles(chromeT, 3);
            body.RecalculateBounds();
            return body;
        }

        static Mesh SaveMesh(Mesh m, string name)
        {
            string path = $"{GeneratedDir}/{name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null)
            {
                old.Clear();
                EditorUtility.CopySerialized(m, old);
                Object.DestroyImmediate(m);
                EditorUtility.SetDirty(old);
                return old;
            }
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Диск колеса: широкий обідок, 10 тонких спиць парами і маточина (у площині XY, вісь — Z).</summary>
        static Mesh BuildRim()
        {
            var combine = new List<CombineInstance>();
            var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            // Вбудований циліндр: діаметр 1, висота 2 (по Y). Обідок — тонкі «кільця» з 24 пластин.
            const int seg = 24;
            for (int k = 0; k < seg; k++)
            {
                var rot = Quaternion.Euler(0f, 0f, k * 360f / seg);
                combine.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(rot * new Vector3(0f, 0.235f, 0.01f), rot, new Vector3(0.068f, 0.035f, 0.06f)) });
            }
            // Маточина з кришкою.
            combine.Add(new CombineInstance { mesh = cyl, transform = Matrix4x4.TRS(new Vector3(0f, 0f, 0.035f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.11f, 0.02f, 0.11f)) });
            // Спиці парами (V-подібно), трохи вигнуті вглиб до центру.
            for (int k = 0; k < 5; k++)
            for (int h = -1; h <= 1; h += 2)
            {
                var rot = Quaternion.Euler(0f, 0f, k * 72f + h * 7f);
                var tilt = Quaternion.Euler(-8f, 0f, 0f);
                combine.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(rot * new Vector3(0f, 0.135f, 0.028f), rot * tilt, new Vector3(0.028f, 0.19f, 0.025f)) });
            }
            var m = new Mesh();
            m.CombineMeshes(combine.ToArray(), true, true);
            // Діаметр диска 0.5 м для колеса радіусом 0.33 (решта — гума).
            m.RecalculateBounds();
            float scaleK = 0.5f / Mathf.Max(0.001f, Mathf.Max(m.bounds.size.x, m.bounds.size.y));
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] *= scaleK;
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Тріангуляція простого многокутника «відрізанням вух».</summary>
        static List<int> EarClip(IList<Vector2> poly)
        {
            var result = new List<int>();
            var idx = new List<int>();
            for (int k = 0; k < poly.Count; k++) idx.Add(k);
            float area = 0f;
            for (int k = 0; k < poly.Count; k++) area += poly[k].x * poly[(k + 1) % poly.Count].y - poly[(k + 1) % poly.Count].x * poly[k].y;
            float sign = area >= 0f ? 1f : -1f;
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int i0 = idx[(k + idx.Count - 1) % idx.Count], i1 = idx[k], i2 = idx[(k + 1) % idx.Count];
                    Vector2 a = poly[i0], b = poly[i1], c = poly[i2];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross * sign <= 1e-7f) continue; // увігнута вершина
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == i0 || j == i1 || j == i2) continue;
                        if (InTri(poly[j], a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    result.AddRange(new[] { i0, i1, i2 });
                    idx.RemoveAt(k);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) result.AddRange(new[] { idx[0], idx[1], idx[2] });
            return result;
        }

        /// <summary>Розвертає трикутники, що «дивляться» всередину машини (нормаль до центру).</summary>
        static void FixWinding(List<Vector3> v, List<int> t, Vector3 center)
        {
            for (int k = 0; k < t.Count; k += 3)
            {
                Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]];
                Vector3 nrm = Vector3.Cross(b - a, c - a);
                Vector3 mid = (a + b + c) / 3f - center;
                if (Vector3.Dot(nrm, mid) < 0f) { int tmp = t[k + 1]; t[k + 1] = t[k + 2]; t[k + 2] = tmp; }
            }
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material m, Vector3 localPos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>Детальна машина: гладкий кузов зі склом і хромом, оптика, дзеркала, номери, вихлоп, колеса з дисками.</summary>
        static Transform[] BuildCarModel(Transform car, bool hatch, Material paint, out float length, out float wheelR)
        {
            var c = hatch ? Hatch : Sedan;
            length = c.length;
            wheelR = c.wheelR;
            var body = MeshObject("Body", car, hatch ? carBodyHatch : carBodySedan, paint, Vector3.zero, Quaternion.identity, Vector3.one);
            body.GetComponent<MeshRenderer>().sharedMaterials = new[] { paint, glass, carDark, chromeMat };

            float zf = c.Half, zr = -c.Half;
            float yTail = c.Top(zr + 0.05f) - 0.09f;
            foreach (float s in new[] { -1f, 1f })
            {
                // Тонкі кутасті фари на кутах носа, смужка денних вогнів під ними.
                float hf = c.HW(zf - 0.05f);
                Cube("Headlight", car, new Vector3(s * (hf - 0.24f), c.Top(zf) - 0.035f, zf - 0.025f), new Vector3(0.42f, 0.065f, 0.06f), headlight, false,
                    Quaternion.Euler(0f, s * -16f, 0f));
                Cube("DRL", car, new Vector3(s * (hf - 0.26f), c.Top(zf) - 0.075f, zf - 0.02f), new Vector3(0.3f, 0.014f, 0.08f), headlight, false,
                    Quaternion.Euler(0f, s * -16f, 0f));
                // Задні ліхтарі: на кормі й загинаються на крило (L-подібні).
                float hr = c.HW(zr + 0.03f);
                Cube("Taillight", car, new Vector3(s * (hr - 0.23f), yTail, zr - 0.012f), new Vector3(0.46f, 0.09f, 0.03f), taillight, false);
                // Внутрішня «ніжка» L-подібного ліхтаря.
                Cube("Taillight", car, new Vector3(s * (hr - 0.43f), yTail - 0.075f, zr - 0.012f), new Vector3(0.06f, 0.08f, 0.03f), taillight, false);
                // Загин ліхтаря на крило — по поверхні боковини (з її нахилом у плані).
                float zs = zr + 0.2f;
                float slope = Mathf.Atan2(c.HW(zs + 0.05f) - c.HW(zs - 0.05f), 0.1f) * Mathf.Rad2Deg;
                Cube("Taillight", car, new Vector3(s * (c.HW(zs) - 0.012f), yTail, zs), new Vector3(0.016f, 0.085f, 0.3f), taillight, false,
                    Quaternion.Euler(0f, -s * slope, 0f));
                // Дзеркало на ніжці.
                float zm = c.zWs0 - 0.18f;
                Cube("Mirror", car, new Vector3(s * (c.HW(zm) + 0.06f), c.Belt(zm) + 0.1f, zm), new Vector3(0.17f, 0.1f, 0.08f), paint, false);
                // Хромовані ручки дверей.
                foreach (float zh in new[] { c.zBPillar + 0.45f, c.zBPillar - 0.6f })
                    Cube("Handle", car, new Vector3(s * (c.HW(zh) + 0.002f), c.Belt(zh) - 0.09f, zh), new Vector3(0.02f, 0.022f, 0.16f), chromeMat, false);
                // Трапецієподібні патрубки вихлопу в задньому дифузорі.
                Cube("Exhaust", car, new Vector3(s * (hr - 0.25f), c.Bottom(zr) + 0.05f, zr - 0.004f), new Vector3(0.16f, 0.05f, 0.03f), chromeMat, false);
            }
            // Хромова смужка між задніми ліхтарями.
            float hr0 = c.HW(zr + 0.03f);
            Cube("TailChrome", car, new Vector3(0f, yTail - 0.005f, zr - 0.012f), new Vector3((hr0 - 0.4f) * 2f, 0.018f, 0.04f), chromeMat, false);
            // Чорний дифузор і повітрозабірник спереду, ґрати в хромовій рамці.
            Cube("Diffuser", car, new Vector3(0f, c.Bottom(zr) + 0.05f, zr + 0.01f), new Vector3(hr0 * 1.3f, 0.09f, 0.06f), carDark, false);
            float hf0 = c.HW(zf);
            Cube("Intake", car, new Vector3(0f, c.Bottom(zf) + 0.05f, zf + 0.004f), new Vector3(hf0 * 1.4f, 0.1f, 0.04f), carDark, false);
            Cube("GrilleFrame", car, new Vector3(0f, c.Top(zf) - 0.11f, zf + 0.004f), new Vector3(0.62f, 0.13f, 0.04f), chromeMat, false);
            Cube("Grille", car, new Vector3(0f, c.Top(zf) - 0.11f, zf + 0.016f), new Vector3(0.57f, 0.1f, 0.04f), carDark, false);
            // Номери.
            float yPlateR = c.Bottom(zr) + 0.2f, yPlateF = c.Bottom(zf) + 0.13f;
            Cube("Plate_F", car, new Vector3(0f, yPlateF, zf + 0.03f), new Vector3(0.52f, 0.11f, 0.02f), lineWhite, false);
            Cube("Plate_R", car, new Vector3(0f, yPlateR, zr - 0.02f), new Vector3(0.52f, 0.11f, 0.02f), lineWhite, false);
            EnsureClassicAssets();
            string plate = RandomPlate(plateRng);
            var pg = new Geom();
            AddText(pg, plateTextMat, plate, car.TransformPoint(new Vector3(0f, yPlateR, zr - 0.031f)) - car.position, car.right, -car.forward, 0.065f, 0.46f);
            AddText(pg, plateTextMat, plate, car.TransformPoint(new Vector3(0f, yPlateF, zf + 0.041f)) - car.position, -car.right, car.forward, 0.065f, 0.46f);
            var plateGo = new GameObject("PlateText");
            plateGo.transform.SetParent(car, false);
            plateGo.transform.rotation = Quaternion.identity;
            plateGo.transform.position = car.position;
            pg.Emit(plateGo.transform, "Plate", false);

            // Колеса: шина + диск з обох боків.
            var wheels = new Transform[4];
            int n = 0;
            float wz = c.wheelBase * 0.5f, wx = c.width * 0.5f - 0.15f;
            foreach (var wp in new[] { new Vector3(-wx, c.wheelR, wz), new Vector3(wx, c.wheelR, wz), new Vector3(-wx, c.wheelR, -wz), new Vector3(wx, c.wheelR, -wz) })
            {
                var w = Empty("Wheel", car, wp);
                Primitive(PrimitiveType.Cylinder, "Tire", w, Vector3.zero, new Vector3(c.wheelR * 2f, 0.115f, c.wheelR * 2f), tire, false,
                    Quaternion.Euler(0f, 0f, 90f));
                float side = Mathf.Sign(wp.x);
                MeshObject("Rim", w, rimMesh, hatch ? rimMetal : rimDark, new Vector3(side * 0.1f, 0f, 0f), Quaternion.Euler(0f, side * 90f, 0f),
                    Vector3.one * (c.wheelR / 0.33f));
                Primitive(PrimitiveType.Cylinder, "RimBack", w, new Vector3(side * 0.06f, 0f, 0f), new Vector3(c.wheelR * 1.45f, 0.01f, c.wheelR * 1.45f),
                    tireSide, false, Quaternion.Euler(0f, 0f, 90f));
                wheels[n++] = w;
            }
            return wheels;
        }
    }
}
