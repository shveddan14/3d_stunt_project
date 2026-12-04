using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Генератори гладкої геометрії для моделей у коді: трубки зі змінною товщиною (кінцівки, рама, вихлоп),
    /// еліпсоїди (голова, шолом, кисті), тори (шини, обода), видавлені силуети з фаскою (сидіння, пластик,
    /// акумулятор), пружини. Збирач MeshKit складає все в одну сітку з кількома матеріалами.
    /// </summary>
    public class MeshKit
    {
        readonly List<(Mesh mesh, Matrix4x4 m, Material mat)> parts = new List<(Mesh, Matrix4x4, Material)>();

        public MeshKit Add(Mesh mesh, Material mat) => Add(mesh, Matrix4x4.identity, mat);

        public MeshKit Add(Mesh mesh, Matrix4x4 m, Material mat)
        {
            if (mesh != null && mat != null) parts.Add((mesh, m, mat));
            return this;
        }

        public bool Empty => parts.Count == 0;

        /// <summary>Одна сітка, по підсітці на матеріал.</summary>
        public Mesh Build(string name, out Material[] materials)
        {
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            var order = new List<Material>();
            foreach (var (mesh, m, mat) in parts)
            {
                if (!byMat.TryGetValue(mat, out var list)) { byMat[mat] = list = new List<CombineInstance>(); order.Add(mat); }
                list.Add(new CombineInstance { mesh = mesh, transform = m });
            }
            var subs = new List<CombineInstance>();
            foreach (var mat in order)
            {
                var sub = new Mesh { indexFormat = IndexFormat.UInt32 };
                sub.CombineMeshes(byMat[mat].ToArray(), true, true);
                subs.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
            }
            var result = new Mesh { indexFormat = IndexFormat.UInt32, name = name };
            result.CombineMeshes(subs.ToArray(), false, false);
            result.RecalculateBounds();
            result.RecalculateTangents();
            foreach (var s in subs) Object.DestroyImmediate(s.mesh);
            foreach (var (mesh, _, _) in parts) Object.DestroyImmediate(mesh);
            materials = order.ToArray();
            return result;
        }

        /// <summary>Повісити зібрану сітку на об'єкт (MeshFilter + MeshRenderer).</summary>
        public GameObject Attach(GameObject go, string name)
        {
            var mesh = Build(name, out var mats);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }
    }

    public static class Geo
    {
        /// <summary>
        /// Трубка вздовж ламаної: у кожній точці свій радіус; переріз — еліпс (ex — по горизонталі, ey — по вертикалі
        /// відносно напрямку). Кінці заокруглені півсферами (round) або плоскі.
        /// </summary>
        public static Mesh Tube(IList<Vector3> path, IList<float> radii, int seg = 12, bool round = true, float ex = 1f, float ey = 1f,
            Vector3? upHint = null)
        {
            var pts = new List<Vector3>(path);
            var rad = new List<float>(radii);
            // Згладжуємо ламану: по дві проміжні точки на кожен відрізок.
            if (pts.Count > 2) Smooth(pts, rad);

            var rings = new List<(Vector3 c, Vector3 a, Vector3 b, float r)>();
            Vector3 up = upHint ?? Vector3.up;
            Vector3 prevA = Vector3.zero;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 t = i == 0 ? pts[1] - pts[0] : i == pts.Count - 1 ? pts[i] - pts[i - 1] : pts[i + 1] - pts[i - 1];
                t.Normalize();
                Vector3 a;
                if (i == 0)
                {
                    a = Vector3.Cross(t, up);
                    if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(t, Vector3.right);
                    a.Normalize();
                }
                else a = (prevA - t * Vector3.Dot(prevA, t)).normalized; // паралельне перенесення
                Vector3 b = Vector3.Cross(a, t).normalized;
                prevA = a;
                rings.Add((pts[i], a * ex, b * ey, rad[i]));
            }

            var v = new List<Vector3>();
            var tri = new List<int>();
            // Півсфера на початку і в кінці — додаткові кільця, що звужуються.
            var all = new List<(Vector3 c, Vector3 a, Vector3 b, float r)>();
            const int capRings = 4;
            if (round)
            {
                var f = rings[0];
                Vector3 dir = (rings[0].c - rings[1].c).normalized;
                for (int k = capRings; k >= 1; k--)
                {
                    float ang = k / (float)capRings * Mathf.PI * 0.5f;
                    all.Add((f.c + dir * Mathf.Sin(ang) * f.r, f.a, f.b, f.r * Mathf.Cos(ang)));
                }
            }
            all.AddRange(rings);
            if (round)
            {
                var l = rings[rings.Count - 1];
                Vector3 dir = (l.c - rings[rings.Count - 2].c).normalized;
                for (int k = 1; k <= capRings; k++)
                {
                    float ang = k / (float)capRings * Mathf.PI * 0.5f;
                    all.Add((l.c + dir * Mathf.Sin(ang) * l.r, l.a, l.b, l.r * Mathf.Cos(ang)));
                }
            }
            var centers = new List<Vector3>();
            foreach (var r in all)
                for (int s = 0; s <= seg; s++)
                {
                    float ang = s / (float)seg * Mathf.PI * 2f;
                    v.Add(r.c + (r.a * Mathf.Cos(ang) + r.b * Mathf.Sin(ang)) * Mathf.Max(r.r, 0.0005f));
                    centers.Add(r.c);
                }
            int row = seg + 1;
            for (int i = 0; i < all.Count - 1; i++)
                for (int s = 0; s < seg; s++)
                {
                    int p0 = i * row + s, p1 = p0 + 1, p2 = p0 + row, p3 = p2 + 1;
                    tri.AddRange(new[] { p0, p2, p1, p1, p2, p3 });
                }
            FixOutward(v, tri, i => centers[i]);
            if (!round)
            {
                int before = tri.Count;
                Cap(v, tri, 0, row, seg, false);
                Vector3 d0 = all[0].c - all[1].c;
                OrientAlong(v, tri, before, d0);
                before = tri.Count;
                Cap(v, tri, (all.Count - 1) * row, row, seg, true);
                OrientAlong(v, tri, before, all[all.Count - 1].c - all[all.Count - 2].c);
            }
            return Finish(v, tri);
        }

        /// <summary>
        /// Шматок поверхні трубки (для принтів на одязі): ті самі path/radii/ex/ey/upHint, що й у Tube, кути [ang0, ang1]
        /// (0 — бік «a», π/2 — бік «b»), частина довжини [t0, t1]. Трохи піднятий над поверхнею (lift). UV — 0..1 по куту й довжині.
        /// </summary>
        public static Mesh TubePatch(IList<Vector3> path, IList<float> radii, float ex, float ey, Vector3? upHint,
            float ang0, float ang1, float t0, float t1, float lift = 0.004f, int nu = 20, int nv = 24)
        {
            var pts = new List<Vector3>(path);
            var rad = new List<float>(radii);
            if (pts.Count > 2) Smooth(pts, rad);
            var rings = new List<(Vector3 c, Vector3 a, Vector3 b, float r)>();
            Vector3 up = upHint ?? Vector3.up, prevA = Vector3.zero;
            var cum = new List<float>();
            float total = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 t = i == 0 ? pts[1] - pts[0] : i == pts.Count - 1 ? pts[i] - pts[i - 1] : pts[i + 1] - pts[i - 1];
                t.Normalize();
                Vector3 a;
                if (i == 0)
                {
                    a = Vector3.Cross(t, up);
                    if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(t, Vector3.right);
                    a.Normalize();
                }
                else a = (prevA - t * Vector3.Dot(prevA, t)).normalized;
                Vector3 b = Vector3.Cross(a, t).normalized;
                prevA = a;
                if (i > 0) total += Vector3.Distance(pts[i], pts[i - 1]);
                cum.Add(total);
                rings.Add((pts[i], a * ex, b * ey, rad[i]));
            }
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var centers = new List<Vector3>();
            for (int j = 0; j <= nv; j++)
            {
                float L = Mathf.Lerp(t0, t1, j / (float)nv) * total;
                int k = 0;
                while (k < cum.Count - 2 && cum[k + 1] < L) k++;
                float f = Mathf.InverseLerp(cum[k], cum[k + 1], L);
                var r0 = rings[k];
                var r1 = rings[k + 1];
                Vector3 c = Vector3.Lerp(r0.c, r1.c, f), A = Vector3.Lerp(r0.a, r1.a, f), B = Vector3.Lerp(r0.b, r1.b, f);
                float rr = Mathf.Lerp(r0.r, r1.r, f);
                for (int i = 0; i <= nu; i++)
                {
                    float ang = Mathf.Lerp(ang0, ang1, i / (float)nu);
                    Vector3 p = c + (A * Mathf.Cos(ang) + B * Mathf.Sin(ang)) * rr;
                    v.Add(p + (p - c).normalized * lift);
                    uv.Add(new Vector2(i / (float)nu, j / (float)nv));
                    centers.Add(c);
                }
            }
            var tri = new List<int>();
            int row = nu + 1;
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int p0 = j * row + i, p1 = p0 + 1, p2 = p0 + row, p3 = p2 + 1;
                    tri.AddRange(new[] { p0, p2, p1, p1, p2, p3 });
                }
            FixOutward(v, tri, i => centers[i]);
            var m = new Mesh();
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Розвернути трикутники нормаллю назовні від «центру» своєї вершини.</summary>
        static void FixOutward(List<Vector3> v, List<int> tri, System.Func<int, Vector3> centerOf)
        {
            for (int k = 0; k < tri.Count; k += 3)
            {
                Vector3 a = v[tri[k]], b = v[tri[k + 1]], c = v[tri[k + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) continue;
                Vector3 mid = (a + b + c) / 3f;
                Vector3 cc = (centerOf(tri[k]) + centerOf(tri[k + 1]) + centerOf(tri[k + 2])) / 3f;
                if (Vector3.Dot(n, mid - cc) < 0f) { int t = tri[k + 1]; tri[k + 1] = tri[k + 2]; tri[k + 2] = t; }
            }
        }

        static void Cap(List<Vector3> v, List<int> tri, int start, int row, int seg, bool end)
        {
            Vector3 c = Vector3.zero;
            for (int s = 0; s < seg; s++) c += v[start + s];
            c /= seg;
            int ci = v.Count;
            v.Add(c);
            for (int s = 0; s < seg; s++)
            {
                if (end) tri.AddRange(new[] { ci, start + s, start + s + 1 });
                else tri.AddRange(new[] { ci, start + s + 1, start + s });
            }
        }

        static void OrientAlong(List<Vector3> v, List<int> tri, int from, Vector3 dir)
        {
            for (int k = from; k < tri.Count; k += 3)
            {
                Vector3 a = v[tri[k]], b = v[tri[k + 1]], c = v[tri[k + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), dir) < 0f) { int t = tri[k + 1]; tri[k + 1] = tri[k + 2]; tri[k + 2] = t; }
            }
        }

        static void Smooth(List<Vector3> pts, List<float> rad)
        {
            // Catmull-Rom: проміжні точки між вузлами.
            var np = new List<Vector3>();
            var nr = new List<float>();
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 p0 = pts[Mathf.Max(0, i - 1)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(pts.Count - 1, i + 2)];
                for (int k = 0; k < 3; k++)
                {
                    float t = k / 3f;
                    np.Add(CatmullRom(p0, p1, p2, p3, t));
                    nr.Add(Mathf.Lerp(rad[i], rad[i + 1], t));
                }
            }
            np.Add(pts[pts.Count - 1]);
            nr.Add(rad[rad.Count - 1]);
            pts.Clear(); pts.AddRange(np);
            rad.Clear(); rad.AddRange(nr);
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>Еліпсоїд з центром c і півосями r (у локальних осях rot).</summary>
        public static Mesh Ellipsoid(Vector3 c, Vector3 r, int seg = 14, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity;
            var v = new List<Vector3>();
            var tri = new List<int>();
            int rows = seg / 2 + 1;
            for (int i = 0; i <= rows; i++)
            {
                float lat = Mathf.PI * i / rows - Mathf.PI * 0.5f;
                for (int s = 0; s <= seg; s++)
                {
                    float lon = s / (float)seg * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon) * r.x, Mathf.Sin(lat) * r.y, Mathf.Cos(lat) * Mathf.Sin(lon) * r.z);
                    v.Add(c + q * p);
                }
            }
            int row = seg + 1;
            for (int i = 0; i < rows; i++)
                for (int s = 0; s < seg; s++)
                {
                    int p0 = i * row + s, p1 = p0 + 1, p2 = p0 + row, p3 = p2 + 1;
                    tri.AddRange(new[] { p0, p1, p2, p1, p3, p2 });
                }
            FixOutward(v, tri, _ => c);
            return Finish(v, tri);
        }

        /// <summary>Тор (шина, обід) з віссю X у точці c.</summary>
        public static Mesh Torus(Vector3 c, float major, float minor, int segMajor = 32, int segMinor = 10, float squashX = 1f)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            var centers = new List<Vector3>();
            for (int i = 0; i <= segMajor; i++)
            {
                float a = i / (float)segMajor * Mathf.PI * 2f;
                Vector3 dir = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                for (int j = 0; j <= segMinor; j++)
                {
                    float b = j / (float)segMinor * Mathf.PI * 2f;
                    Vector3 p = dir * (major + Mathf.Cos(b) * minor) + Vector3.right * Mathf.Sin(b) * minor * squashX;
                    v.Add(c + p);
                    centers.Add(c + dir * major);
                }
            }
            int row = segMinor + 1;
            for (int i = 0; i < segMajor; i++)
                for (int j = 0; j < segMinor; j++)
                {
                    int p0 = i * row + j, p1 = p0 + 1, p2 = p0 + row, p3 = p2 + 1;
                    tri.AddRange(new[] { p0, p2, p1, p1, p2, p3 });
                }
            FixOutward(v, tri, i => centers[i]);
            return Finish(v, tri);
        }

        /// <summary>Циліндр між двома точками (плоскі торці).</summary>
        public static Mesh Cylinder(Vector3 a, Vector3 b, float r, int seg = 16) =>
            Tube(new[] { a, b }, new[] { r, r }, seg, round: false);

        /// <summary>Пружина (амортизатор).</summary>
        public static Mesh Spring(Vector3 a, Vector3 b, float coilR, float wireR, int turns = 7)
        {
            Vector3 axis = (b - a);
            Vector3 x = Vector3.Cross(axis.normalized, Vector3.right).normalized;
            if (x.sqrMagnitude < 0.5f) x = Vector3.Cross(axis.normalized, Vector3.up).normalized;
            Vector3 y = Vector3.Cross(axis.normalized, x);
            var path = new List<Vector3>();
            var rad = new List<float>();
            int n = turns * 12;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, ang = t * turns * Mathf.PI * 2f;
                path.Add(a + axis * t + (x * Mathf.Cos(ang) + y * Mathf.Sin(ang)) * coilR);
                rad.Add(wireR);
            }
            return Tube(path, rad, 6, round: false);
        }

        /// <summary>
        /// Видавлений силует (у площині ZY) завширшки 2·halfWidth з фаскою по ребрах.
        /// taper(y) — наскільки звузити на висоті y (для бака, сидіння тощо).
        /// </summary>
        public static Mesh Extrude(IList<Vector2> outline, float halfWidth, float bevel, System.Func<float, float> taper = null, float x0 = 0f)
        {
            int n = outline.Count;
            float area = 0f;
            for (int k = 0; k < n; k++) area += outline[k].x * outline[(k + 1) % n].y - outline[(k + 1) % n].x * outline[k].y;
            var inner = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                Vector2 a = outline[(k + n - 1) % n], b = outline[k], d = outline[(k + 1) % n];
                Vector2 e1 = (b - a).normalized, e2 = (d - b).normalized;
                Vector2 nn = (new Vector2(e1.y, -e1.x) + new Vector2(e2.y, -e2.x)).normalized;
                if (area < 0f) nn = -nn;
                inner[k] = b - nn * bevel * 0.7f;
            }
            float W(float y) => halfWidth - (taper != null ? taper(y) : 0f);
            var v = new List<Vector3>();
            var tri = new List<int>();
            var slices = new[] { (inner, -1f, 0f), (ToArr(outline), -1f, bevel), (ToArr(outline), 1f, bevel), (inner, 1f, 0f) };
            foreach (var (pts, side, inset) in slices)
                foreach (var p in pts) v.Add(new Vector3(x0 + side * Mathf.Max(0.002f, W(p.y) - inset), p.y, p.x));
            for (int s = 0; s < 3; s++)
                for (int k = 0; k < n; k++)
                {
                    int a = s * n + k, b = s * n + (k + 1) % n, c = (s + 1) * n + k, d = (s + 1) * n + (k + 1) % n;
                    tri.AddRange(new[] { a, b, c, b, d, c });
                }
            var capTris = EarClip(inner);
            foreach (float side in new[] { -1f, 1f })
            {
                int start = v.Count;
                foreach (var p in inner) v.Add(new Vector3(x0 + side * Mathf.Max(0.002f, W(p.y)), p.y, p.x));
                for (int k = 0; k < capTris.Count; k += 3)
                    tri.AddRange(new[] { start + capTris[k], start + capTris[k + 1], start + capTris[k + 2] });
            }
            Vector3 center = Vector3.zero;
            foreach (var p in v) center += p;
            center /= v.Count;
            // Трикутники — нормаллю назовні (від центру).
            for (int k = 0; k < tri.Count; k += 3)
            {
                Vector3 a = v[tri[k]], b = v[tri[k + 1]], c = v[tri[k + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - center) < 0f)
                {
                    int t = tri[k + 1]; tri[k + 1] = tri[k + 2]; tri[k + 2] = t;
                }
            }
            return Finish(v, tri);
        }

        static Vector2[] ToArr(IList<Vector2> l)
        {
            var a = new Vector2[l.Count];
            for (int i = 0; i < a.Length; i++) a[i] = l[i];
            return a;
        }

        /// <summary>Прямокутник із заокругленими кутами (для видавлювання).</summary>
        public static List<Vector2> RoundRect(float z0, float y0, float z1, float y1, float r, int seg = 4)
        {
            var pts = new List<Vector2>();
            r = Mathf.Min(r, (z1 - z0) * 0.5f, (y1 - y0) * 0.5f);
            void Arc(float cz, float cy, float a0)
            {
                for (int k = 0; k <= seg; k++)
                {
                    float a = a0 + k / (float)seg * Mathf.PI * 0.5f;
                    pts.Add(new Vector2(cz + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            }
            Arc(z1 - r, y1 - r, 0f);
            Arc(z0 + r, y1 - r, Mathf.PI * 0.5f);
            Arc(z0 + r, y0 + r, Mathf.PI);
            Arc(z1 - r, y0 + r, Mathf.PI * 1.5f);
            return pts;
        }

        public static List<int> EarClip(IList<Vector2> poly)
        {
            var result = new List<int>();
            var idx = new List<int>();
            for (int k = 0; k < poly.Count; k++) idx.Add(k);
            float area = 0f;
            for (int k = 0; k < poly.Count; k++) area += poly[k].x * poly[(k + 1) % poly.Count].y - poly[(k + 1) % poly.Count].x * poly[k].y;
            float sign = area >= 0f ? 1f : -1f;
            int guard = 0;
            while (idx.Count > 3 && guard++ < 20000)
            {
                bool clipped = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int i0 = idx[(k + idx.Count - 1) % idx.Count], i1 = idx[k], i2 = idx[(k + 1) % idx.Count];
                    Vector2 a = poly[i0], b = poly[i1], c = poly[i2];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross * sign <= 1e-9f) continue;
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

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static Mesh Finish(List<Vector3> v, List<int> tri)
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            // Прості UV: проекція збоку (для однотонних матеріалів цього досить).
            var uv = new Vector2[v.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].z, v[i].y);
            m.uv = uv;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Перенести всі вершини (щоб модель мала початок координат у суглобі).</summary>
        public static Matrix4x4 Offset(Vector3 origin) => Matrix4x4.Translate(-origin);
    }
}
