using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Оптимізація сцени після генерації:
    ///  • статичні шматки (тротуари, будинки, розмітка, бордюри...) зливаються в одну сітку на матеріал —
    ///    тисячі викликів малювання стають десятками; повтор текстур «запікається» в UV;
    ///  • рухомі об'єкти (машини, пішоходи) зливають свої нерухомі частини;
    ///  • дрібниця не кидає тіней;
    ///  • запікається відсікання невидимого (occlusion culling): що за будинком — не малюється.
    /// </summary>
    public static class SceneOptimizer
    {
        const string CombinedDir = "Assets/Generated/Combined";
        static int combinedCounter;

        /// <summary>Злиті сітки зберігаються окремими файлами (а не всередині сцени — інакше сцена задорога для GitHub).</summary>
        public static void ResetCombinedAssets()
        {
            if (AssetDatabase.IsValidFolder(CombinedDir)) AssetDatabase.DeleteAsset(CombinedDir);
            if (!AssetDatabase.IsValidFolder("Assets/Generated")) AssetDatabase.CreateFolder("Assets", "Generated");
            AssetDatabase.CreateFolder("Assets/Generated", "Combined");
            combinedCounter = 0;
        }

        /// <summary>Зберегти згенеровану сітку файлом (щоб не роздувала сцену).</summary>
        public static Mesh SaveMeshAsset(Mesh m) => SaveCombined(m);

        /// <summary>Сітки під root, що досі живуть лише в пам'яті, — у файли.</summary>
        public static void SaveLooseMeshes(Transform root)
        {
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && !EditorUtility.IsPersistent(mf.sharedMesh)) SaveCombined(mf.sharedMesh);
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                if (mc.sharedMesh != null && !EditorUtility.IsPersistent(mc.sharedMesh)) SaveCombined(mc.sharedMesh);
        }

        static Mesh SaveCombined(Mesh m)
        {
            if (!AssetDatabase.IsValidFolder(CombinedDir)) ResetCombinedAssets();
            string clean = string.Concat(m.name.Split(System.IO.Path.GetInvalidFileNameChars()));
            AssetDatabase.CreateAsset(m, $"{CombinedDir}/{combinedCounter++:0000}_{clean}.asset");
            return m;
        }
        /// <summary>
        /// Злити всі статичні сітки під root в одну на матеріал. Колайдери лишаються на місці,
        /// у оригіналів прибираються лише рендерери. Префаби, LOD-групи й фізичні тіла не чіпаються.
        /// </summary>
        public static int CombineStatic(Transform root, string name, bool castShadows = true, System.Func<Renderer, bool> skip = null)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var done = new List<MeshRenderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponentInParent<LODGroup>() != null || r.GetComponentInParent<Rigidbody>() != null) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(r)) continue;
                if (skip != null && skip(r)) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || r.sharedMaterials.Length != 1 || r.sharedMaterial == null) continue;
                var mesh = BakedTiling(r.gameObject, f.sharedMesh);
                if (!groups.TryGetValue(r.sharedMaterial, out var list)) groups[r.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = root.worldToLocalMatrix * r.transform.localToWorldMatrix });
                done.Add(r);
            }
            int made = 0;
            foreach (var kv in groups)
            {
                // Великі групи ділимо, щоб окремі шматки могли відсікатися поза камерою.
                foreach (var chunk in Chunks(kv.Value, 60000))
                {
                    var m = new Mesh { indexFormat = IndexFormat.UInt32, name = $"{name}_{kv.Key.name}" };
                    m.CombineMeshes(chunk.ToArray(), true, true);
                    m.RecalculateBounds();
                    SaveCombined(m);
                    var go = new GameObject($"{name}_{kv.Key.name}");
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = kv.Key;
                    // Пласкі речі (розмітка, газони) тіней не кидають.
                    mr.shadowCastingMode = castShadows && m.bounds.size.y > 0.06f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(go,
                        StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                    made++;
                }
            }
            foreach (var r in done)
            {
                var go = r.gameObject;
                Object.DestroyImmediate(go.GetComponent<SurfaceTiling>());
                Object.DestroyImmediate(go.GetComponent<BuildingFacade>());
                Object.DestroyImmediate(r);
                Object.DestroyImmediate(go.GetComponent<MeshFilter>());
                if (go.GetComponents<Component>().Length == 1 && go.transform.childCount == 0) Object.DestroyImmediate(go);
            }
            return made;
        }

        static IEnumerable<List<CombineInstance>> Chunks(List<CombineInstance> all, int maxVerts)
        {
            var cur = new List<CombineInstance>();
            int verts = 0;
            foreach (var ci in all)
            {
                int v = ci.mesh.vertexCount;
                if (cur.Count > 0 && verts + v > maxVerts)
                {
                    yield return cur;
                    cur = new List<CombineInstance>();
                    verts = 0;
                }
                cur.Add(ci);
                verts += v;
            }
            if (cur.Count > 0) yield return cur;
        }

        /// <summary>Копія сітки з повтором текстури, «запеченим» в UV (замість компонентів SurfaceTiling/BuildingFacade).</summary>
        static Mesh BakedTiling(GameObject go, Mesh src)
        {
            Vector4 st = new Vector4(1f, 1f, 0f, 0f);
            Vector3 s = go.transform.lossyScale;
            var tiling = go.GetComponent<SurfaceTiling>();
            var facade = go.GetComponent<BuildingFacade>();
            if (tiling != null)
            {
                Vector3 p = go.transform.position;
                st = new Vector4(s.x / tiling.tileSize, s.z / tiling.tileSize,
                    (p.x - s.x * 0.5f) / tiling.tileSize, (p.z - s.z * 0.5f) / tiling.tileSize);
            }
            else if (facade != null)
            {
                st = new Vector4(Mathf.Max(1f, Mathf.Round(Mathf.Max(s.x, s.z) / facade.bayWidth)),
                    Mathf.Max(1f, Mathf.Round(s.y / facade.floorHeight)), 0f, 0f);
            }
            else return src;
            var m = Object.Instantiate(src);
            var uv = m.uv;
            for (int k = 0; k < uv.Length; k++) uv[k] = new Vector2(uv[k].x * st.x + st.z, uv[k].y * st.y + st.w);
            m.uv = uv;
            return m;
        }

        /// <summary>
        /// Злити нерухомі частини рухомого об'єкта (машини, тулуба пішохода) в одну сітку з кількома матеріалами.
        /// keepSeparate — гілки, що рухаються окремо (колеса, руки, ноги); їх зливаємо кожну окремо.
        /// </summary>
        public static void CombineDynamic(Transform root, System.Func<Transform, bool> keepSeparate)
        {
            var separate = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && keepSeparate(t) && !HasSeparateAncestor(t, root, keepSeparate)) separate.Add(t);
            foreach (var t in separate) MergeUnder(t, null);
            MergeUnder(root, separate);
        }

        static bool HasSeparateAncestor(Transform t, Transform root, System.Func<Transform, bool> keep)
        {
            for (var p = t.parent; p != null && p != root; p = p.parent)
                if (keep(p)) return true;
            return false;
        }

        static void MergeUnder(Transform owner, List<Transform> exclude)
        {
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            var victims = new List<MeshRenderer>();
            foreach (var r in owner.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (exclude != null && exclude.Exists(e => r.transform == e || r.transform.IsChildOf(e))) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                var mats = r.sharedMaterials;
                for (int sm = 0; sm < f.sharedMesh.subMeshCount && sm < mats.Length; sm++)
                {
                    if (!byMat.TryGetValue(mats[sm], out var list)) byMat[mats[sm]] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = f.sharedMesh, subMeshIndex = sm, transform = owner.worldToLocalMatrix * r.transform.localToWorldMatrix });
                }
                victims.Add(r);
            }
            if (victims.Count <= 1) return;
            var parts = new List<CombineInstance>();
            var materials = new List<Material>();
            foreach (var kv in byMat)
            {
                var sub = new Mesh { indexFormat = IndexFormat.UInt32 };
                sub.CombineMeshes(kv.Value.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
                materials.Add(kv.Key);
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = owner.name + "_merged" };
            mesh.CombineMeshes(parts.ToArray(), false, false);
            mesh.RecalculateBounds();
            SaveCombined(mesh);
            foreach (var p in parts) Object.DestroyImmediate(p.mesh);

            foreach (var r in victims)
            {
                var go = r.gameObject;
                Object.DestroyImmediate(r);
                Object.DestroyImmediate(go.GetComponent<MeshFilter>());
                if (go.transform != owner && go.GetComponents<Component>().Length == 1 && go.transform.childCount == 0) Object.DestroyImmediate(go);
            }
            var holder = owner.GetComponent<MeshFilter>() != null ? new GameObject("Merged").transform : owner;
            if (holder != owner) holder.SetParent(owner, false);
            holder.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            holder.gameObject.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
        }

        /// <summary>Запекти відсікання невидимого (те, що за будинками, не малюється).</summary>
        public static void BakeOcclusion()
        {
            StaticOcclusionCulling.smallestOccluder = 6f;
            StaticOcclusionCulling.smallestHole = 0.3f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            StaticOcclusionCulling.Compute();
        }

        /// <summary>Увімкнути GPU-інстансинг на всіх матеріалах (однакові об'єкти малюються разом).</summary>
        public static void EnableInstancing(string folder)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.enableInstancing) continue;
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
            }
        }
    }
}
