using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Графіка для PrototypeSceneBuilder: якість рендеру (згладжування, тіні), небо і сонце,
    /// постобробка (тонмапінг, bloom, кольори, віньєтка) і текстури поверхонь, згенеровані кодом
    /// (асфальт, тротуарна плитка, трава — з картами рельєфу).
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const string PostProfilePath = "Assets/Settings/StuntPost.asset";

        // ------------------------------------------------------------ Рендер

        /// <summary>Згладжування 4×, тіні далі й чіткіше, сильніше затінення в кутах (SSAO).</summary>
        static void SetupRenderQuality()
        {
            var rp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (rp == null) return;
            rp.msaaSampleCount = 4;
            rp.shadowDistance = 90f;
            rp.shadowCascadeCount = 4;
            var so = new SerializedObject(rp);
            Set(so, "m_MainLightShadowmapResolution", 4096);
            Set(so, "m_SoftShadowsSupported", true);
            Set(so, "m_SoftShadowQuality", 3);
            Set(so, "m_Cascade4Split", new Vector3(0.05f, 0.15f, 0.4f));
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);

            // SSAO на рендерері: трохи сильніше, щоб предмети «сиділи» на землі.
            foreach (var path in new[] { "Assets/Settings/PC_Renderer.asset" })
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (obj == null || obj.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                    var sso = new SerializedObject(obj);
                    Set(sso, "m_Settings.Intensity", 0.9f);
                    Set(sso, "m_Settings.Radius", 0.45f);
                    sso.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(obj);
                }
        }

        static void Set(SerializedObject so, string prop, object value)
        {
            var p = so.FindProperty(prop);
            if (p == null) return;
            switch (value)
            {
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case float f: p.floatValue = f; break;
                case Vector3 v: p.vector3Value = v; break;
            }
        }

        // ------------------------------------------------------------ Небо, сонце, туман

        /// <summary>Пізнє пообіддя: тепле низьке сонце, довгі тіні, блакитне небо з серпанком.</summary>
        static void SetupSkyAndSun()
        {
            var light = Object.FindFirstObjectByType<Light>();
            if (light != null)
            {
                light.transform.rotation = Quaternion.Euler(32f, -38f, 0f);
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.85f;
                light.intensity = 2.1f;
                light.color = new Color(1f, 0.9f, 0.76f);
                RenderSettings.sun = light;
            }

            // Справжнє небо з фото (HDRI): сонце ставимо туди, де воно на панорамі.
            var hdri = PolyHavenSetup.SetupSky(light, out Color skyAmb, out Color horAmb);
            if (hdri != null)
            {
                RenderSettings.skybox = hdri;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = skyAmb * 0.9f;
                RenderSettings.ambientEquatorColor = horAmb * 0.8f;
                RenderSettings.ambientGroundColor = new Color(0.25f, 0.23f, 0.2f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = 0.0016f;
                RenderSettings.fogColor = horAmb;
                return;
            }

            var sky = Mat("Sky", Color.white, 0f);
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                sky.shader = skyShader;
                sky.SetFloat("_SunDisk", 2f);
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_SunSizeConvergence", 6f);
                sky.SetFloat("_AtmosphereThickness", 1.15f);
                sky.SetColor("_SkyTint", new Color(0.46f, 0.53f, 0.66f));
                sky.SetColor("_GroundColor", new Color(0.42f, 0.4f, 0.38f));
                sky.SetFloat("_Exposure", 1.2f);
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
            }

            // Підсвітка тіней з трьох сторін: небо зверху, світлий горизонт, тепла земля знизу.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.6f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.53f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.27f, 0.24f, 0.2f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0019f;
            RenderSettings.fogColor = new Color(0.74f, 0.76f, 0.8f);
        }

        // ------------------------------------------------------------ Постобробка

        static void SetupPostProcessing(Camera cam)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostProfilePath);
            }
            foreach (var c in profile.components.ToArray())
            {
                profile.Remove(c.GetType());
                Object.DestroyImmediate(c, true);
            }

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.65f);

            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.35f);
            color.contrast.Override(14f);
            color.saturation.Override(12f);

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(6f);

            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.96f, 0.98f, 1.06f, 0f)); // тіні трохи сині

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);

            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);

            var go = new GameObject("PostProcessing");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.renderShadows = true;
            }
        }

        // ------------------------------------------------------------ Текстури поверхонь

        /// <summary>Накладає на матеріал згенеровану текстуру і карту рельєфу.</summary>
        static void Texturize(Material m, string name, System.Func<int, int, float[]> height, System.Func<int, int, float, Color> albedo,
            float bump, int size = 512)
        {
            string albedoPath = $"{TexturesDir}/{name}.png", normalPath = $"{TexturesDir}/{name}_N.png";
            if (!File.Exists(albedoPath) || !File.Exists(normalPath))
            {
                float[] h = height(size, size);
                var a = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var n = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hc = h[y * size + x];
                    a.SetPixel(x, y, albedo(x, y, hc));
                    float hx = h[y * size + (x + 1) % size] - h[y * size + (x + size - 1) % size];
                    float hy = h[((y + 1) % size) * size + x] - h[((y + size - 1) % size) * size + x];
                    var nv = new Vector3(-hx * bump, -hy * bump, 1f).normalized;
                    n.SetPixel(x, y, new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f));
                }
                File.WriteAllBytes(albedoPath, a.EncodeToPNG());
                File.WriteAllBytes(normalPath, n.EncodeToPNG());
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(n);
                AssetDatabase.ImportAsset(albedoPath);
                AssetDatabase.ImportAsset(normalPath);
                foreach (var (path, normal) in new[] { (albedoPath, false), (normalPath, true) })
                {
                    var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                    imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    imp.wrapMode = TextureWrapMode.Repeat;
                    imp.anisoLevel = 8;
                    imp.mipmapEnabled = true;
                    imp.SaveAndReimport();
                }
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            m.SetTexture("_BumpMap", nrm);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetColor("_BaseColor", Color.white);
            m.color = Color.white;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Асфальт, тротуарна плитка і трава — з текстурами.</summary>
        static void TexturizeSurfaces(Material asphaltMat, Material sidewalkMat, Material grassMat)
        {
            EnsureFolder(TexturesDir);

            if (asphaltMat != null)
            {
            // Асфальт: дрібна крихта (світлі й темні камінці), плями, ледь помітні тріщини.
            Texturize(asphaltMat, "Asphalt", (w, h) =>
            {
                var r = new System.Random(11);
                var a = Fbm(w, 8, 5, 0.55f, 1);
                var grain = Fbm(w, 128, 2, 0.5f, 2);
                var hh = new float[w * h];
                for (int k = 0; k < hh.Length; k++)
                {
                    float stone = r.NextDouble() < 0.06 ? (float)r.NextDouble() : 0f;
                    hh[k] = grain[k] * 0.6f + stone * 0.5f + a[k] * 0.2f;
                }
                return hh;
            }, (x, y, hc) =>
            {
                float v = 0.17f + hc * 0.08f;
                return new Color(v, v, v * 1.03f);
            }, 1.4f);
            }

            if (sidewalkMat != null)
            {
            // Тротуар: бетонні плити 1.5 × 1.5 м (текстура = 2 × 2 плити), шви між ними.
            Texturize(sidewalkMat, "Sidewalk", (w, h) =>
            {
                var n = Fbm(w, 32, 4, 0.5f, 3);
                var hh = new float[w * h];
                int slab = w / 2;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int dx = Mathf.Min(x % slab, slab - x % slab), dy = Mathf.Min(y % slab, slab - y % slab);
                    float seam = Mathf.Clamp01(Mathf.Min(dx, dy) / 3f);
                    hh[y * w + x] = seam * (0.85f + n[y * w + x] * 0.15f);
                }
                return hh;
            }, (x, y, hc) =>
            {
                int slab = 256;
                float tint = ((x / slab + 2 * (y / slab)) % 3) * 0.02f; // плити трохи різні
                float v = Mathf.Lerp(0.38f, 0.62f + tint, hc);
                return new Color(v, v * 0.99f, v * 0.96f);
            }, 4f);
            }

            // Трава: плями світлої і темної зелені, дрібні травинки.
            Texturize(grassMat, "Grass", (w, h) =>
            {
                var big = Fbm(w, 6, 4, 0.55f, 4);
                var fine = Fbm(w, 128, 2, 0.6f, 5);
                var hh = new float[w * h];
                for (int k = 0; k < hh.Length; k++) hh[k] = big[k] * 0.5f + fine[k] * 0.5f;
                return hh;
            }, (x, y, hc) => new Color(0.14f + hc * 0.13f, 0.21f + hc * 0.15f, 0.08f + hc * 0.06f), 2.5f);
        }

        /// <summary>Безшовний фрактальний шум 0..1 (size × size), найгрубіша сітка — cells клітинок.</summary>
        static float[] Fbm(int size, int cells, int octaves, float gain, int seed)
        {
            var result = new float[size * size];
            float amp = 1f, total = 0f;
            for (int o = 0; o < octaves; o++)
            {
                int c = Mathf.Min(size, cells << o);
                var lattice = new float[c * c];
                var r = new System.Random(seed * 977 + o * 131);
                for (int k = 0; k < lattice.Length; k++) lattice[k] = (float)r.NextDouble();
                float step = (float)c / size;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fx = x * step, fy = y * step;
                    int x0 = (int)fx, y0 = (int)fy;
                    float tx = fx - x0, ty = fy - y0;
                    tx = tx * tx * (3f - 2f * tx);
                    ty = ty * ty * (3f - 2f * ty);
                    int x1 = (x0 + 1) % c, y1 = (y0 + 1) % c;
                    x0 %= c;
                    y0 %= c;
                    float v = Mathf.Lerp(Mathf.Lerp(lattice[y0 * c + x0], lattice[y0 * c + x1], tx),
                                         Mathf.Lerp(lattice[y1 * c + x0], lattice[y1 * c + x1], tx), ty);
                    result[y * size + x] += v * amp;
                }
                total += amp;
                amp *= gain;
            }
            for (int k = 0; k < result.Length; k++) result[k] /= total;
            return result;
        }

        static void Tile(GameObject go, float meters)
        {
            var t = go.AddComponent<SurfaceTiling>();
            t.tileSize = meters;
        }
    }
}
