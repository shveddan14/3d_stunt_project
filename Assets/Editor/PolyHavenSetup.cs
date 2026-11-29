using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Готує завантажені з Poly Haven (CC0) ассети: URP-матеріали з картами кольору, рельєфу,
    /// шорсткості й металу, префаби вуличних речей, небо (HDRI) з положенням сонця.
    /// </summary>
    public static class PolyHavenSetup
    {
        public const string Root = "Assets/ThirdParty/PolyHaven";
        const string MatDir = "Assets/ThirdParty/PolyHaven/Materials";
        const string PrefabDir = "Assets/Prefabs/Props";
        const string SkyFile = Root + "/Sky/kloofendal_48d_partly_cloudy_puresky_2k.hdr";
        const string SkyCubeFile = Root + "/Sky/kloofendal_48d_partly_cloudy_puresky_2k_cube.hdr";

        // ------------------------------------------------------------ Поверхні (2K)

        /// <summary>Матеріал поверхні з текстур Poly Haven (diff, nor_gl, rough, ao).</summary>
        public static Material Surface(string id, float smoothnessScale = 1f)
        {
            string dir = $"{Root}/Textures/{id}";
            var diff = FindTex(dir, $"{id}_diff");
            var nor = FindTex(dir, $"{id}_nor_gl");
            var rough = FindTex(dir, $"{id}_rough");
            var ao = FindTex(dir, $"{id}_ao");
            var m = LoadOrCreate($"{MatDir}/{id}.mat");
            Fill(m, diff, nor, rough, null, ao, smoothnessScale);
            return m;
        }

        // ------------------------------------------------------------ Моделі

        /// <summary>Матеріали всіх моделей з їхніх текстур і заміна ними матеріалів у FBX.</summary>
        public static void SetupModels()
        {
            EnsureFolder(MatDir);
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { $"{Root}/Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string dir = Path.GetDirectoryName(path).Replace('\\', '/') + "/textures";
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                var names = new HashSet<string>();
                foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true))
                    foreach (var sm in r.sharedMaterials)
                        if (sm != null) names.Add(sm.name);
                // Уже перепризначені — беремо імена з карти перепризначень.
                foreach (var kv in importer.GetExternalObjectMap())
                    if (kv.Key.type == typeof(Material)) names.Add(kv.Key.name);

                foreach (var name in names)
                {
                    var m = LoadOrCreate($"{MatDir}/{name}.mat");
                    var diff = FindTex(dir, $"{name}_diff");
                    if (name.EndsWith("_glass"))
                    {
                        MakeGlass(m);
                    }
                    else if (name.EndsWith("_bulb"))
                    {
                        Fill(m, null, null, null, null, null, 1f);
                        m.SetColor("_BaseColor", new Color(1f, 0.92f, 0.75f));
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.6f) * 2f);
                    }
                    else
                    {
                        Fill(m, diff, FindTex(dir, $"{name}_nor_gl"), FindTex(dir, $"{name}_rough"), FindTex(dir, $"{name}_metal"), null, 1f);
                    }
                    EditorUtility.SetDirty(m);
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), m);
                }
                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Префаби з кітів: лише потрібні частини, вісь — внизу по центру.</summary>
        public static void BuildPrefabs()
        {
            EnsureFolder(PrefabDir);
            // cull — частка висоти екрана, нижче якої предмет не малюється (далеко = не видно, а трикутників тисячі).
            MakePrefab("Hydrant", "fire_hydrant", t => !t.name.Contains("aged"), new Vector3(-0.30f, 0f, 0f), box: true, cull: 0.035f);
            MakePrefab("RoadBarrier", "concrete_road_barrier_02", t => true, Vector3.zero, box: true, cull: 0.02f, lodChain: true);
            MakePrefab("Bench", "modular_street_seating",
                t => !t.name.StartsWith("connector") && t.name != "seat_bench" && t.name != "suspended_support_02" && t.name != "arm_rest_02",
                new Vector3(-1.16f, 0f, 0f), box: true, cull: 0.05f);
            MakePrefab("UtilityBox", "utility_box_01", t => true, Vector3.zero, box: true, cull: 0.04f);
            MakePrefab("Manhole", "water_manhole_cover", t => true, Vector3.zero, box: false, cull: 0.04f, shadows: false);
            MakePrefab("LampHead", "street_lamp_02", t => true, Vector3.zero, box: false, cull: 0.012f, proxyBelow: 0.06f);
        }

        public static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");

        static void MakePrefab(string name, string model, System.Func<Transform, bool> keep, Vector3 offset, bool box,
            float cull = 0.03f, bool lodChain = false, float proxyBelow = 0f, bool shadows = true)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/{model}/{model}_1k.fbx");
            if (src == null) return;
            var root = new GameObject(name);
            var inst = (GameObject)Object.Instantiate(src, root.transform);
            inst.name = model;
            inst.transform.localPosition = offset;
            foreach (var t in inst.GetComponentsInChildren<Transform>(true).Where(t => t != inst.transform && t.parent == inst.transform).ToArray())
                if (!keep(t)) Object.DestroyImmediate(t.gameObject);
            if (box)
            {
                var b = new Bounds(root.transform.position, Vector3.zero);
                bool any = false;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                var c = root.AddComponent<BoxCollider>();
                c.center = b.center - root.transform.position;
                c.size = b.size;
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;

            // Рівні деталізації: зблизька — повна модель, далі — спрощена або нічого.
            var lod = root.AddComponent<LODGroup>();
            var all = root.GetComponentsInChildren<Renderer>();
            if (lodChain)
            {
                // У моделі вже є LOD0..LOD4.
                var levels = new List<LOD>();
                float[] h = { 0.25f, 0.12f, 0.06f, 0.035f, cull };
                for (int i = 0; i < 5; i++)
                {
                    var rs = all.Where(r => r.name.EndsWith("LOD" + i)).ToArray();
                    if (rs.Length > 0) levels.Add(new LOD(h[i], rs));
                }
                lod.SetLODs(levels.ToArray());
            }
            else if (proxyBelow > 0f)
            {
                // Далеко — простий брусок з тим самим матеріалом.
                var b = all[0].bounds;
                foreach (var r in all) b.Encapsulate(r.bounds);
                var proxy = GameObject.CreatePrimitive(PrimitiveType.Cube);
                proxy.name = "Proxy";
                Object.DestroyImmediate(proxy.GetComponent<Collider>());
                proxy.transform.SetParent(root.transform, false);
                proxy.transform.position = b.center;
                proxy.transform.localScale = new Vector3(b.size.x * 0.4f, b.size.y * 0.5f, b.size.z * 0.8f);
                var pr = proxy.GetComponent<Renderer>();
                pr.sharedMaterial = all[0].sharedMaterial;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lod.SetLODs(new[] { new LOD(proxyBelow, all), new LOD(cull, new[] { pr }) });
            }
            else lod.SetLODs(new[] { new LOD(cull, all) });
            lod.RecalculateBounds();

            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(root);
        }

        // ------------------------------------------------------------ Небо

        /// <summary>
        /// HDRI-небо: панорама як скайбокс, сонце світить звідти, де воно на фото,
        /// а підсвітка тіней і відблиски беруться з кольорів неба.
        /// </summary>
        public static Material SetupSky(Light sun, out Color skyAmbient, out Color horizonAmbient)
        {
            skyAmbient = new Color(0.5f, 0.58f, 0.72f);
            horizonAmbient = new Color(0.55f, 0.55f, 0.55f);

            // 1) Читаємо панораму, щоб знайти сонце і середні кольори.
            var imp = (TextureImporter)AssetImporter.GetAtPath(SkyFile);
            if (imp == null) return null;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.isReadable = true;
            imp.mipmapEnabled = false;
            imp.wrapModeU = TextureWrapMode.Repeat;
            imp.wrapModeV = TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyFile);

            var px = tex.GetPixels();
            int w = tex.width, h = tex.height, best = 0;
            float bestL = 0f;
            Color up = Color.black, mid = Color.black;
            int nUp = 0, nMid = 0;
            for (int k = 0; k < px.Length; k++)
            {
                var c = px[k];
                float l = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
                if (l > bestL) { bestL = l; best = k; }
                int y = k / w;
                float v = (y + 0.5f) / h;
                if (l > 5f) continue; // сонце не рахуємо в середнє
                if (v > 0.75f) { up += c; nUp++; }
                else if (v > 0.5f && v < 0.6f) { mid += c; nMid++; }
            }
            if (nUp > 0) skyAmbient = (up / nUp);
            if (nMid > 0) horizonAmbient = (mid / nMid);

            // Пiксель → напрямок (як у шейдері Skybox/Panoramic).
            float u = (best % w + 0.5f) / w, vv = (best / w + 0.5f) / h;
            float lon = (0.5f - u) * 2f * Mathf.PI, lat = (1f - vv) * Mathf.PI;
            var dir = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.LookRotation(-dir.normalized, Vector3.up);
                Debug.Log($"[Stunt] Сонце з HDRI: напрямок {dir}, висота {90f - lat * Mathf.Rad2Deg:0}°");
            }

            imp.isReadable = false;
            imp.SaveAndReimport();
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyFile);

            var sky = LoadOrCreate($"{MatDir}/HDRISky.mat");
            sky.shader = Shader.Find("Skybox/Panoramic");
            sky.SetTexture("_MainTex", tex);
            sky.SetFloat("_Mapping", 1f);      // широта-довгота
            sky.SetFloat("_ImageType", 0f);    // 360°
            sky.SetFloat("_Exposure", 1f);
            sky.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(sky);

            // 2) Копія у вигляді кубмапи — для відблисків на фарбі машин, склі й металі.
            if (!File.Exists(SkyCubeFile)) AssetDatabase.CopyAsset(SkyFile, SkyCubeFile);
            var cimp = (TextureImporter)AssetImporter.GetAtPath(SkyCubeFile);
            cimp.textureShape = TextureImporterShape.TextureCube;
            cimp.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            cimp.mipmapEnabled = true;
            cimp.isReadable = false;
            cimp.maxTextureSize = 512;
            var st = new TextureImporterSettings();
            cimp.ReadTextureSettings(st);
            st.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            cimp.SetTextureSettings(st);
            cimp.SaveAndReimport();
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(SkyCubeFile);
            if (cube != null)
            {
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = cube;
                RenderSettings.reflectionIntensity = 1f;
            }
            return sky;
        }

        // ------------------------------------------------------------ Допоміжне

        static void MakeGlass(Material m)
        {
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetFloat("_Surface", 1f); // прозорий
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.9f, 0.92f, 0.95f, 0.25f));
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Metallic", 0f);
        }

        /// <summary>Заповнює URP Lit: колір, рельєф, метал+гладкість (запаковані з rough/metal), тіні в щілинах.</summary>
        static void Fill(Material m, Texture2D diff, Texture2D nor, Texture2D rough, Texture2D metal, Texture2D ao, float smoothScale)
        {
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", diff);
            m.mainTexture = diff;
            if (nor != null)
            {
                MarkNormal(nor);
                m.SetTexture("_BumpMap", nor);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            else m.DisableKeyword("_NORMALMAP");

            var mask = rough != null || metal != null ? PackMask(rough, metal) : null;
            if (mask != null)
            {
                m.SetTexture("_MetallicGlossMap", mask);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", smoothScale);
                m.SetFloat("_Metallic", 1f);
            }
            else
            {
                m.SetFloat("_Smoothness", 0.3f);
                m.SetFloat("_Metallic", 0f);
            }
            if (ao != null)
            {
                MarkLinear(ao);
                m.SetTexture("_OcclusionMap", ao);
                m.SetFloat("_OcclusionStrength", 1f);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            EditorUtility.SetDirty(m);
        }

        /// <summary>Маска URP: R = метал, A = гладкість (1 − шорсткість). Зберігається поруч як PNG.</summary>
        static Texture2D PackMask(Texture2D rough, Texture2D metal)
        {
            var src = rough != null ? rough : metal;
            string srcPath = AssetDatabase.GetAssetPath(src);
            string outPath = Path.Combine(Path.GetDirectoryName(srcPath), Path.GetFileNameWithoutExtension(srcPath)
                .Replace("_rough", "").Replace("_metal", "") + "_mask.png").Replace('\\', '/');
            if (!File.Exists(outPath))
            {
                var r = ReadPixels(rough, out int w, out int h);
                var mt = ReadPixels(metal, out int w2, out int h2);
                if (r == null) { w = w2; h = h2; }
                var o = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                var outPx = new Color[w * h];
                for (int k = 0; k < outPx.Length; k++)
                {
                    float rough01 = r != null ? Mathf.Clamp01(r[k].g) : 0.6f;
                    float metal01 = mt != null && mt.Length == outPx.Length ? Mathf.Clamp01(mt[k].g) : 0f;
                    outPx[k] = new Color(metal01, 0f, 0f, 1f - rough01);
                }
                o.SetPixels(outPx);
                File.WriteAllBytes(outPath, o.EncodeToPNG());
                Object.DestroyImmediate(o);
                AssetDatabase.ImportAsset(outPath);
                var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
                imp.sRGBTexture = false;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static Color[] ReadPixels(Texture2D t, out int w, out int h)
        {
            w = h = 0;
            if (t == null) return null;
            string p = AssetDatabase.GetAssetPath(t);
            var imp = (TextureImporter)AssetImporter.GetAtPath(p);
            bool was = imp.isReadable;
            var oldCompression = imp.textureCompression;
            imp.isReadable = true;
            imp.sRGBTexture = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            var px = t.GetPixels();
            w = t.width;
            h = t.height;
            imp.isReadable = was;
            imp.textureCompression = oldCompression;
            imp.SaveAndReimport();
            return px;
        }

        static void MarkNormal(Texture2D t)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
            if (imp == null || imp.textureType == TextureImporterType.NormalMap) return;
            imp.textureType = TextureImporterType.NormalMap;
            imp.SaveAndReimport();
        }

        static void MarkLinear(Texture2D t)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
            if (imp == null || !imp.sRGBTexture) return;
            imp.sRGBTexture = false;
            imp.SaveAndReimport();
        }

        static Texture2D FindTex(string dir, string prefix)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (var f in Directory.GetFiles(dir))
            {
                if (f.EndsWith(".meta")) continue;
                string n = Path.GetFileNameWithoutExtension(f);
                if (n.StartsWith(prefix + "_") && !n.EndsWith("_mask"))
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(f.Replace('\\', '/'));
            }
            return null;
        }

        static Material LoadOrCreate(string path)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
