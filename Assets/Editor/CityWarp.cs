using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Криві вулиці й пагорби: місто будується на рівній сітці, а потім уся статична геометрія
    /// «вигинається» функцією TrafficSystem.Warp.
    ///   • сітки (асфальт, тротуари, будинки, розмітка, дроти) дрібно діляться й гнуться вершина за вершиною;
    ///   • дрібні цілісні речі (ліхтарі, світлофори, дерева, лавки, люки) переставляються цілими й доповертаються;
    ///   • прямокутні колайдери стають сітками й зливаються в один колайдер на квартал.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        /// <summary>Найбільша довжина ребра після поділу, м — щоб довгі грані повторювали вигин.</summary>
        const float WarpEdge = 6f;

        static void WarpCityStatic(Transform root, TrafficSystem sys, params Transform[] rigidRoots)
        {
            if (!sys.Warped) return;

            // --- Що переносимо цілим ---
            var rigid = new List<Transform>();
            var rigidSet = new HashSet<Transform>();
            void AddRigid(Transform t)
            {
                for (var p = t; p != null && p != root; p = p.parent)
                    if (rigidSet.Contains(p)) return;
                rigid.Add(t);
                rigidSet.Add(t);
            }
            foreach (var rr in rigidRoots)
                if (rr != null)
                    foreach (Transform c in rr) AddRigid(c);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Tree" || PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) AddRigid(t);
            bool UnderRigid(Transform t)
            {
                for (var p = t; p != null && p != root; p = p.parent)
                    if (rigidSet.Contains(p)) return true;
                return false;
            }

            // --- Сітки: гнемо вершини ---
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || UnderRigid(mf.transform)) continue;
                mf.sharedMesh = WarpMesh(mf.sharedMesh, mf.transform.localToWorldMatrix, sys);
            }

            // --- Колайдери: коробки → гнуті сітки, по одному злитому колайдеру на квартал ---
            var groups = new Dictionary<Transform, List<CombineInstance>>();
            foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (UnderRigid(box.transform) || box.isTrigger || box.attachedRigidbody != null) continue;
                var cube = BoxMesh(box.center, box.size);
                var warped = WarpMesh(cube, box.transform.localToWorldMatrix, sys);
                Object.DestroyImmediate(cube);
                var owner = BlockOf(box.transform, root);
                if (!groups.TryGetValue(owner, out var list)) groups[owner] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = warped, transform = owner.worldToLocalMatrix * box.transform.localToWorldMatrix });
                Object.DestroyImmediate(box);
            }
            foreach (var kv in groups)
            {
                var m = new Mesh { indexFormat = IndexFormat.UInt32, name = kv.Key.name + "_Collision" };
                m.CombineMeshes(kv.Value.ToArray(), true, true);
                m.RecalculateBounds();
                foreach (var ci in kv.Value) Object.DestroyImmediate(ci.mesh);
                SceneOptimizer.SaveMeshAsset(m);
                var go = new GameObject("Collision");
                go.transform.SetParent(kv.Key, false);
                go.isStatic = true;
                go.AddComponent<MeshCollider>().sharedMesh = m;
            }

            // --- Цілі речі: переносимо на криву вулицю й доповертаємо за нею ---
            foreach (var t in rigid)
            {
                Vector3 p = t.position;
                Vector3 f = t.forward;
                Vector3 nf = sys.WarpDir(p, new Vector3(f.x, 0f, f.z).normalized);
                float yaw = Vector3.SignedAngle(new Vector3(f.x, 0f, f.z), new Vector3(nf.x, 0f, nf.z), Vector3.up);
                t.SetPositionAndRotation(sys.Warp(p), Quaternion.Euler(0f, float.IsNaN(yaw) ? 0f : yaw, 0f) * t.rotation);
            }
        }

        /// <summary>Квартал (Block) або корінь міста — куди складати злитий колайдер.</summary>
        static Transform BlockOf(Transform t, Transform root)
        {
            for (var p = t; p != null && p != root; p = p.parent)
                if (p.name == "Block") return p;
            return root;
        }

        static Mesh BoxMesh(Vector3 c, Vector3 s)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var m = Object.Instantiate(cube);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = c + Vector3.Scale(v[i], s);
            m.vertices = v;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Копія сітки, вигнута Warp: трикутники з довгими ребрами діляться (до WarpEdge у світі),
        /// кожна вершина переноситься у світі й повертається в локальні координати об'єкта.
        /// </summary>
        static Mesh WarpMesh(Mesh src, Matrix4x4 l2w, TrafficSystem sys)
        {
            Matrix4x4 w2l = l2w.inverse, l2wT = l2w.transpose, nrm = w2l.transpose;
            var sv = src.vertices;
            var sn = src.normals;
            var suv = src.uv;
            var suv2 = src.uv2;
            var sc = src.colors;
            bool hasN = sn != null && sn.Length == sv.Length, hasUv = suv != null && suv.Length == sv.Length;
            bool hasUv2 = suv2 != null && suv2.Length == sv.Length, hasC = sc != null && sc.Length == sv.Length;

            var v = new List<Vector3>(sv.Length);   // у світі (пласко), гнемо наприкінці
            var n = new List<Vector3>(sv.Length);
            var uv = new List<Vector2>(sv.Length);
            var uv2 = new List<Vector2>();
            var col = new List<Color>();
            for (int i = 0; i < sv.Length; i++)
            {
                v.Add(l2w.MultiplyPoint3x4(sv[i]));
                n.Add(hasN ? nrm.MultiplyVector(sn[i]).normalized : Vector3.up);
                uv.Add(hasUv ? suv[i] : Vector2.zero);
                if (hasUv2) uv2.Add(suv2[i]);
                if (hasC) col.Add(sc[i]);
            }

            // Поділ найдовшого ребра навпіл, доки всі ребра не стануть коротші за WarpEdge.
            // Середини ребер спільні для сусідніх трикутників — без щілин і зайвих вершин;
            // довгі тонкі трикутники (дроти, бордюри) діляться лише вздовж.
            var mids = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mids.TryGetValue(key, out int m)) return m;
                m = v.Count;
                v.Add((v[a] + v[b]) * 0.5f);
                n.Add((n[a] + n[b]).normalized);
                uv.Add((uv[a] + uv[b]) * 0.5f);
                if (hasUv2) uv2.Add((uv2[a] + uv2[b]) * 0.5f);
                if (hasC) col.Add((col[a] + col[b]) * 0.5f);
                mids[key] = m;
                return m;
            }
            const float maxSq = WarpEdge * WarpEdge;
            var subs = new List<int>[src.subMeshCount];
            var stack = new Stack<(int, int, int, int)>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var outT = subs[s] = new List<int>(tris.Length);
                for (int k = 0; k < tris.Length; k += 3)
                {
                    stack.Push((tris[k], tris[k + 1], tris[k + 2], 0));
                    while (stack.Count > 0)
                    {
                        var (a, b, c, depth) = stack.Pop();
                        float ab = (v[a] - v[b]).sqrMagnitude, bc = (v[b] - v[c]).sqrMagnitude, ca = (v[c] - v[a]).sqrMagnitude;
                        float e = Mathf.Max(ab, Mathf.Max(bc, ca));
                        if (e <= maxSq || depth > 24) { outT.Add(a); outT.Add(b); outT.Add(c); continue; }
                        // Обертаємо так, щоб найдовше ребро було a–b, і ділимо його.
                        if (bc >= ab && bc >= ca) { int t = a; a = b; b = c; c = t; }
                        else if (ca >= ab && ca >= bc) { int t = c; c = b; b = a; a = t; }
                        int mid = Mid(a, b);
                        stack.Push((a, mid, c, depth + 1));
                        stack.Push((mid, b, c, depth + 1));
                    }
                }
            }

            // Гнемо: позиції — Warp, нормалі — через матрицю Якобі (кофактори).
            const float h = 0.5f;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                Vector3 wp = sys.Warp(p);
                Vector3 jx = (sys.Warp(p + Vector3.right * h) - sys.Warp(p - Vector3.right * h)) / (2f * h);
                Vector3 jz = (sys.Warp(p + Vector3.forward * h) - sys.Warp(p - Vector3.forward * h)) / (2f * h);
                Vector3 jy = Vector3.up;
                Vector3 nn = n[i];
                Vector3 wn = nn.x * Vector3.Cross(jy, jz) + nn.y * Vector3.Cross(jz, jx) + nn.z * Vector3.Cross(jx, jy);
                v[i] = w2l.MultiplyPoint3x4(wp);
                n[i] = l2wT.MultiplyVector(wn).normalized;
            }

            var m = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, name = src.name + "_w" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            if (hasUv2) m.SetUVs(1, uv2);
            if (hasC) m.SetColors(col);
            m.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) m.SetTriangles(subs[s], s);
            m.RecalculateBounds();
            if (hasUv) m.RecalculateTangents();
            return m;
        }
    }
}
