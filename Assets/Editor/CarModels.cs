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

        /// <summary>Типи кузова: силует збоку (z — вперед, y — вгору) і вікна.</summary>
        class CarShape
        {
            public string name;
            public float length, width, wheelBase, wheelR, roofTaper;
            public Vector2[] top;      // верх силуету від заднього низу до переднього низу
            public Vector2[] window;   // бокове вікно
            public Vector2 windshieldBottom, windshieldTop, rearTop, rearBottom;
        }

        /// <summary>Довгий бізнес-седан: довгий капот, низький дах, що плавно стікає на короткий багажник.</summary>
        static readonly CarShape Sedan = new CarShape
        {
            name = "Sedan", length = 5.05f, width = 1.9f, wheelBase = 3.05f, wheelR = 0.35f, roofTaper = 0.22f,
            top = new[]
            {
                new Vector2(-2.50f, 0.30f), new Vector2(-2.54f, 0.60f), new Vector2(-2.48f, 0.87f), new Vector2(-2.30f, 0.99f),
                new Vector2(-1.82f, 1.03f), new Vector2(-1.18f, 1.39f), new Vector2(-0.86f, 1.46f), new Vector2(0.22f, 1.47f),
                new Vector2(0.52f, 1.42f), new Vector2(1.22f, 1.03f), new Vector2(1.95f, 0.94f), new Vector2(2.36f, 0.84f),
                new Vector2(2.50f, 0.62f), new Vector2(2.53f, 0.30f),
            },
            window = new[]
            {
                new Vector2(-1.66f, 1.07f), new Vector2(-1.15f, 1.36f), new Vector2(-0.85f, 1.415f), new Vector2(0.21f, 1.425f),
                new Vector2(0.48f, 1.38f), new Vector2(1.12f, 1.07f),
            },
            windshieldBottom = new Vector2(1.20f, 1.05f), windshieldTop = new Vector2(0.53f, 1.41f),
            rearTop = new Vector2(-1.16f, 1.38f), rearBottom = new Vector2(-1.76f, 1.05f),
        };

        static readonly CarShape Hatch = new CarShape
        {
            name = "Hatch", length = 4.1f, width = 1.76f, wheelBase = 2.5f, wheelR = 0.32f, roofTaper = 0.18f,
            top = new[]
            {
                new Vector2(-2.05f, 0.30f), new Vector2(-2.08f, 0.65f), new Vector2(-2.05f, 0.98f), new Vector2(-1.92f, 1.40f),
                new Vector2(-1.70f, 1.50f), new Vector2(0.20f, 1.52f), new Vector2(0.45f, 1.46f), new Vector2(1.05f, 1.05f),
                new Vector2(1.70f, 0.94f), new Vector2(2.00f, 0.82f), new Vector2(2.08f, 0.62f), new Vector2(2.05f, 0.30f),
            },
            window = new[]
            {
                new Vector2(-1.82f, 1.08f), new Vector2(-1.74f, 1.42f), new Vector2(-1.62f, 1.46f), new Vector2(0.18f, 1.47f),
                new Vector2(0.40f, 1.42f), new Vector2(0.95f, 1.07f),
            },
            windshieldBottom = new Vector2(1.03f, 1.06f), windshieldTop = new Vector2(0.46f, 1.45f),
            rearTop = new Vector2(-1.88f, 1.42f), rearBottom = new Vector2(-2.02f, 1.02f),
        };

        static Mesh carBodySedan, carBodyHatch, carGlassSedan, carGlassHatch, rimMesh;
        static Material chromeMat, rimDark, tireSide;
        static readonly System.Random plateRng = new System.Random(3107);

        static void EnsureCarMeshes()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            carBodySedan = SaveMesh(BuildBody(Sedan), "CarBody_Sedan");
            carBodyHatch = SaveMesh(BuildBody(Hatch), "CarBody_Hatch");
            carGlassSedan = SaveMesh(BuildGlass(Sedan), "CarGlass_Sedan");
            carGlassHatch = SaveMesh(BuildGlass(Hatch), "CarGlass_Hatch");
            rimMesh = SaveMesh(BuildRim(), "CarRim");
            chromeMat = Mat("CarChrome", new Color(0.82f, 0.83f, 0.85f), 0.92f, 1f);
            rimDark = Mat("RimDark", new Color(0.13f, 0.13f, 0.14f), 0.8f, 1f);
            tireSide = Mat("TireSide", new Color(0.05f, 0.05f, 0.055f), 0.25f);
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

        /// <summary>Повний силует: верх + низ з дугами-вирізами під колеса.</summary>
        static List<Vector2> Outline(CarShape c)
        {
            var pts = new List<Vector2>();
            // Низ ззаду наперед іде в зворотному порядку — силует обходимо проти годинникової (з боку +X).
            float rz = -c.wheelBase * 0.5f, fz = c.wheelBase * 0.5f, archR = c.wheelR + 0.08f, archY = c.wheelR;
            pts.AddRange(c.top);
            // Від переднього низу назад: передня арка, поріг, задня арка.
            void Arch(float cz)
            {
                const int n = 10;
                for (int k = 0; k <= n; k++)
                {
                    float a = Mathf.Lerp(0f, Mathf.PI, k / (float)n); // від переду до заду над колесом
                    float z = cz + Mathf.Cos(a) * archR;
                    float y = archY + Mathf.Sin(a) * archR;
                    pts.Add(new Vector2(z, Mathf.Max(y, 0.30f)));
                }
            }
            pts.Add(new Vector2(fz + archR + 0.02f, 0.30f));
            Arch(fz);
            pts.Add(new Vector2(fz - archR - 0.02f, 0.26f));
            pts.Add(new Vector2(rz + archR + 0.02f, 0.26f));
            Arch(rz);
            pts.Add(new Vector2(rz - archR - 0.02f, 0.30f));
            // Прибрати точки-дублікати.
            for (int k = pts.Count - 1; k > 0; k--)
                if ((pts[k] - pts[k - 1]).sqrMagnitude < 1e-5f) pts.RemoveAt(k);
            return pts;
        }

        /// <summary>Напівширина кузова на висоті y: дах вужчий (завал боковин).</summary>
        static float HalfWidth(CarShape c, float y) => c.width * 0.5f - c.roofTaper * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 1.5f, y))
            - 0.04f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, y)));

        /// <summary>Напівширина з урахуванням заокруглених у плані кутів (ніс і корма звужуються).</summary>
        static float HalfWidth(CarShape c, float y, float z)
        {
            float w = HalfWidth(c, y);
            float half = c.length * 0.5f, start = half - 0.55f;
            float t = Mathf.Clamp01((Mathf.Abs(z) - start) / (half + 0.05f - start));
            return w - 0.2f * (1f - Mathf.Sqrt(1f - t * t));
        }

        static Mesh BuildBody(CarShape c)
        {
            var outline = Outline(c);
            int n = outline.Count;
            const float bevel = 0.07f;
            // Зсунутий всередину силует (для заокруглення ребер).
            var inner = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                Vector2 a = outline[(k + n - 1) % n], b = outline[k], d = outline[(k + 1) % n];
                Vector2 e1 = (b - a).normalized, e2 = (d - b).normalized;
                Vector2 n1 = new Vector2(e1.y, -e1.x), n2 = new Vector2(e2.y, -e2.x); // назовні (обхід за годинниковою в zy)
                Vector2 nn = (n1 + n2).normalized;
                inner[k] = b - nn * bevel * 0.6f;
            }
            // Перевірка напрямку обходу: якщо назовні виявилось усередину — розвертаємо.
            float area = 0f;
            for (int k = 0; k < n; k++) area += outline[k].x * outline[(k + 1) % n].y - outline[(k + 1) % n].x * outline[k].y;
            if (area < 0f)
                for (int k = 0; k < n; k++) inner[k] = outline[k] * 2f - inner[k];

            var verts = new List<Vector3>();
            var tris = new List<int>();
            // Чотири зрізи по ширині: лівий борт (inner), лівий край (outline), правий край, правий борт.
            Vector3 P(Vector2 zy, float side, float inset) => new Vector3(side * (HalfWidth(c, zy.y, zy.x) - inset), zy.y, zy.x);
            var slices = new[] { (inner, -1f, 0f), (outline.ToArray(), -1f, bevel), (outline.ToArray(), 1f, bevel), (inner, 1f, 0f) };
            int baseIdx = 0;
            foreach (var (pts, side, inset) in slices)
            {
                foreach (var p in pts) verts.Add(P(p, side, inset));
            }
            for (int s = 0; s < 3; s++)
            for (int k = 0; k < n; k++)
            {
                int a = s * n + k, b = s * n + (k + 1) % n, c2 = (s + 1) * n + k, d = (s + 1) * n + (k + 1) % n;
                tris.AddRange(area > 0f ? new[] { a, c2, b, b, c2, d } : new[] { a, b, c2, b, d, c2 });
            }
            baseIdx = verts.Count;

            // Боковини (окремі вершини — плоска нормаль): тріангуляція силуету.
            var capTris = EarClip(inner);
            foreach (float side in new[] { -1f, 1f })
            {
                int start = verts.Count;
                foreach (var p in inner) verts.Add(P(p, side, 0f));
                for (int k = 0; k < capTris.Count; k += 3)
                {
                    bool flip = (side > 0f) ^ (area > 0f);
                    tris.Add(start + capTris[k]);
                    tris.Add(start + capTris[flip ? k + 2 : k + 1]);
                    tris.Add(start + capTris[flip ? k + 1 : k + 2]);
                }
            }

            FixWinding(verts, tris, new Vector3(0f, 0.85f, 0f));
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Скло: бокові вікна і нахилені лобове та заднє.</summary>
        static Mesh BuildGlass(CarShape c)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var tri = EarClip(c.window);
            foreach (float side in new[] { -1f, 1f })
            {
                int start = verts.Count;
                foreach (var p in c.window) verts.Add(new Vector3(side * (HalfWidth(c, p.y) + 0.006f), p.y, p.x));
                float area = 0f;
                for (int k = 0; k < c.window.Length; k++)
                    area += c.window[k].x * c.window[(k + 1) % c.window.Length].y - c.window[(k + 1) % c.window.Length].x * c.window[k].y;
                bool flip = (side > 0f) ^ (area > 0f);
                for (int k = 0; k < tri.Count; k += 3)
                {
                    tris.Add(start + tri[k]);
                    tris.Add(start + tri[flip ? k + 2 : k + 1]);
                    tris.Add(start + tri[flip ? k + 1 : k + 2]);
                }
            }
            void Slanted(Vector2 lo, Vector2 hi, bool front)
            {
                int s = verts.Count;
                float wl = HalfWidth(c, lo.y) - 0.1f, wh = HalfWidth(c, hi.y) - 0.12f;
                Vector2 dir = (hi - lo).normalized, nrm = front ? new Vector2(-dir.y, dir.x) : new Vector2(dir.y, -dir.x);
                Vector2 o = nrm * 0.008f;
                if (nrm.y < 0f) o = -o;
                verts.Add(new Vector3(-wl, lo.y + o.y, lo.x + o.x));
                verts.Add(new Vector3(wl, lo.y + o.y, lo.x + o.x));
                verts.Add(new Vector3(-wh, hi.y + o.y, hi.x + o.x));
                verts.Add(new Vector3(wh, hi.y + o.y, hi.x + o.x));
                if (front) tris.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
                else tris.AddRange(new[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });
            }
            Slanted(c.windshieldBottom, c.windshieldTop, true);
            Slanted(c.rearBottom, c.rearTop, false);
            FixWinding(verts, tris, new Vector3(0f, 0.85f, 0f));
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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

        /// <summary>Детальна машина: кузов, скло, оптика, дзеркала, номери, колеса з дисками.</summary>
        static Transform[] BuildCarModel(Transform car, bool hatch, Material paint, out float length, out float wheelR)
        {
            var c = hatch ? Hatch : Sedan;
            length = c.length;
            wheelR = c.wheelR;
            MeshObject("Body", car, hatch ? carBodyHatch : carBodySedan, paint, Vector3.zero, Quaternion.identity, Vector3.one);
            MeshObject("Glass", car, hatch ? carGlassHatch : carGlassSedan, glass, Vector3.zero, Quaternion.identity, Vector3.one);

            float hw = c.width * 0.5f, front = c.top[c.top.Length - 3].x, rear = c.top[2].x;
            // Тонкі LED-фари з «бровою» денних вогнів, вузькі задні ліхтарі, що заходять на крило.
            foreach (float s in new[] { -1f, 1f })
            {
                Cube("Headlight", car, new Vector3(s * (hw - 0.3f), 0.8f, front - 0.0f), new Vector3(0.46f, 0.075f, 0.08f), headlight, false,
                    Quaternion.Euler(0f, s * -14f, 0f));
                Cube("DRL", car, new Vector3(s * (hw - 0.3f), 0.752f, front - 0.0f), new Vector3(0.4f, 0.018f, 0.07f), headlight, false,
                    Quaternion.Euler(0f, s * -14f, 0f));
                Cube("Taillight", car, new Vector3(s * (hw - 0.24f), 0.9f, rear + 0.04f), new Vector3(0.42f, 0.07f, 0.08f), taillight, false);
                Cube("Taillight", car, new Vector3(s * (hw - 0.03f), 0.9f, rear + 0.2f), new Vector3(0.06f, 0.06f, 0.26f), taillight, false);
                // Дзеркало на ніжці.
                Cube("Mirror", car, new Vector3(s * (HalfWidth(c, 1.08f) + 0.1f), 1.12f, c.windshieldBottom.x - 0.15f),
                    new Vector3(0.18f, 0.1f, 0.09f), paint, false);
                // Хромована рамка бокових вікон (низ + верх).
                float bx = HalfWidth(c, 1.07f) + 0.008f;
                float z0 = c.window[0].x, z1 = c.window[c.window.Length - 1].x;
                Cube("Chrome", car, new Vector3(s * bx, 1.06f, (z0 + z1) * 0.5f), new Vector3(0.014f, 0.022f, z1 - z0), chromeMat, false);
                float rx = HalfWidth(c, 1.42f) + 0.006f;
                Cube("Chrome", car, new Vector3(s * rx, 1.43f, (c.window[2].x + c.window[3].x) * 0.5f),
                    new Vector3(0.012f, 0.016f, c.window[3].x - c.window[2].x), chromeMat, false);
                // Ручки дверей у колір кузова з хромом.
                Cube("Handle", car, new Vector3(s * (hw + 0.004f), 0.99f, 0.2f), new Vector3(0.02f, 0.025f, 0.17f), chromeMat, false);
                Cube("Handle", car, new Vector3(s * (hw + 0.004f), 0.99f, -0.9f), new Vector3(0.02f, 0.025f, 0.17f), chromeMat, false);
                // Поріг — темна смуга внизу дверей.
                Cube("Sill", car, new Vector3(s * (hw - 0.02f), 0.33f, 0f), new Vector3(0.04f, 0.07f, c.wheelBase - 0.85f), carDark, false);
                // Вихлопні патрубки.
                Primitive(PrimitiveType.Cylinder, "Exhaust", car, new Vector3(s * 0.55f, 0.36f, rear + 0.02f), new Vector3(0.09f, 0.06f, 0.09f),
                    chromeMat, false, Quaternion.Euler(90f, 0f, 0f));
            }
            // Ґрати: темні, у хромовій рамці.
            Cube("GrilleFrame", car, new Vector3(0f, 0.64f, front + 0.055f), new Vector3(0.62f, 0.2f, 0.05f), chromeMat, false);
            Cube("Grille", car, new Vector3(0f, 0.64f, front + 0.07f), new Vector3(0.57f, 0.16f, 0.05f), carDark, false);
            Cube("Bumper_F", car, new Vector3(0f, 0.38f, front + 0.08f), new Vector3(c.width * 0.86f, 0.12f, 0.08f), carDark, false);
            Cube("Bumper_R", car, new Vector3(0f, 0.4f, rear - 0.05f), new Vector3(c.width * 0.86f, 0.12f, 0.08f), carDark, false);
            Cube("Plate_F", car, new Vector3(0f, 0.46f, front + 0.12f), new Vector3(0.52f, 0.11f, 0.02f), lineWhite, false);
            Cube("Plate_R", car, new Vector3(0f, 0.62f, rear - 0.06f), new Vector3(0.52f, 0.11f, 0.02f), lineWhite, false);
            // Світлова смуга через усю корму між задніми ліхтарями.
            Cube("Taillight", car, new Vector3(0f, 0.9f, rear + 0.035f), new Vector3(c.width * 0.62f, 0.035f, 0.06f), taillight, false);
            // Номер (однаковий спереду й ззаду): «AT 1234 KB».
            EnsureClassicAssets();
            string plate = RandomPlate(plateRng);
            var pg = new Geom();
            AddText(pg, plateTextMat, plate, car.TransformPoint(new Vector3(0f, 0.62f, rear - 0.071f)) - car.position, car.right, -car.forward, 0.065f, 0.46f);
            AddText(pg, plateTextMat, plate, car.TransformPoint(new Vector3(0f, 0.46f, front + 0.131f)) - car.position, -car.right, car.forward, 0.065f, 0.46f);
            var plateGo = new GameObject("PlateText");
            plateGo.transform.SetParent(car, false);
            plateGo.transform.rotation = Quaternion.identity;
            plateGo.transform.position = car.position;
            pg.Emit(plateGo.transform, "Plate", false);
            Cube("Underbody", car, new Vector3(0f, 0.3f, 0f), new Vector3(c.width * 0.9f, 0.12f, c.length * 0.9f), carDark, false);

            // Колеса: шина + диск з обох боків.
            var wheels = new Transform[4];
            int n = 0;
            float wz = c.wheelBase * 0.5f, wx = hw - 0.14f;
            foreach (var wp in new[] { new Vector3(-wx, c.wheelR, wz), new Vector3(wx, c.wheelR, wz), new Vector3(-wx, c.wheelR, -wz), new Vector3(wx, c.wheelR, -wz) })
            {
                var w = Empty("Wheel", car, wp);
                Primitive(PrimitiveType.Cylinder, "Tire", w, Vector3.zero, new Vector3(c.wheelR * 2f, 0.11f, c.wheelR * 2f), tire, false,
                    Quaternion.Euler(0f, 0f, 90f));
                float side = Mathf.Sign(wp.x);
                MeshObject("Rim", w, rimMesh, hatch ? rimMetal : rimDark, new Vector3(side * 0.1f, 0f, 0f), Quaternion.Euler(0f, side * 90f, 0f),
                    Vector3.one * (c.wheelR / 0.33f));
                // Глибина диска: темна «чаша» за спицями.
                Primitive(PrimitiveType.Cylinder, "RimBack", w, new Vector3(side * 0.06f, 0f, 0f), new Vector3(c.wheelR * 1.45f, 0.01f, c.wheelR * 1.45f),
                    tireSide, false, Quaternion.Euler(0f, 0f, 90f));
                wheels[n++] = w;
            }
            return wheels;
        }
    }
}
