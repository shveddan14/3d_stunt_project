using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Старе місто: суцільні вулиці з будинків кінця XIX — початку XX ст. — штукатурка теплих кольорів,
    /// карнизи, вікна з глибокими укосами, балкони з ґратками, вітрини зі світними вивісками внизу, скатні дахи
    /// з димарями, кутові будинки з башточками. Подекуди — скляна вежа у дворі кварталу, у місті — дзвіниця.
    /// Усе будується кодом у кілька сіток на квартал (потім SceneOptimizer їх зливає).
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        /// <summary>
        /// Швидкий перегляд: нова незбережена сцена з маленьким містом 3 × 3 квартали, небом, постобробкою й днем-ніччю.
        /// Основну сцену не чіпає (її потім треба відкрити знову).
        /// </summary>
        public static void PreviewCity(int seed)
        {
            EnsureFolder(MaterialsDir);
            CreateMaterials();
            asphalt = PolyHavenSetup.Surface("asphalt_02", 0.9f);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            nightLampPoints.Clear();
            cityAssetsReady = false;
            stuccos = null;
            SetupSkyAndSun();
            BuildCity(new CityConfig { name = "Preview", origin = Vector3.zero, nx = 6, nz = 6, seed = seed, cars = 24, pedsPerBlock = 3, curveAmp = 13f, hillAmp = 8f });
            var cam = Camera.main;
            cam.transform.SetPositionAndRotation(new Vector3(72f + 1.2f, 1.7f, 14f), Quaternion.Euler(4f, 0f, 0f));
            cam.farClipPlane = 600f;
            cam.fieldOfView = 62f;
            SetupPostProcessing(cam);
            BuildDayNight(null);
        }

        /// <summary>Незбережена сцена для огляду моделей: машини, пішоходи, піший вершник (спиною) і електробайк з вершником.</summary>
        public static void PreviewModels()
        {
            EnsureFolder(MaterialsDir);
            CreateMaterials();
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            SetupSkyAndSun();
            CreateCityMaterials();
            EnsureCarMeshes();
            personVariants = null;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 10f;
            ground.GetComponent<Renderer>().sharedMaterial = asphalt;
            var rng = new System.Random(5);
            for (int k = 0; k < 4; k++)
            {
                var car = new GameObject("Car" + k).transform;
                car.position = new Vector3(-7f + k * 2.6f, 0f, 9f);
                car.rotation = Quaternion.Euler(0f, k % 2 == 0 ? 150f : -30f, 0f);
                BuildCarModel(car, k == 3, carPaints[new[] { 0, 1, 4, 3 }[k]], out _, out _);
            }
            EnsurePersonVariants();
            for (int v = 0; v < personVariants.Length; v++)
            {
                var go = new GameObject("Person" + v);
                go.transform.position = new Vector3(-5f + v * 1.1f, 0f, 3f);
                go.transform.rotation = Quaternion.Euler(0f, 180f + (v % 2 == 0 ? 20f : -20f), 0f);
                var pv = personVariants[v];
                for (int i = 0; i < 5; i++)
                {
                    var t = i == 0 ? go.transform : Empty(PersonPartNames[i], go.transform, pv.pivots[i]);
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh = pv.meshes[i];
                    var mats = (Material[])pv.mats[i].Clone();
                    for (int m = 0; m < mats.Length; m++)
                        if (mats[m] == shirts[0]) mats[m] = shirts[v % shirts.Length];
                        else if (mats[m] == trousers[0]) mats[m] = trousers[v % trousers.Length];
                    t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mats;
                }
            }
            var walker = new GameObject("Walker").transform;
            walker.position = new Vector3(2.5f, 0f, 3f);
            walker.rotation = Quaternion.Euler(0f, 20f, 0f);
            BuildPerson(walker, jacket, pants, gloveMat, bikeDark, sneakerMat, false, false, Outfit.Hoodie, print: true);
            var profile = AssetDatabase.LoadAssetAtPath<VehicleProfile>($"{VehiclesDir}/ElectroBike.asset");
            var pivot = new GameObject("BikePivot").transform;
            pivot.position = new Vector3(4.5f, profile.wheelRadius, 4f);
            pivot.rotation = Quaternion.Euler(0f, 60f, 0f);
            BuildMotoModel("ElectroBikeModel", pivot, profile, bikeBody, new MotoStyle { fork = forkBlack, frame = bikeBody, caliper = bikeDark, stealth = true });
            var cam = Camera.main;
            cam.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, -2.5f), Quaternion.Euler(8f, 0f, 0f));
            cam.fieldOfView = 55f;
            SetupPostProcessing(cam);
        }

        // ================================================================ Сітка-накопичувач

        /// <summary>Збирає квадрати/коробки в сітки (по одній на матеріал). UV стін — у метрах, як на справжньому фасаді.</summary>
        class Geom
        {
            class Part
            {
                public readonly List<Vector3> v = new List<Vector3>();
                public readonly List<Vector3> n = new List<Vector3>();
                public readonly List<Vector2> uv = new List<Vector2>();
                public readonly List<int> t = new List<int>();
            }

            readonly Dictionary<Material, Part> parts = new Dictionary<Material, Part>();
            readonly List<Material> order = new List<Material>();
            public float tile = 2.5f;

            Part P(Material m)
            {
                if (!parts.TryGetValue(m, out var p)) { parts[m] = p = new Part(); order.Add(m); }
                return p;
            }

            /// <summary>Чотирикутник o, o+U, o+U+V, o+V, лицем у бік outward. uv — для кутів у цьому ж порядку.</summary>
            public void Quad(Material m, Vector3 o, Vector3 U, Vector3 V, Vector3 outward, Vector2[] uv = null)
            {
                if (m == null || U.sqrMagnitude < 1e-6f || V.sqrMagnitude < 1e-6f) return;
                var p = P(m);
                Vector3 nrm = Vector3.Cross(V, U).normalized;
                bool flip = Vector3.Dot(nrm, outward) < 0f;
                if (flip) nrm = -nrm;
                int s = p.v.Count;
                Vector3 a = o, b = o + U, c = o + U + V, d = o + V;
                p.v.Add(a); p.v.Add(b); p.v.Add(c); p.v.Add(d);
                for (int k = 0; k < 4; k++) p.n.Add(nrm);
                if (uv != null) p.uv.AddRange(uv);
                else
                {
                    Vector3 ua, va;
                    if (Mathf.Abs(nrm.y) > 0.7f) { ua = Vector3.right; va = Vector3.forward; }
                    else { ua = Vector3.Cross(nrm, Vector3.up).normalized; va = Vector3.up; }
                    foreach (var q in new[] { a, b, c, d }) p.uv.Add(new Vector2(Vector3.Dot(q, ua), Vector3.Dot(q, va)) / tile);
                }
                if (!flip) p.t.AddRange(new[] { s, s + 3, s + 2, s, s + 2, s + 1 });
                else p.t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }

            /// <summary>Чотирикутник за кутами a, b, c, d (по колу).</summary>
            public void QuadPts(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                if (m == null) return;
                Tri(m, a, b, c, outward);
                Tri(m, a, c, d, outward);
            }

            public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                if (m == null) return;
                var p = P(m);
                Vector3 nrm = Vector3.Cross(b - a, c - a);
                if (nrm.sqrMagnitude < 1e-8f) return;
                nrm.Normalize();
                if (Vector3.Dot(nrm, outward) < 0f) { (b, c) = (c, b); nrm = -nrm; }
                int s = p.v.Count;
                Vector3 ua, va;
                if (Mathf.Abs(nrm.y) > 0.7f) { ua = Vector3.right; va = Vector3.forward; }
                else { ua = Vector3.Cross(nrm, Vector3.up).normalized; va = Vector3.up; }
                foreach (var q in new[] { a, b, c })
                {
                    p.v.Add(q);
                    p.n.Add(nrm);
                    p.uv.Add(new Vector2(Vector3.Dot(q, ua), Vector3.Dot(q, va)) / tile);
                }
                p.t.AddRange(new[] { s, s + 1, s + 2 });
            }

            /// <summary>Коробка: центр і півосі. skip — грані, яких не видно (біт 0..5: +x −x +y −y +z −z по півосях).</summary>
            public void Box(Material m, Vector3 c, Vector3 hx, Vector3 hy, Vector3 hz, int skip = 0)
            {
                if ((skip & 1) == 0) Quad(m, c + hx - hy - hz, hz * 2f, hy * 2f, hx);
                if ((skip & 2) == 0) Quad(m, c - hx - hy - hz, hz * 2f, hy * 2f, -hx);
                if ((skip & 4) == 0) Quad(m, c + hy - hx - hz, hx * 2f, hz * 2f, hy);
                if ((skip & 8) == 0) Quad(m, c - hy - hx - hz, hx * 2f, hz * 2f, -hy);
                if ((skip & 16) == 0) Quad(m, c + hz - hx - hy, hx * 2f, hy * 2f, hz);
                if ((skip & 32) == 0) Quad(m, c - hz - hx - hy, hx * 2f, hy * 2f, -hz);
            }

            /// <summary>Додати готову сітку (купол, циліндр) з перетворенням.</summary>
            public void AddMesh(Material m, Mesh mesh, Matrix4x4 tr)
            {
                if (m == null || mesh == null) return;
                var p = P(m);
                int s = p.v.Count;
                var verts = mesh.vertices;
                var norms = mesh.normals;
                var uvs = mesh.uv;
                for (int k = 0; k < verts.Length; k++)
                {
                    p.v.Add(tr.MultiplyPoint3x4(verts[k]));
                    p.n.Add(norms.Length == verts.Length ? tr.MultiplyVector(norms[k]).normalized : Vector3.up);
                    p.uv.Add(uvs.Length == verts.Length ? uvs[k] : Vector2.zero);
                }
                foreach (int i in mesh.triangles) p.t.Add(s + i);
                Object.DestroyImmediate(mesh);
            }

            /// <summary>По об'єкту на матеріал (один матеріал — щоб оптимізатор міг злити з іншими).</summary>
            public void Emit(Transform parent, string name, bool isStatic = true)
            {
                foreach (var m in order)
                {
                    var p = parts[m];
                    if (p.t.Count == 0) continue;
                    var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = $"{name}_{m.name}" };
                    mesh.SetVertices(p.v);
                    mesh.SetNormals(p.n);
                    mesh.SetUVs(0, p.uv);
                    mesh.SetTriangles(p.t, 0);
                    mesh.RecalculateBounds();
                    mesh.RecalculateTangents();
                    var go = new GameObject($"{name}_{m.name}");
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = m;
                    go.isStatic = isStatic;
                }
                parts.Clear();
                order.Clear();
            }
        }

        // ================================================================ Матеріали

        static Material[] stuccos;
        static Material trimMat, shopFrameMat, signBoardMat, roofTinMat, railingMat, railMetalMat, windowDark, windowLit,
            shopWindowMat, towerPanelMat, towerGlass, towerGlassLit, belfryDark, copperMat, goldMat, wireMat, plateTextMat, autumnLeaves;
        static Material[] signMats, farFacades;
        static Font signFont;

        static readonly string[] ShopNames =
        {
            "КАВА", "АПТЕКА", "ПЕКАРНЯ", "КВІТИ", "ОДЯГ", "ВЗУТТЯ", "КНИГАРНЯ", "ОПТИКА", "ПІЦА", "БАНК", "МАРКЕТ",
            "ЕЛЕКТРОНІКА", "ЮВЕЛІР", "СУШІ", "БАРБЕРШОП", "ВЕЛОСИПЕДИ", "ГОДИННИКИ", "ПОДАРУНКИ", "ЦУКЕРНЯ", "ХЛІБ",
            "КАФЕ", "РЕСТОРАН", "ТЕЛЕФОНИ", "ІГРАШКИ", "СПОРТ", "МОТО", "ПРОДУКТИ", "ДИТЯЧИЙ СВІТ", "КОСМЕТИКА",
            "COFFEE", "BURGER", "PIZZA", "BAR", "STORE", "FASHION", "GELATO", "BAKERY", "SHOES",
        };
        const string PlateLetters = "ABCEHIKMOPTX";
        static readonly string[] PlateRegions = { "AT", "AA", "BC", "KA", "AX", "BH", "AI", "BO", "AE", "CE" };

        static void EnsureClassicAssets()
        {
            if (stuccos != null && stuccos.Length > 0 && stuccos[0] != null && signFont != null) return;
            EnsureFolder(TexturesDir);
            var plaster = PolyHavenSetup.Surface("grey_plaster");
            var pBase = plaster.GetTexture("_BaseMap");
            var pBump = plaster.GetTexture("_BumpMap");

            Material Plaster(string name, Color c, float smooth = 0.12f)
            {
                var m = Mat(name, c, smooth);
                m.SetTexture("_BaseMap", pBase);
                m.mainTexture = pBase;
                if (pBump != null)
                {
                    m.SetTexture("_BumpMap", pBump);
                    m.SetFloat("_BumpScale", 0.6f);
                    m.EnableKeyword("_NORMALMAP");
                }
                EditorUtility.SetDirty(m);
                return m;
            }

            var palette = new[]
            {
                new Color(1f, 0.9f, 0.72f), new Color(1f, 0.86f, 0.6f), new Color(0.92f, 0.9f, 0.86f), new Color(1f, 0.8f, 0.7f),
                new Color(1f, 0.97f, 0.92f), new Color(0.95f, 0.75f, 0.52f), new Color(0.82f, 0.86f, 0.9f), new Color(0.88f, 0.8f, 0.68f),
                new Color(0.75f, 0.85f, 0.78f), new Color(0.98f, 0.88f, 0.82f),
            };
            stuccos = new Material[palette.Length];
            for (int k = 0; k < palette.Length; k++) stuccos[k] = Plaster($"Stucco{k}", palette[k]);
            trimMat = Plaster("StuccoTrim", new Color(1f, 0.98f, 0.94f), 0.2f);
            // Здалеку: проста коробка, вікна — текстурою (одна клітинка = одне вікно).
            var (cellTex, _) = FacadeTextures();
            farFacades = new Material[palette.Length];
            for (int k = 0; k < palette.Length; k++)
            {
                var m = farFacades[k] = Mat($"StuccoFar{k}", palette[k] * 0.9f, 1f);
                m.SetTexture("_BaseMap", cellTex);
                m.mainTexture = cellTex;
                m.SetFloat("_SmoothnessTextureChannel", 1f);
                m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                EditorUtility.SetDirty(m);
            }

            shopFrameMat = Mat("ShopFrame", new Color(0.05f, 0.05f, 0.055f), 0.6f, 0.6f);
            signBoardMat = Mat("SignBoard", new Color(0.025f, 0.025f, 0.03f), 0.65f, 0.3f);
            roofTinMat = Mat("RoofTin", new Color(0.3f, 0.27f, 0.26f), 0.45f, 0.45f);
            railMetalMat = Mat("RailMetal", new Color(0.04f, 0.04f, 0.045f), 0.45f, 0.6f);
            towerPanelMat = Mat("TowerPanel", new Color(0.3f, 0.32f, 0.35f), 0.7f, 0.5f);
            belfryDark = Mat("BelfryDark", new Color(0.02f, 0.02f, 0.025f), 0.1f);
            copperMat = Mat("DomeCopper", new Color(0.2f, 0.36f, 0.33f), 0.55f, 0.6f);
            goldMat = Mat("Gold", new Color(1f, 0.76f, 0.33f), 0.85f, 1f);
            wireMat = Mat("Wire", new Color(0.04f, 0.04f, 0.04f), 0.3f, 0.5f);

            railingMat = Mat("Railing", Color.white, 0.4f, 0.6f);
            var railTex = GenTexture("Railing", 128, 64, (x, y) =>
            {
                bool bar = y < 5 || y > 58 || x % 16 < 3 || (y > 26 && y < 31);
                // Кільця-орнамент між прутами.
                float cx = (x / 16) * 16 + 8f, cy = 44f, d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                bool ring = d > 3.5f && d < 6f;
                float a = bar || ring ? 1f : 0f;
                return new Color(0.05f, 0.05f, 0.055f, a);
            });
            Cutout(railingMat, railTex, true);

            // Вікно: рама, імпост, кватирка; скло темне з відблиском неба (альфа = гладкість).
            var winTex = GenTexture("ClassicWindow", 128, 256, (x, y) =>
            {
                bool frame = x < 8 || x > 119 || y < 8 || y > 247;
                bool mullion = Mathf.Abs(x - 64) < 3 && y < 180;
                bool transom = Mathf.Abs(y - 180) < 4;
                if (frame || mullion || transom) return new Color(0.92f, 0.9f, 0.86f, 0.35f);
                float g = 0.1f + 0.22f * y / 256f + 0.05f * Mathf.PerlinNoise(x * 0.03f, y * 0.02f);
                return new Color(g * 0.8f, g * 0.9f, g * 1.05f, 0.96f);
            });
            var winLitTex = GenTexture("ClassicWindowLit", 128, 256, (x, y) =>
            {
                bool frame = x < 8 || x > 119 || y < 8 || y > 247 || (Mathf.Abs(x - 64) < 3 && y < 180) || Mathf.Abs(y - 180) < 4;
                if (frame) return Color.black;
                // Тепле світло кімнати, штори по краях, абажур угорі.
                float curtain = Mathf.Clamp01(1f - Mathf.Min(x - 8, 119 - x) / 22f);
                float lamp = Mathf.Exp(-((x - 64) * (x - 64) + (y - 210) * (y - 210)) / 1800f);
                float k = Mathf.Lerp(0.75f, 0.35f, curtain) + lamp * 0.6f - (1f - y / 256f) * 0.25f;
                return new Color(1f * k, 0.78f * k, 0.5f * k, 1f);
            });
            windowDark = GlassMat("WindowDark", winTex, null, Color.black);
            windowLit = GlassMat("WindowLit", winTex, winLitTex, new Color(1f, 0.82f, 0.6f) * 1.4f);

            // Вітрина: великі шибки, всередині — полиці й світло.
            var shopTex = GenTexture("ShopWindow", 128, 128, (x, y) =>
            {
                bool frame = x < 4 || x > 123 || y < 4 || y > 123 || Mathf.Abs(x - 64) < 2;
                if (frame) return new Color(0.05f, 0.05f, 0.06f, 0.6f);
                float g = 0.06f + 0.1f * y / 128f;
                return new Color(g, g * 1.05f, g * 1.15f, 0.97f);
            });
            var shopLitTex = GenTexture("ShopWindowLit", 128, 128, (x, y) =>
            {
                bool frame = x < 4 || x > 123 || y < 4 || y > 123 || Mathf.Abs(x - 64) < 2;
                if (frame) return Color.black;
                float light = 0.55f + 0.45f * y / 128f;
                bool shelf = (y % 26 < 3) && y < 100;
                float goods = Mathf.PerlinNoise(x * 0.25f, (y / 26) * 3.1f);
                float k = shelf ? 0.25f : light * (0.65f + 0.5f * goods);
                if (y < 30) k *= 0.6f + 0.4f * Mathf.PerlinNoise(x * 0.08f, 5f); // прилавок
                return new Color(k, k * 0.88f, k * 0.72f, 1f);
            });
            shopWindowMat = GlassMat("ShopWindow", shopTex, shopLitTex, new Color(1f, 0.86f, 0.68f) * 2.2f);

            // Скло веж: вертикальні рами кожні 1.6 м.
            var towerTex = GenTexture("TowerGlass", 64, 64, (x, y) =>
            {
                bool frame = x < 3 || x > 60;
                if (frame) return new Color(0.2f, 0.21f, 0.23f, 0.7f);
                float g = 0.16f + 0.2f * y / 64f;
                return new Color(g * 0.75f, g * 0.9f, g * 1.1f, 0.97f);
            });
            var towerLitTex = GenTexture("TowerGlassLit", 64, 64, (x, y) =>
            {
                bool frame = x < 3 || x > 60;
                if (frame) return Color.black;
                float k = 0.55f + 0.3f * y / 64f;
                return new Color(k * 0.9f, k * 0.95f, k, 1f);
            });
            towerGlass = GlassMat("TowerGlass", towerTex, null, Color.black, 0.15f);
            towerGlassLit = GlassMat("TowerGlassLit", towerTex, towerLitTex, new Color(0.9f, 0.95f, 1f) * 1.1f, 0.15f);

            // Шрифт вивісок і номерів.
            signFont = SignFont();
            var fontTex = signFont != null && signFont.material != null ? signFont.material.mainTexture : null;
            Material Letters(string name, Color glow)
            {
                var m = Mat(name, Color.black, 0.5f);
                m.SetTexture("_BaseMap", fontTex);
                m.mainTexture = fontTex;
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.AlphaTest;
                if (glow.maxColorComponent > 0f)
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    m.SetColor("_EmissionColor", glow);
                }
                EditorUtility.SetDirty(m);
                return m;
            }
            signMats = new[]
            {
                Letters("SignWhite", new Color(1f, 1f, 1f) * 3f),
                Letters("SignWarm", new Color(1f, 0.85f, 0.6f) * 3f),
                Letters("SignGreen", new Color(0.25f, 1f, 0.35f) * 3f),
                Letters("SignRed", new Color(1f, 0.15f, 0.12f) * 3.2f),
                Letters("SignBlue", new Color(0.3f, 0.65f, 1f) * 3.2f),
                Letters("SignAmber", new Color(1f, 0.6f, 0.1f) * 3f),
            };
            plateTextMat = Letters("PlateText", Color.black);
            plateTextMat.SetColor("_BaseColor", new Color(0.04f, 0.04f, 0.08f));

            autumnLeaves = AutumnLeafMaterial();
        }

        static Material GlassMat(string name, Texture2D baseTex, Texture2D emissionTex, Color emission, float metallic = 0f)
        {
            var m = Mat(name, Color.white, 1f, metallic);
            m.SetTexture("_BaseMap", baseTex);
            m.mainTexture = baseTex;
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            if (emissionTex != null)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetTexture("_EmissionMap", emissionTex);
                m.SetColor("_EmissionColor", emission);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Cutout(Material m, Texture2D tex, bool twoSided)
        {
            m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            if (twoSided)
            {
                m.SetFloat("_Cull", 0f);
                m.doubleSidedGI = true;
            }
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Текстура з функції пікселя; зберігається PNG у Assets/Textures (генерується один раз).</summary>
        static Texture2D GenTexture(string name, int w, int h, System.Func<int, int, Color> px)
        {
            string path = $"{TexturesDir}/{name}.png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var cols = new Color[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cols[y * w + x] = px(x, y);
                tex.SetPixels(cols);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.sRGBTexture = true;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.anisoLevel = 4;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Roboto Bold зі статичним набором символів (лише ті, що є на вивісках і номерах).</summary>
        static Font SignFont()
        {
            const string path = "Assets/Fonts/Roboto-Bold.ttf";
            var imp = AssetImporter.GetAtPath(path) as TrueTypeFontImporter;
            if (imp == null) return null;
            var set = new SortedSet<char>(" 0123456789-.«»'" + PlateLetters);
            foreach (var s in ShopNames) foreach (char ch in s) set.Add(ch);
            foreach (char ch in "ГОТЕЛЬ ЦЕНТР") set.Add(ch);
            string chars = string.Concat(set);
            if (imp.fontTextureCase != FontTextureCase.CustomSet || imp.customCharacters != chars || imp.fontSize != 80)
            {
                imp.fontTextureCase = FontTextureCase.CustomSet;
                imp.customCharacters = chars;
                imp.fontSize = 80;
                imp.fontRenderingMode = FontRenderingMode.Smooth;
                imp.characterPadding = 2;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Font>(path);
        }

        /// <summary>Напис з окремих літер (квадрати з атласу шрифту). center — середина рядка, R — праворуч, N — від стіни.</summary>
        static void AddText(Geom g, Material m, string text, Vector3 center, Vector3 R, Vector3 N, float capHeight, float maxWidth)
        {
            if (signFont == null || string.IsNullOrEmpty(text)) return;
            if (!signFont.GetCharacterInfo('Н', out var refCi)) signFont.GetCharacterInfo('H', out refCi);
            float cap = Mathf.Max(1f, refCi.maxY);
            float scale = capHeight / cap;
            float total = 0f;
            foreach (char ch in text)
                if (signFont.GetCharacterInfo(ch, out var ci)) total += ci.advance;
            if (total * scale > maxWidth) scale = maxWidth / total;
            float x = -total * scale * 0.5f;
            float yBase = -cap * scale * 0.5f;
            foreach (char ch in text)
            {
                if (!signFont.GetCharacterInfo(ch, out var ci)) continue;
                if (ci.maxX > ci.minX && ci.maxY > ci.minY)
                {
                    Vector3 o = center + R * (x + ci.minX * scale) + Vector3.up * (yBase + ci.minY * scale) + N * 0.01f;
                    g.Quad(m, o, R * ((ci.maxX - ci.minX) * scale), Vector3.up * ((ci.maxY - ci.minY) * scale), N,
                        new[] { ci.uvBottomLeft, ci.uvBottomRight, ci.uvTopRight, ci.uvTopLeft });
                }
                x += ci.advance * scale;
            }
        }

        static string RandomPlate(System.Random rng)
        {
            char L() => PlateLetters[rng.Next(PlateLetters.Length)];
            return $"{PlateRegions[rng.Next(PlateRegions.Length)]} {rng.Next(10)}{rng.Next(10)}{rng.Next(10)}{rng.Next(10)} {L()}{L()}";
        }

        // ================================================================ Фасад

        class FacadeStyle
        {
            public Material wall;
            public int floors;
            public float groundH = 4.4f, floorH = 3.4f, bayTarget = 3.3f, winFrac = 0.46f, winH = 2.1f, sillY = 0.85f;
            public int trimKind;        // 0 — перемичка, 1 — наличник, 2 — сандрик
            public bool bands;          // карнизики між поверхами
            public int balconyMode;     // 0 — немає, 1 — через вікно, 2 — посередині, 3 — на всю ширину
            public bool[] balconyFloor;
            public float litChance = 0.22f;
            public bool shops;
            public int roof;            // 0 — скатний, 1 — пласкій з парапетом
            public float Height => groundH + floors * floorH;
        }

        static FacadeStyle RandomStyle(System.Random rng, int floors, bool shops)
        {
            float R() => (float)rng.NextDouble();
            var st = new FacadeStyle
            {
                wall = stuccos[rng.Next(stuccos.Length)],
                floors = floors,
                shops = shops,
                groundH = shops ? 4.5f : 3.9f,
                floorH = 3.2f + R() * 0.5f,
                bayTarget = 2.9f + R() * 0.9f,
                winFrac = 0.4f + R() * 0.12f,
                trimKind = rng.Next(3),
                bands = R() < 0.55f,
                balconyMode = rng.Next(4),
                roof = R() < 0.7f ? 0 : 1,
            };
            st.winH = st.floorH * (0.58f + R() * 0.08f);
            st.balconyFloor = new bool[floors];
            int made = 0;
            for (int f = 0; f < floors; f++)
            {
                float p = st.balconyMode == 3 ? 0.3f : f == 0 ? 0.65f : 0.4f;
                if (st.balconyMode != 0 && R() < p && (st.balconyMode != 3 || made < 2)) { st.balconyFloor[f] = true; made++; }
            }
            return st;
        }

        /// <summary>
        /// Вуличний фасад у площині: O — лівий нижній кут (як дивитися з вулиці), R — праворуч, N — на вулицю.
        /// </summary>
        static void BuildFacade(Geom g, Vector3 O, Vector3 R, Vector3 N, float W, FacadeStyle st, System.Random rng)
        {
            Vector3 U = Vector3.up;
            Vector3 P(float x, float y, float z) => O + R * x + U * y + N * z;
            float H = st.Height;

            void Wall(float x0, float x1, float y0, float y1)
            {
                if (x1 - x0 > 0.01f && y1 - y0 > 0.01f) g.Quad(st.wall, P(x0, y0, 0f), R * (x1 - x0), U * (y1 - y0), N);
            }
            // Коробка, що виступає зі стіни на z0..z1 (задньої грані не видно).
            void Block(Material m, float x0, float x1, float y0, float y1, float z0, float z1, bool back = false)
            {
                g.Box(m, P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), R * ((x1 - x0) * 0.5f), U * ((y1 - y0) * 0.5f),
                    N * ((z1 - z0) * 0.5f), back ? 0 : 32);
            }
            // Проріз із укосами глибиною d і склом усередині; стіна навколо — у межах [bx0, bx1] × [y0, y1].
            void Opening(float bx0, float bx1, float y0, float y1, float ox0, float ox1, float oy0, float oy1, float d, Material glassM, Material reveal)
            {
                Wall(bx0, ox0, y0, y1);
                Wall(ox1, bx1, y0, y1);
                Wall(ox0, ox1, y0, oy0);
                Wall(ox0, ox1, oy1, y1);
                float ow = ox1 - ox0, oh = oy1 - oy0;
                g.Quad(reveal, P(ox0, oy0, -d), N * d, U * oh, R);
                g.Quad(reveal, P(ox1, oy0, -d), N * d, U * oh, -R);
                g.Quad(reveal, P(ox0, oy1, -d), N * d, R * ow, -U);
                g.Quad(reveal, P(ox0, oy0, -d), N * d, R * ow, U);
                g.Quad(glassM, P(ox0, oy0, -d), R * ow, U * oh, N, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            }

            float margin = Mathf.Min(0.7f, W * 0.08f);
            int bays = Mathf.Max(1, Mathf.RoundToInt((W - 2f * margin) / st.bayTarget));
            float bw = (W - 2f * margin) / bays;
            Wall(0f, margin, 0f, H);
            Wall(W - margin, W, 0f, H);

            // --- Перший поверх: вітрини з вивісками або звичайні вікна ---
            float gh = st.groundH;
            if (st.shops)
            {
                for (int b = 0; b < bays; b++)
                {
                    float bx0 = margin + b * bw, bx1 = bx0 + bw;
                    Opening(bx0, bx1, 0f, gh - 0.3f, bx0 + 0.3f, bx1 - 0.3f, 0.35f, 3.1f, 0.3f, shopWindowMat, shopFrameMat);
                }
                // Вивіски: магазин займає 1–3 прольоти.
                for (int b = 0; b < bays;)
                {
                    int span = Mathf.Min(bays - b, 1 + rng.Next(3));
                    float sx0 = margin + b * bw + 0.2f, sx1 = margin + (b + span) * bw - 0.2f;
                    Block(signBoardMat, sx0, sx1, 3.25f, 3.95f, 0f, 0.14f);
                    AddText(g, signMats[rng.Next(signMats.Length)], ShopNames[rng.Next(ShopNames.Length)],
                        P((sx0 + sx1) * 0.5f, 3.6f, 0.14f), R, N, 0.38f, (sx1 - sx0) - 0.4f);
                    b += span;
                }
                Block(trimMat, margin, W - margin, 0f, 0.35f, 0f, 0.05f);
            }
            else
            {
                for (int b = 0; b < bays; b++)
                {
                    float bx0 = margin + b * bw, bx1 = bx0 + bw, cx = (bx0 + bx1) * 0.5f, ow = bw * st.winFrac;
                    Opening(bx0, bx1, 0f, gh - 0.3f, cx - ow * 0.5f, cx + ow * 0.5f, 1.2f, 1.2f + Mathf.Min(st.winH, gh - 1.8f), 0.22f,
                        rng.NextDouble() < st.litChance ? windowLit : windowDark, st.wall);
                }
            }
            Block(trimMat, 0f, W, gh - 0.3f, gh, 0f, 0.2f);

            // --- Поверхи ---
            for (int f = 0; f < st.floors; f++)
            {
                float y0 = gh + f * st.floorH, y1 = y0 + st.floorH;
                bool balcFloor = st.balconyFloor[f];
                for (int b = 0; b < bays; b++)
                {
                    float bx0 = margin + b * bw, bx1 = bx0 + bw, cx = (bx0 + bx1) * 0.5f, ow = bw * st.winFrac;
                    float ox0 = cx - ow * 0.5f, ox1 = cx + ow * 0.5f;
                    bool balc = balcFloor && (st.balconyMode == 3 || (st.balconyMode == 1 && Mathf.Abs(b - (bays - 1) * 0.5f) % 2f < 0.6f) ||
                                              (st.balconyMode == 2 && Mathf.Abs(b - (bays - 1) * 0.5f) < 0.6f));
                    float oy0 = balc ? y0 + 0.05f : y0 + st.sillY, oy1 = Mathf.Min(y0 + st.sillY + st.winH, y1 - 0.35f);
                    var glassM = rng.NextDouble() < st.litChance ? windowLit : windowDark;
                    Opening(bx0, bx1, y0, y1, ox0, ox1, oy0, oy1, 0.24f, glassM, st.wall);

                    // Обрамлення вікна.
                    if (!balc) Block(trimMat, ox0 - 0.12f, ox1 + 0.12f, oy0 - 0.08f, oy0, 0f, 0.14f);
                    switch (st.trimKind)
                    {
                        case 0:
                            Block(trimMat, ox0 - 0.15f, ox1 + 0.15f, oy1, oy1 + 0.18f, 0f, 0.06f);
                            break;
                        case 1:
                            Block(trimMat, ox0 - 0.14f, ox0, oy0, oy1, 0f, 0.05f);
                            Block(trimMat, ox1, ox1 + 0.14f, oy0, oy1, 0f, 0.05f);
                            Block(trimMat, ox0 - 0.14f, ox1 + 0.14f, oy1, oy1 + 0.14f, 0f, 0.05f);
                            break;
                        default:
                            Block(trimMat, ox0 - 0.1f, ox1 + 0.1f, oy1, oy1 + 0.12f, 0f, 0.05f);
                            Block(trimMat, ox0 - 0.25f, ox1 + 0.25f, oy1 + 0.12f, oy1 + 0.22f, 0f, 0.16f);
                            break;
                    }

                    if (balc && st.balconyMode != 3) Balcony(g, P, R, N, ox0 - 0.45f, ox1 + 0.45f, y0);
                }
                if (balcFloor && st.balconyMode == 3) Balcony(g, P, R, N, margin + 0.2f, W - margin - 0.2f, y0);
                if (st.bands && f < st.floors - 1) Block(trimMat, 0f, W, y1 - 0.14f, y1, 0f, 0.07f);
            }

            // --- Карниз ---
            Block(trimMat, 0f, W, H - 0.85f, H - 0.35f, 0f, 0.04f);
            Block(trimMat, 0f, W, H - 0.35f, H, 0f, 0.25f);
            Block(trimMat, -0.1f, W + 0.1f, H, H + 0.22f, 0f, 0.55f, true);
        }

        static void Balcony(Geom g, System.Func<float, float, float, Vector3> P, Vector3 R, Vector3 N, float x0, float x1, float yf)
        {
            const float depth = 0.95f, rail = 1.0f;
            g.Box(trimMat, P((x0 + x1) * 0.5f, yf - 0.1f, depth * 0.5f), R * ((x1 - x0) * 0.5f), Vector3.up * 0.1f, N * (depth * 0.5f), 32);
            float w = x1 - x0;
            g.Quad(railingMat, P(x0, yf, depth - 0.04f), R * w, Vector3.up * rail, N,
                new[] { new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, 1), new Vector2(0, 1) });
            g.Quad(railingMat, P(x0, yf, 0f), N * (depth - 0.04f), Vector3.up * rail, -R,
                new[] { new Vector2(0, 0), new Vector2(depth, 0), new Vector2(depth, 1), new Vector2(0, 1) });
            g.Quad(railingMat, P(x1, yf, 0f), N * (depth - 0.04f), Vector3.up * rail, R,
                new[] { new Vector2(0, 0), new Vector2(depth, 0), new Vector2(depth, 1), new Vector2(0, 1) });
            g.Box(railMetalMat, P((x0 + x1) * 0.5f, yf + rail + 0.025f, depth - 0.04f), R * (w * 0.5f + 0.03f), Vector3.up * 0.03f, N * 0.04f);
        }

        /// <summary>
        /// Будинок: фасад(и) на вулицю, глухі торці й тильна стіна, дах (скатний з димарями або пласкій з парапетом),
        /// інколи башточка з куполом на розі. Повертає висоту.
        /// </summary>
        static float BuildClassicBuilding(Geom g, Geom simple, Transform block, Vector3 O, Vector3 R, Vector3 N, float W, float D,
            FacadeStyle st, bool facadeLeft, bool facadeRight, System.Random rng)
        {
            Vector3 U = Vector3.up;
            Vector3 P(float x, float y, float z) => O + R * x + U * y + N * z;
            float H = st.Height;

            // Далека версія (LOD1): коробка з вікнами-текстурою на вуличних боках.
            var far = farFacades[Mathf.Max(0, System.Array.IndexOf(stuccos, st.wall))];
            void Shell(Vector3 o, Vector3 r, Vector3 n, float w)
            {
                float u = Mathf.Max(1f, Mathf.Round(w / st.bayTarget)), v = Mathf.Max(1f, Mathf.Round(H / st.floorH));
                simple.Quad(far, o, r * w, U * H, n, new[] { new Vector2(0, 0), new Vector2(u, 0), new Vector2(u, v), new Vector2(0, v) });
            }
            Shell(O, R, N, W);
            if (facadeLeft) Shell(P(0f, 0f, -D), N, -R, D); else simple.Quad(st.wall, P(0f, 0f, -D), N * D, U * H, -R);
            if (facadeRight) Shell(P(W, 0f, 0f), -N, R, D); else simple.Quad(st.wall, P(W, 0f, -D), N * D, U * H, R);
            simple.Quad(st.wall, P(0f, 0f, -D), R * W, U * H, -N);

            BuildFacade(g, O, R, N, W, st, rng);
            if (facadeLeft) BuildFacade(g, P(0f, 0f, -D), N, -R, D, st, rng);
            else g.Quad(st.wall, P(0f, 0f, -D), N * D, U * H, -R);
            if (facadeRight) BuildFacade(g, P(W, 0f, 0f), -N, R, D, st, rng);
            else g.Quad(st.wall, P(W, 0f, -D), N * D, U * H, R);
            g.Quad(st.wall, P(0f, 0f, -D), R * W, U * H, -N);

            bool corner = facadeLeft || facadeRight;
            if (st.roof == 0 && !corner)
            {
                float rh = Mathf.Min(D * 0.3f, 4f);
                g.QuadPts(roofTinMat, P(-0.1f, H + 0.2f, 0.45f), P(W + 0.1f, H + 0.2f, 0.45f), P(W + 0.1f, H + rh, -D * 0.5f),
                    P(-0.1f, H + rh, -D * 0.5f), (U + N).normalized);
                g.QuadPts(roofTinMat, P(-0.1f, H, -D - 0.3f), P(W + 0.1f, H, -D - 0.3f), P(W + 0.1f, H + rh, -D * 0.5f),
                    P(-0.1f, H + rh, -D * 0.5f), (U - N).normalized);
                g.Tri(st.wall, P(0f, H, 0f), P(0f, H, -D), P(0f, H + rh, -D * 0.5f), -R);
                g.Tri(st.wall, P(W, H, 0f), P(W, H, -D), P(W, H + rh, -D * 0.5f), R);
                simple.QuadPts(roofTinMat, P(0f, H, 0f), P(W, H, 0f), P(W, H + rh, -D * 0.5f), P(0f, H + rh, -D * 0.5f), (U + N).normalized);
                simple.QuadPts(roofTinMat, P(0f, H, -D), P(W, H, -D), P(W, H + rh, -D * 0.5f), P(0f, H + rh, -D * 0.5f), (U - N).normalized);
                simple.Tri(st.wall, P(0f, H, 0f), P(0f, H, -D), P(0f, H + rh, -D * 0.5f), -R);
                simple.Tri(st.wall, P(W, H, 0f), P(W, H, -D), P(W, H + rh, -D * 0.5f), R);
                // Димарі.
                int chimneys = rng.Next(3);
                for (int k = 0; k < chimneys; k++)
                {
                    float cx = 1.2f + (float)rng.NextDouble() * (W - 2.4f), cz = -D * (0.3f + (float)rng.NextDouble() * 0.4f);
                    float yb = H + 0.2f, yt = H + rh + 0.9f;
                    g.Box(st.wall, P(cx, (yb + yt) * 0.5f, cz), R * 0.35f, U * ((yt - yb) * 0.5f), N * 0.45f, 8);
                    g.Box(trimMat, P(cx, yt + 0.08f, cz), R * 0.45f, U * 0.08f, N * 0.55f);
                }
            }
            else
            {
                g.Quad(roofTinMat, P(0f, H, -D), R * W, N * D, U);
                simple.Quad(roofTinMat, P(0f, H, -D), R * W, N * D, U);
                // Парапет над вуличними фасадами.
                g.Box(st.wall, P(W * 0.5f, H + 0.6f, -0.2f), R * (W * 0.5f), U * 0.4f, N * 0.2f, 8);
                if (facadeLeft) g.Box(st.wall, P(0.2f, H + 0.6f, -D * 0.5f), R * 0.2f, U * 0.4f, N * (D * 0.5f), 8);
                if (facadeRight) g.Box(st.wall, P(W - 0.2f, H + 0.6f, -D * 0.5f), R * 0.2f, U * 0.4f, N * (D * 0.5f), 8);
                // Башточка з куполом на розі.
                if (corner && st.floors >= 3 && rng.NextDouble() < 0.6)
                {
                    float cx = facadeLeft ? 1.8f : W - 1.8f;
                    Vector3 baseC = P(cx, H, -1.8f);
                    float dr = 1.9f, dh = 3.2f;
                    g.AddMesh(st.wall, Geo.Cylinder(baseC, baseC + U * dh, dr, 12), Matrix4x4.identity);
                    g.AddMesh(trimMat, Geo.Cylinder(baseC + U * dh, baseC + U * (dh + 0.25f), dr + 0.25f, 12), Matrix4x4.identity);
                    g.AddMesh(copperMat, Geo.Ellipsoid(baseC + U * (dh + 0.2f), new Vector3(dr + 0.1f, 2.4f, dr + 0.1f), 14), Matrix4x4.identity);
                    g.AddMesh(goldMat, Geo.Tube(new[] { baseC + U * (dh + 2.5f), baseC + U * (dh + 4.2f) }, new[] { 0.12f, 0.02f }, 6, false),
                        Matrix4x4.identity);
                }
            }

            var col = new GameObject("BuildingCollider");
            col.transform.SetParent(block, false);
            col.transform.localPosition = P(W * 0.5f, H * 0.5f, -D * 0.5f);
            col.transform.localRotation = Quaternion.LookRotation(N, U);
            col.AddComponent<BoxCollider>().size = new Vector3(W, H, D);
            col.isStatic = true;
            return H;
        }

        // ================================================================ Вежа

        static void BuildTower(Geom g, Geom simple, Transform block, Vector3 c, float sx, float sz, float H, System.Random rng, string sign)
        {
            Vector3 U = Vector3.up;
            const float fh = 3.6f;
            int floors = Mathf.Max(4, Mathf.RoundToInt(H / fh));
            H = floors * fh;
            for (int side = 0; side < 4; side++)
            {
                Vector3 N = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
                Vector3 R = Vector3.Cross(N, U);
                float hw = (side % 2 == 0 ? sx : sz) * 0.5f, hd = (side % 2 == 0 ? sz : sx) * 0.5f;
                float u = hw * 2f / 1.6f;
                simple.Quad(towerGlass, c + N * hd - R * hw, R * (hw * 2f), U * H, N,
                    new[] { new Vector2(0, 0), new Vector2(u, 0), new Vector2(u, floors), new Vector2(0, floors) });
            }
            simple.Box(towerPanelMat, c + U * (H + 0.5f), Vector3.right * (sx * 0.5f), U * 0.5f, Vector3.forward * (sz * 0.5f), 8);
            for (int side = 0; side < 4; side++)
            {
                Vector3 N = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
                Vector3 R = Vector3.Cross(N, U);
                float hw = (side % 2 == 0 ? sx : sz) * 0.5f, hd = (side % 2 == 0 ? sz : sx) * 0.5f;
                Vector3 O = c + N * hd - R * hw;
                float W = hw * 2f;
                Vector3 P(float x, float y, float z) => O + R * x + U * y + N * z;
                for (int f = 0; f < floors; f++)
                {
                    float y0 = f * fh;
                    float spandrel = f == 0 ? 0.3f : 0.9f;
                    g.Box(towerPanelMat, P(W * 0.5f, y0 + spandrel * 0.5f, 0.06f), R * (W * 0.5f), U * (spandrel * 0.5f), N * 0.06f, 32);
                    // Скло — шматками по 2 прольоти, деякі офіси світяться.
                    int segs = Mathf.Max(1, Mathf.RoundToInt(W / 6.4f));
                    float sw = W / segs;
                    for (int s = 0; s < segs; s++)
                    {
                        var m = f > 0 && rng.NextDouble() < 0.45 ? towerGlassLit : towerGlass;
                        float u = sw / 1.6f;
                        g.Quad(m, P(s * sw, y0 + spandrel, 0f), R * sw, U * (fh - spandrel), N,
                            new[] { new Vector2(0, 0), new Vector2(u, 0), new Vector2(u, 1), new Vector2(0, 1) });
                    }
                }
                // Кутові пілони.
                g.Box(towerPanelMat, P(0.25f, H * 0.5f + 0.5f, 0.1f), R * 0.35f, U * (H * 0.5f + 0.5f), N * 0.2f, 32);
                // Вивіска на даху.
                if (!string.IsNullOrEmpty(sign))
                {
                    g.Box(railMetalMat, P(W * 0.5f, H + 2.2f, -0.6f), R * (W * 0.42f), U * 1.9f, N * 0.08f);
                    AddText(g, signMats[0], sign, P(W * 0.5f, H + 2.2f, -0.5f), R, N, 2.6f, W * 0.8f);
                }
            }
            g.Box(towerPanelMat, c + U * (H + 0.5f), Vector3.right * (sx * 0.5f + 0.15f), U * 0.5f, Vector3.forward * (sz * 0.5f + 0.15f), 8);
            g.Box(towerPanelMat, c + U * (H + 2.5f), Vector3.right * (sx * 0.3f), U * 2f, Vector3.forward * (sz * 0.3f), 8);

            var col = new GameObject("TowerCollider");
            col.transform.SetParent(block, false);
            col.transform.localPosition = c + U * (H * 0.5f);
            col.AddComponent<BoxCollider>().size = new Vector3(sx, H, sz);
            col.isStatic = true;
        }

        // ================================================================ Дзвіниця

        static void BuildBellTower(Geom g, Transform block, Vector3 c, System.Random rng)
        {
            Vector3 U = Vector3.up;
            var white = stuccos[4];
            // Нижній ярус: як будинок з вікнами на всі боки.
            const float w1 = 10f;
            var st = new FacadeStyle
            {
                wall = white, floors = 2, groundH = 5f, floorH = 4.6f, bayTarget = 3.2f, winFrac = 0.42f, winH = 2.8f, sillY = 1f,
                trimKind = 2, bands = true, balconyMode = 0, balconyFloor = new bool[2], litChance = 0.3f, roof = 1,
            };
            float h1 = st.Height;
            for (int side = 0; side < 4; side++)
            {
                Vector3 N = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
                Vector3 R = Vector3.Cross(N, U);
                BuildFacade(g, c + N * (w1 * 0.5f) - R * (w1 * 0.5f), R, N, w1, st, rng);
            }
            // Ярус дзвонів: великі арки-прорізи.
            float y2 = h1 + 0.22f, h2 = 7f, w2 = 7.4f;
            for (int side = 0; side < 4; side++)
            {
                Vector3 N = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
                Vector3 R = Vector3.Cross(N, U);
                Vector3 O = c + N * (w2 * 0.5f) - R * (w2 * 0.5f) + U * y2;
                Vector3 P(float x, float y, float z) => O + R * x + U * y + N * z;
                float ox0 = 2.1f, ox1 = w2 - 2.1f, oy0 = 1.2f, oy1 = 5.6f;
                g.Quad(white, P(0f, 0f, 0f), R * ox0, U * h2, N);
                g.Quad(white, P(ox1, 0f, 0f), R * (w2 - ox1), U * h2, N);
                g.Quad(white, P(ox0, 0f, 0f), R * (ox1 - ox0), U * oy0, N);
                g.Quad(white, P(ox0, oy1, 0f), R * (ox1 - ox0), U * (h2 - oy1), N);
                g.Quad(belfryDark, P(ox0, oy0, -0.8f), R * (ox1 - ox0), U * (oy1 - oy0), N);
                g.Quad(white, P(ox0, oy0, -0.8f), N * 0.8f, U * (oy1 - oy0), R);
                g.Quad(white, P(ox1, oy0, -0.8f), N * 0.8f, U * (oy1 - oy0), -R);
                g.Quad(white, P(ox0, oy1, -0.8f), N * 0.8f, R * (ox1 - ox0), -U);
                g.Quad(white, P(ox0, oy0, -0.8f), N * 0.8f, R * (ox1 - ox0), U);
                // Пілястри по кутах і карниз.
                g.Box(trimMat, P(0.35f, h2 * 0.5f, 0.08f), R * 0.35f, U * (h2 * 0.5f), N * 0.08f, 32);
                g.Box(trimMat, P(w2 - 0.35f, h2 * 0.5f, 0.08f), R * 0.35f, U * (h2 * 0.5f), N * 0.08f, 32);
                g.Box(trimMat, P(w2 * 0.5f, h2 + 0.15f, 0.2f), R * (w2 * 0.5f + 0.3f), U * 0.18f, N * 0.4f);
                // Годинник над аркою.
                g.AddMesh(white, Geo.Cylinder(P(w2 * 0.5f, 6.35f, 0f), P(w2 * 0.5f, 6.35f, 0.08f), 0.55f, 16), Matrix4x4.identity);
            }
            // Перехід до барабана.
            float y3 = y2 + h2 + 0.33f;
            g.Box(white, c + U * (y3 + 0.4f), Vector3.right * 3.3f, U * 0.4f, Vector3.forward * 3.3f, 8);
            g.Box(white, c + U * (y2 + h2 * 0.5f), Vector3.right * (w2 * 0.5f - 0.05f), U * (h2 * 0.5f), Vector3.forward * (w2 * 0.5f - 0.05f), 63 - 4);
            // Восьмигранний барабан, купол, ліхтарик, шпиль і хрест.
            Vector3 d0 = c + U * (y3 + 0.8f);
            g.AddMesh(white, Geo.Cylinder(d0, d0 + U * 4.2f, 2.8f, 8), Matrix4x4.identity);
            g.AddMesh(trimMat, Geo.Cylinder(d0 + U * 4.2f, d0 + U * 4.5f, 3.05f, 8), Matrix4x4.identity);
            g.AddMesh(copperMat, Geo.Ellipsoid(d0 + U * 4.4f, new Vector3(3f, 3.6f, 3f), 16), Matrix4x4.identity);
            Vector3 l0 = d0 + U * 7.6f;
            g.AddMesh(white, Geo.Cylinder(l0, l0 + U * 1.8f, 0.75f, 8), Matrix4x4.identity);
            g.AddMesh(copperMat, Geo.Ellipsoid(l0 + U * 1.8f, new Vector3(0.85f, 1.1f, 0.85f), 12), Matrix4x4.identity);
            g.AddMesh(goldMat, Geo.Tube(new[] { l0 + U * 2.6f, l0 + U * 5.2f }, new[] { 0.2f, 0.03f }, 8, false), Matrix4x4.identity);
            Vector3 cr = l0 + U * 5.6f;
            g.Box(goldMat, cr, Vector3.right * 0.06f, U * 0.75f, Vector3.forward * 0.06f);
            g.Box(goldMat, cr + U * 0.25f, Vector3.right * 0.45f, U * 0.06f, Vector3.forward * 0.06f);

            var col = new GameObject("BellTowerCollider");
            col.transform.SetParent(block, false);
            col.transform.localPosition = c + U * (h1 * 0.5f);
            col.AddComponent<BoxCollider>().size = new Vector3(w1, h1, w1);
            col.isStatic = true;
        }

        // ================================================================ Квартал

        /// <summary>Що особливого в кварталі.</summary>
        enum Landmark { None, Hotel, Church }

        /// <summary>
        /// Суцільна забудова по периметру кварталу: на кожній вулиці кілька будинків різної висоти й кольору,
        /// кутові — з фасадами на дві вулиці; у дворі деяких кварталів — скляна вежа, один квартал — площа з дзвіницею.
        /// </summary>
        static void BuildClassicBlock(Transform block, float size, System.Random rng, float edge01, Landmark landmark)
        {
            EnsureClassicAssets();
            var g = new Geom();
            var simple = new Geom();
            float half = size * 0.5f;
            const float setback = 5.4f;
            float outer = half - setback;
            float D = Mathf.Min(13f, outer * 0.55f);
            float tall = Mathf.Lerp(curCity.tallCenter, curCity.tallEdge, Mathf.Clamp01(edge01));
            float shopChance = Mathf.Lerp(0.95f, 0.45f, Mathf.Clamp01(edge01));
            Vector3 U = Vector3.up;

            if (landmark == Landmark.Church)
            {
                // Площа з дзвіницею посередині й деревами довкола.
                BuildBellTower(g, block, new Vector3(0f, 0.15f, 0f), rng);
                for (int k = 0; k < 8; k++)
                {
                    float a = k / 8f * Mathf.PI * 2f + 0.39f;
                    PlaceStreetTree(block, block.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 15f + U * 0.15f, rng);
                }
                g.Emit(block, "Church");
                return;
            }

            for (int side = 0; side < 4; side++)
            {
                Vector3 N = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
                Vector3 R = Vector3.Cross(N, U);
                bool full = side % 2 == 0;
                float s0 = full ? -outer : -outer + D, s1 = full ? outer : outer - D;
                // Ширини будинків: кутові — не вужчі за глибину, решта ~9–17 м.
                var widths = new List<float>();
                float cornerL = full ? D + 1f + (float)rng.NextDouble() * 5f : 0f;
                float cornerR = full ? D + 1f + (float)rng.NextDouble() * 5f : 0f;
                float mid = (s1 - s0) - cornerL - cornerR;
                int n = Mathf.Max(1, Mathf.RoundToInt(mid / 13f));
                var weights = new float[n];
                float wsum = 0f;
                for (int k = 0; k < n; k++) wsum += weights[k] = 0.7f + (float)rng.NextDouble() * 0.6f;
                if (full) widths.Add(cornerL);
                for (int k = 0; k < n; k++) widths.Add(mid * weights[k] / wsum);
                if (full) widths.Add(cornerR);

                float x = s0;
                for (int k = 0; k < widths.Count; k++)
                {
                    float W = widths[k];
                    bool cL = full && k == 0, cR = full && k == widths.Count - 1;
                    int floors = Mathf.Clamp(Mathf.RoundToInt(1.5f + tall / 12f + (float)rng.NextDouble() * 2f - 1f), 2, 7);
                    if (cL || cR) floors = Mathf.Min(7, floors + 1);
                    var st = RandomStyle(rng, floors, rng.NextDouble() < shopChance);
                    Vector3 O = N * outer + R * x + U * 0.15f;
                    BuildClassicBuilding(g, simple, block, O, R, N, W, D, st, cL, cR, rng);
                    x += W;
                }

                // Дерева вздовж бордюру (між ліхтарями, опорами й світлофорами).
                foreach (float along in new[] { -17f, -8f, 8f, 17f })
                    if (rng.NextDouble() < 0.7)
                        PlaceStreetTree(block, block.position + N * (half - 1.1f) + R * (along + ((float)rng.NextDouble() - 0.5f) * 1.5f) + U * 0.15f, rng);
            }

            // Скляна вежа у дворі — в центрі великих міст.
            float court = (outer - D) * 2f;
            if (landmark == Landmark.Hotel || (tall > 32f && rng.NextDouble() < 0.45))
            {
                float ts = Mathf.Min(17f, court - 3f);
                float th = landmark == Landmark.Hotel ? Mathf.Max(48f, tall * 1.1f) : tall * (0.8f + (float)rng.NextDouble() * 0.5f);
                BuildTower(g, simple, block, U * 0.15f, ts, ts, th, rng, landmark == Landmark.Hotel ? "ГОТЕЛЬ «ЦЕНТР»" : null);
            }
            // Будинки: зблизька — деталі (Detail), здалеку — коробки (Simple); LODGroup ставить оптимізатор після злиття.
            var buildings = new GameObject("Buildings").transform;
            buildings.SetParent(block, false);
            var detailT = new GameObject("Detail").transform;
            detailT.SetParent(buildings, false);
            var simpleT = new GameObject("Simple").transform;
            simpleT.SetParent(buildings, false);
            g.Emit(detailT, "Facades");
            simple.Emit(simpleT, "Shell");
        }

        // ================================================================ Дерева, дроти

        /// <summary>Осіннє дерево на тротуарі: більше за паркові, жовто-помаранчеве листя.</summary>
        static void PlaceStreetTree(Transform parent, Vector3 pos, System.Random rng)
        {
            var go = PlaceTree(parent, pos, rng);
            go.transform.localScale = Vector3.one * (1.05f + (float)rng.NextDouble() * 0.3f);
            var mr = go.GetComponent<MeshRenderer>();
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].name == "Leaves") mats[i] = autumnLeaves;
            mr.sharedMaterials = mats;
            // Здалеку — спрощене дерево, ще далі — не малюється.
            int idx = System.Array.IndexOf(treeMeshes, go.GetComponent<MeshFilter>().sharedMesh);
            if (idx >= 0 && treeLodMeshes[idx] != null)
            {
                var lodGo = new GameObject("TreeLod");
                lodGo.transform.SetParent(go.transform, false);
                lodGo.AddComponent<MeshFilter>().sharedMesh = treeLodMeshes[idx];
                var lr = lodGo.AddComponent<MeshRenderer>();
                lr.sharedMaterials = mats;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lodGo.isStatic = true;
                go.GetComponent<LODGroup>().SetLODs(new[] { new LOD(0.09f, new Renderer[] { mr }), new LOD(0.025f, new Renderer[] { lr }) });
            }
        }

        /// <summary>Дрібниця, що не кидає тіней (скло, вивіски, ґратки, дроти) — тіні від неї майже не видно, а коштують дорого.</summary>
        public static bool NoShadowMaterial(Material m) => m != null && (m.name.StartsWith("Window") || m.name.StartsWith("ShopWindow") ||
            m.name.StartsWith("Sign") || m.name.StartsWith("Railing") || m.name.StartsWith("RailMetal") || m.name.StartsWith("ShopFrame") ||
            m.name.StartsWith("TowerGlass") || m.name.StartsWith("BelfryDark") || m.name.StartsWith("Wire") || m.name.StartsWith("Gold") ||
            m.name.StartsWith("PlateText"));

        static Material AutumnLeafMaterial()
        {
            string path = TexturesDir + "/LeavesAutumn.png";
            if (!File.Exists(path))
            {
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color[n * n];
                for (int i = 0; i < px.Length; i++) px[i] = new Color(0.6f, 0.35f, 0.1f, 0f);
                var rng = new System.Random(11);
                var tones = new[]
                {
                    new Color(0.95f, 0.62f, 0.12f), new Color(0.98f, 0.78f, 0.2f), new Color(0.85f, 0.38f, 0.08f),
                    new Color(0.7f, 0.25f, 0.06f), new Color(0.62f, 0.6f, 0.18f),
                };
                for (int l = 0; l < 150; l++)
                {
                    float cx = 20 + (float)rng.NextDouble() * (n - 40), cy = 20 + (float)rng.NextDouble() * (n - 40);
                    float dc = new Vector2(cx - n / 2f, cy - n / 2f).magnitude / (n / 2f);
                    if (dc > 0.95f || rng.NextDouble() < dc * 0.6) continue;
                    float ang = (float)rng.NextDouble() * Mathf.PI, len = 9f + (float)rng.NextDouble() * 7f, wid = len * 0.5f;
                    var col = tones[rng.Next(tones.Length)] * (0.62f + (float)rng.NextDouble() * 0.25f);
                    for (int y = (int)(cy - len); y <= cy + len; y++)
                    for (int x = (int)(cx - len); x <= cx + len; x++)
                    {
                        if (x < 0 || y < 0 || x >= n || y >= n) continue;
                        float dx = x - cx, dy = y - cy;
                        float u = dx * Mathf.Cos(ang) + dy * Mathf.Sin(ang), w = -dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang);
                        if ((u * u) / (len * len) + (w * w) / (wid * wid) > 1f) continue;
                        float vein = Mathf.Abs(w) < 0.7f ? 0.82f : 1f;
                        px[y * n + x] = new Color(col.r * vein, col.g * vein, col.b * vein, 1f);
                    }
                }
                tex.SetPixels(px);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            var m = Mat("LeavesAutumn", Color.white, 0.2f);
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            m.SetTexture("_BaseMap", t);
            m.mainTexture = t;
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.45f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);
            m.doubleSidedGI = true;
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Тролейбусна контактна мережа: опори на тротуарах, поперечні розтяжки й по два дроти над кожним напрямком.</summary>
        static void BuildTrolleyWires(Transform root, TrafficSystem sys)
        {
            EnsureClassicAssets();
            var wires = new GameObject("TrolleyWires").transform;
            wires.SetParent(root, false);
            var g = new Geom();
            float W = sys.roadWidth, S = sys.spacing;
            Vector3 U = Vector3.up;
            const float wireY = 6.5f, t = 0.018f;
            for (int i = 0; i < sys.nx; i++)
            for (int j = 0; j < sys.nz; j++)
            for (int d = 0; d < 2; d++)
            {
                if (!sys.HasRoad(i, j, d)) continue;
                Vector3 a = sys.Node(i, j), dir = TrafficSystem.Dir(d), right = TrafficSystem.Right(d);
                Vector3 mid = a + dir * (S * 0.5f);
                // Контактні дроти на всю довжину (через перехрестя).
                foreach (float lat in new[] { -sys.laneOffset - 0.3f, -sys.laneOffset + 0.3f, sys.laneOffset - 0.3f, sys.laneOffset + 0.3f })
                    g.Box(wireMat, mid + right * lat + U * wireY, right * t, U * t, dir * (S * 0.5f), 48);
                foreach (float along in new[] { -12.5f, 12.5f })
                {
                    Vector3 c = mid + dir * along;
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        Vector3 p = c + right * sgn * (W * 0.5f + 0.5f) + U * 0.15f;
                        var pole = Primitive(PrimitiveType.Cylinder, "TrolleyPole", wires, p + U * 3.9f, new Vector3(0.24f, 3.9f, 0.24f), poleMat, true);
                        pole.isStatic = true;
                    }
                    // Розтяжка між опорами і підвіси до дротів.
                    g.Box(wireMat, c + U * (wireY + 0.35f), right * (W * 0.5f + 0.5f), U * t, dir * t, 48);
                    foreach (float lat in new[] { -sys.laneOffset, sys.laneOffset })
                        g.Box(railMetalMat, c + right * lat + U * (wireY + 0.17f), right * 0.35f, U * 0.02f, dir * 0.02f, 48);
                }
            }
            g.Emit(wires, "Wires");
        }
    }
}
