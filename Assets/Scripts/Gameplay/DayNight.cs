using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Час доби й погода.
    ///   • Сонце ходить по небу: ранок, день, захід (помаранчеве світло), ніч (місяць, зорі, ліхтарі).
    ///   • Небо (Stunt/DynamicSky): вдень — фото-панорама, на заході й уночі — градієнт із сонцем/місяцем/зорями.
    ///   • Погода: ясно, хмарно, дощ. У дощ — краплі навколо камери, мокрий блискучий асфальт, шум дощу,
    ///     іноді блискавка з громом, і трохи гірше зчеплення шин.
    ///   • Уночі та в дощ: світяться ліхтарі (найближчі до гравця дають справжнє світло), у байка — фара,
    ///     у машин — фари й стопи.
    /// Налаштування — GameSettings.TimeMode / WeatherMode (меню «Налаштування»).
    /// </summary>
    public class DayNight : MonoBehaviour
    {
        public static DayNight Instance { get; private set; }

        [Header("Сцена (задає генератор)")]
        public Light sun;
        public Material skyMaterial;
        public Material lampGlow;
        public Material rainMaterial;
        public WheelieBike bike;
        [Tooltip("Точки ліхтарів (світові координати лампи).")]
        public Vector3[] lampPositions;

        [Header("Час")]
        [Tooltip("Скільки реальних хвилин триває доба в режимі «Цикл».")]
        public float dayLengthMinutes = 24f;
        [Range(0f, 24f)] public float hour = 10f;

        /// <summary>Поточна година 0..24.</summary>
        public float Hour => hour;
        /// <summary>0 — ясно, 1 — суцільні хмари.</summary>
        public float Overcast { get; private set; }
        /// <summary>0..1 — сила дощу.</summary>
        public float Rain { get; private set; }
        /// <summary>0..1 — наскільки мокра дорога.</summary>
        public float Wet { get; private set; }
        /// <summary>Множник зчеплення шин (мокра дорога — гірше).</summary>
        public static float Grip => Instance == null ? 1f : 1f - 0.18f * Instance.Wet;
        public string WeatherName => Rain > 0.3f ? "Дощ" : wetFloor > 0f ? "Після дощу" : Overcast > 0.5f ? "Хмарно" : "Ясно";

        float overcastTarget, rainTarget, nextWeatherChange, wetFloor;
        float sunAzimuth, maxElevation = 55f, baseSunIntensity = 2.1f;
        Color baseSunColor;
        Color daySky, dayEquator, dayGround, dayFog;
        float dayFogDensity, dayReflection;
        float lightning, nextThunder = 20f;
        float lampsOn, windowsOn, lightsTimer;

        readonly List<Light> lampLights = new List<Light>();
        Light headlight;
        ParticleSystem rain;
        AudioSource rainAudio, thunderAudio;
        float thunderDelay = -1f;

        // Мокрі матеріали: оригінальні гладкість і колір.
        readonly List<(Material m, float smooth, Color color, bool glossMap)> wetMats = new List<(Material, float, Color, bool)>();
        const string GlossMapKw = "_METALLICSPECGLOSSMAP";
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        // Фари машин / байка: оригінальна емісія.
        readonly List<(Material m, Color emission, bool keyword)> glowMats = new List<(Material, Color, bool)>();
        Color lampGlowBase;
        // Вікна, вітрини, вивіски: повна (нічна) емісія і яка її частка світиться вдень.
        readonly List<(Material m, Color night, float dayFrac)> eveningMats = new List<(Material, Color, float)>();
        Cubemap skyReflection;
        Texture origReflection;
        Color[] skyPixels;
        float reflTimer;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SmoothId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Awake() => Instance = this;

        void Start()
        {
            if (sun == null) sun = RenderSettings.sun;
            if (sun != null)
            {
                // Сонце на фото-панорамі: звідти беремо азимут і висоту для «денного» положення.
                Vector3 toSun = -sun.transform.forward;
                sunAzimuth = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
                float elev = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
                maxElevation = Mathf.Clamp(elev / Mathf.Sin(2f * Mathf.PI * 7f / 24f), 30f, 75f);
                baseSunIntensity = sun.intensity;
                baseSunColor = sun.color;
            }
            daySky = RenderSettings.ambientSkyColor;
            dayEquator = RenderSettings.ambientEquatorColor;
            dayGround = RenderSettings.ambientGroundColor;
            dayFog = RenderSettings.fogColor;
            dayFogDensity = RenderSettings.fogDensity;
            dayReflection = RenderSettings.reflectionIntensity;

            if (skyMaterial != null)
            {
                // Копія, щоб у редакторі не змінювати сам файл матеріалу.
                var hdri = RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_MainTex") ? RenderSettings.skybox.GetTexture("_MainTex") : null;
                skyMaterial = new Material(skyMaterial);
                if (hdri != null) skyMaterial.SetTexture("_MainTex", hdri);
                RenderSettings.skybox = skyMaterial;
            }
            if (bike == null) bike = FindFirstObjectByType<WheelieBike>();

            CollectMaterials();
            CreateLights();
            CreateRain();
            CreateAudio();

            hour = HourForMode(GameSettings.TimeMode, 10f);
            PickWeather(true);
            Overcast = overcastTarget;
            Rain = rainTarget;
            Wet = Mathf.Max(Rain, wetFloor);
            Apply(0f);
        }

        void OnDestroy()
        {
            // Міняли лише копії матеріалів — файли проєкту не чіпаємо.
            foreach (var copy in copies.Values)
                if (copy != null) Destroy(copy);
            if (origReflection != null) RenderSettings.customReflectionTexture = origReflection;
            if (skyReflection != null) Destroy(skyReflection);
            if (Instance == this) Instance = null;
        }

        static float HourForMode(int mode, float fallback) => mode switch
        {
            1 => 7.3f,
            2 => 13f,
            3 => 17.45f,
            4 => 23.5f,
            _ => fallback,
        };

        // ------------------------------------------------------------ Погода

        void PickWeather(bool instant)
        {
            int mode = GameSettings.WeatherMode;
            wetFloor = mode == 4 ? 1f : 0f; // «після дощу»: неба майже ясне, а дорога мокра
            if (mode == 0)
            {
                float r = Random.value;
                if (instant && r < 0.6f) r = 0f; // на старті частіше ясно
                if (r < 0.5f) { overcastTarget = Random.Range(0f, 0.25f); rainTarget = 0f; }
                else if (r < 0.8f) { overcastTarget = Random.Range(0.55f, 0.85f); rainTarget = 0f; }
                else { overcastTarget = 1f; rainTarget = Random.Range(0.6f, 1f); }
                nextWeatherChange = Time.time + Random.Range(180f, 360f);
            }
            else
            {
                overcastTarget = mode == 1 ? 0f : mode == 2 ? 0.8f : mode == 4 ? 0.3f : 1f;
                rainTarget = mode == 3 ? 0.9f : 0f;
                nextWeatherChange = float.MaxValue;
            }
        }

        int lastTimeMode = -1, lastWeatherMode = -1;

        void Update()
        {
            float dt = Time.deltaTime;

            // Зміни в налаштуваннях.
            int tm = GameSettings.TimeMode, wm = GameSettings.WeatherMode;
            if (tm != lastTimeMode)
            {
                if (lastTimeMode >= 0 && tm != 0) hour = HourForMode(tm, hour);
                lastTimeMode = tm;
            }
            if (wm != lastWeatherMode)
            {
                if (lastWeatherMode >= 0) PickWeather(false);
                lastWeatherMode = wm;
            }

            if (tm == 0) hour = Mathf.Repeat(hour + dt * 24f / (dayLengthMinutes * 60f), 24f);
            else hour = Mathf.MoveTowards(hour, HourForMode(tm, hour), dt * 2f);
            if (Time.time > nextWeatherChange) PickWeather(false);

            // Погода змінюється плавно (хвилина-дві), у меню вибрали — швидше.
            float wSpeed = wm == 0 ? 1f / 90f : 1f / 6f;
            Overcast = Mathf.MoveTowards(Overcast, overcastTarget, dt * wSpeed);
            Rain = Mathf.MoveTowards(Rain, Overcast > 0.85f ? rainTarget : 0f, dt * wSpeed * 1.5f);
            float wetTarget = Mathf.Max(Rain, wetFloor);
            Wet = wetTarget > Wet ? Mathf.MoveTowards(Wet, wetTarget, dt / (wetFloor > 0f ? 4f : 20f)) : Mathf.MoveTowards(Wet, wetTarget, dt / 120f);

            Apply(dt);
        }

        // ------------------------------------------------------------ Світло й небо

        void Apply(float dt)
        {
            // Положення сонця: висота за годиною, азимут — від фото-панорами (о 13:00 збігається з нею).
            float elev = Mathf.Sin(2f * Mathf.PI * (hour - 6f) / 24f) * maxElevation;
            float az = sunAzimuth + (hour - 13f) * 13f;
            Vector3 toSun = Quaternion.Euler(-elev, az, 0f) * Vector3.forward;

            float day = Mathf.Clamp01((elev + 4f) / 14f);            // 0 уночі, 1 вдень
            float golden = Mathf.Clamp01(1f - Mathf.Abs(elev - 4f) / 14f) * Mathf.Clamp01((elev + 6f) / 6f);
            float night = Mathf.Clamp01((-elev - 3f) / 9f);
            float oc = Overcast;

            // Блискавка: коротко освітлює все.
            if (lightning > 0f) lightning = Mathf.Max(0f, lightning - dt * 5f);

            if (sun != null)
            {
                bool moon = elev < -4f;
                Vector3 lightDir = moon ? -toSun : toSun;
                if (moon && lightDir.y < 0.25f) lightDir = new Vector3(lightDir.x, 0.25f, lightDir.z).normalized;
                sun.transform.rotation = Quaternion.LookRotation(-lightDir, Vector3.up);
                float sunI = baseSunIntensity * Mathf.SmoothStep(0f, 1f, day) * (1f - 0.7f * oc);
                float moonI = 0.55f * night * (1f - 0.6f * oc);
                sun.intensity = (moon ? moonI : sunI) + lightning * 1.5f;
                Color warm = new Color(1f, 0.55f, 0.3f);
                Color c = Color.Lerp(baseSunColor, warm, golden * 0.8f);
                if (moon) c = new Color(0.62f, 0.72f, 1f);
                sun.color = Color.Lerp(c, new Color(0.85f, 0.88f, 0.95f), oc * 0.6f);
                sun.shadowStrength = Mathf.Lerp(0.85f, 0.35f, Mathf.Max(oc, night * 0.5f));
            }

            // Розсіяне світло.
            Color nSky = new Color(0.25f, 0.29f, 0.43f), nEq = new Color(0.18f, 0.19f, 0.27f), nGr = new Color(0.06f, 0.06f, 0.07f);
            // На заході — тепле світло неба заливає вулиці в тіні (як на фото «золотої години»).
            Color gSky = new Color(0.62f, 0.52f, 0.62f), gEq = new Color(1.05f, 0.66f, 0.42f);
            Color sky = Color.Lerp(Color.Lerp(nSky, daySky, day), gSky, golden * 0.75f);
            Color eq = Color.Lerp(Color.Lerp(nEq, dayEquator, day), gEq, golden * 0.75f);
            Color gr = Color.Lerp(nGr, dayGround, day);
            Color grey = new Color(0.5f, 0.52f, 0.56f) * Mathf.Lerp(0.25f, 1f, day);
            sky = Color.Lerp(sky, grey * 1.05f, oc * 0.7f);
            eq = Color.Lerp(eq, grey, oc * 0.7f);
            float flash = lightning * 0.6f;
            RenderSettings.ambientSkyColor = sky + new Color(flash, flash, flash * 1.1f);
            RenderSettings.ambientEquatorColor = eq + new Color(flash, flash, flash);
            RenderSettings.ambientGroundColor = gr;

            Color fog = Color.Lerp(new Color(0.05f, 0.06f, 0.09f), dayFog, day);
            fog = Color.Lerp(fog, new Color(0.85f, 0.6f, 0.45f), golden * 0.45f);
            fog = Color.Lerp(fog, new Color(0.55f, 0.57f, 0.6f) * Mathf.Lerp(0.15f, 1f, day), oc * 0.75f);
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = dayFogDensity * (1f + oc * 1.2f + Rain * 2.2f);
            RenderSettings.reflectionIntensity = dayReflection * Mathf.Lerp(0.12f, 1f, day) * (1f - 0.35f * oc);

            if (skyMaterial != null)
            {
                skyMaterial.SetFloat("_HdriWeight", Mathf.Clamp01((elev - 2f) / 14f));
                skyMaterial.SetColor("_HdriTint", Color.Lerp(Color.white, new Color(1.15f, 0.72f, 0.45f), golden));
                skyMaterial.SetFloat("_HdriExposure", Mathf.Lerp(1f, 0.6f, oc));
                skyMaterial.SetFloat("_Overcast", oc);
                Color zen = Color.Lerp(new Color(0.008f, 0.012f, 0.03f), new Color(0.22f, 0.42f, 0.78f), day);
                Color hor = Color.Lerp(new Color(0.03f, 0.04f, 0.07f), new Color(0.7f, 0.8f, 0.92f), day);
                zen = Color.Lerp(zen, new Color(0.3f, 0.32f, 0.45f), golden * 0.6f);
                hor = Color.Lerp(hor, new Color(1.25f, 0.62f, 0.28f), golden);
                skyMaterial.SetColor("_ZenithColor", zen + new Color(flash, flash, flash));
                skyMaterial.SetColor("_HorizonColor", hor);
                skyMaterial.SetColor("_GroundColor", hor * 0.4f);
                skyMaterial.SetVector("_SunDir", toSun);
                skyMaterial.SetColor("_SunColor", Color.Lerp(new Color(1f, 0.45f, 0.2f), new Color(1f, 0.95f, 0.85f), Mathf.Clamp01(elev / 20f)));
                skyMaterial.SetColor("_GlowColor", new Color(1f, 0.45f, 0.18f) * 0.9f);
                skyMaterial.SetFloat("_Stars", night);
                reflTimer -= dt;
                if (reflTimer <= 0f)
                {
                    reflTimer = 1f;
                    Color glowC = new Color(1f, 0.5f, 0.22f) * golden * (1f - oc * 0.7f);
                    UpdateSkyReflection(zen * (1f - oc * 0.3f), hor, hor * 0.4f, toSun, glowC, elev > 16f && oc < 0.9f);
                }
            }

            // Ліхтарі й фари: уночі, в сутінках і в дощ.
            lampsOn = Mathf.Clamp01(Mathf.Max(1f - (elev + 1f) / 7f, Rain * 0.7f, oc * 0.25f));
            if (lampGlow != null) lampGlow.SetColor(EmissionId, new Color(1f, 0.82f, 0.55f) * (0.05f + 8f * lampsOn));
            foreach (var (m, emission, _) in glowMats)
            {
                if (m == null) continue;
                Color baseC = emission.maxColorComponent > 0.01f ? emission : m.GetColor(BaseColorId);
                m.EnableKeyword("_EMISSION");
                m.SetColor(EmissionId, Color.Lerp(emission, baseC * 8f, lampsOn));
            }
            // Вікна й вивіски вмикаються раніше за ліхтарі — уже на заході сонця.
            windowsOn = Mathf.Clamp01(Mathf.Max(1f - (elev - 2f) / 12f, oc * 0.5f, Rain * 0.6f));
            foreach (var (m, nightC, dayFrac) in eveningMats)
                if (m != null) m.SetColor(EmissionId, nightC * Mathf.Lerp(dayFrac, 1f, windowsOn));
            if (headlight != null)
            {
                bool riding = bike != null && bike.State == BikeState.Riding && !bike.RiderAway;
                headlight.intensity = riding ? 14f * lampsOn : 0f;
                headlight.enabled = headlight.intensity > 0.05f;
            }
            lightsTimer -= dt;
            if (lightsTimer <= 0f)
            {
                lightsTimer = 0.4f;
                PlaceLampLights();
            }

            ApplyWet();
            ApplyRain(dt);
        }

        // ------------------------------------------------------------ Ліхтарі

        void CreateLights()
        {
            for (int i = 0; i < 14; i++)
            {
                var go = new GameObject("LampLight");
                go.transform.SetParent(transform, false);
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 28f;
                l.spotAngle = 125f;
                l.innerSpotAngle = 60f;
                l.color = new Color(1f, 0.78f, 0.5f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                lampLights.Add(l);
            }
            if (bike != null)
            {
                var go = new GameObject("Headlight");
                go.transform.SetParent(bike.transform, false);
                go.transform.localPosition = new Vector3(0f, 1.05f, 0.8f);
                go.transform.localRotation = Quaternion.Euler(9f, 0f, 0f);
                headlight = go.AddComponent<Light>();
                headlight.type = LightType.Spot;
                headlight.range = 55f;
                headlight.spotAngle = 62f;
                headlight.innerSpotAngle = 30f;
                headlight.color = new Color(1f, 0.96f, 0.88f);
                headlight.shadows = LightShadows.None;
                headlight.enabled = false;
            }
        }

        readonly List<(float d, Vector3 p)> nearLamps = new List<(float, Vector3)>();

        /// <summary>Справжнє світло — лише в найближчих до камери ліхтарях (решта просто світяться).</summary>
        void PlaceLampLights()
        {
            var cam = Camera.main;
            bool on = lampsOn > 0.03f && cam != null && lampPositions != null;
            nearLamps.Clear();
            if (on)
            {
                Vector3 c = cam.transform.position;
                foreach (var p in lampPositions)
                {
                    float d = (p - c).sqrMagnitude;
                    if (d < 140f * 140f) nearLamps.Add((d, p));
                }
                nearLamps.Sort((a, b) => a.d.CompareTo(b.d));
            }
            for (int i = 0; i < lampLights.Count; i++)
            {
                var l = lampLights[i];
                if (i < nearLamps.Count)
                {
                    l.transform.position = nearLamps[i].p + Vector3.down * 0.3f;
                    l.intensity = 32f * lampsOn;
                    l.enabled = true;
                }
                else l.enabled = false;
            }
        }

        // ------------------------------------------------------------ Матеріали

        static readonly HashSet<string> WetNames = new HashSet<string> { "Asphalt", "Sidewalk", "Curb", "RoadMark", "LineWhite", "LineYellow", "Concrete", "concrete_pavement" };
        static readonly HashSet<string> GlowNames = new HashSet<string> { "CarHeadlight", "CarTaillight", "HeadlightLens", "street_lamp_02_bulb" };

        /// <summary>Частка світла вдень для вікон/вітрин/вивісок; −1 — не з цієї групи.</summary>
        static float EveningDayFraction(string n) =>
            n.StartsWith("WindowLit") || n.StartsWith("TowerGlassLit") ? 0f :
            n.StartsWith("ShopWindow") ? 0.3f :
            n.StartsWith("Sign") ? 0.45f : -1f;

        // ------------------------------------------------------------ Відблиски неба

        /// <summary>
        /// Відблиски (мокрий асфальт, скло, машини) беруться з кубічної карти неба. Фото-панорама — денна,
        /// тож на заході й уночі дорога відбивала б блакитне небо. Тут раз на секунду малюємо маленьку карту
        /// в кольорах поточного неба (горизонт, зеніт, сяйво сонця) і підставляємо її замість панорами.
        /// </summary>
        void UpdateSkyReflection(Color zen, Color hor, Color ground, Vector3 toSun, Color glow, bool useHdri)
        {
            if (origReflection == null) origReflection = RenderSettings.customReflectionTexture;
            if (useHdri && origReflection != null)
            {
                if (RenderSettings.customReflectionTexture != origReflection) RenderSettings.customReflectionTexture = origReflection;
                return;
            }
            const int n = 32;
            if (skyReflection == null)
            {
                skyReflection = new Cubemap(n, TextureFormat.RGBAHalf, true) { name = "SkyReflection (день-ніч)" };
                skyPixels = new Color[n * n];
            }
            for (int f = 0; f < 6; f++)
            {
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    Vector3 d = f switch
                    {
                        0 => new Vector3(1f, -v, -u),
                        1 => new Vector3(-1f, -v, u),
                        2 => new Vector3(u, 1f, v),
                        3 => new Vector3(u, -1f, -v),
                        4 => new Vector3(u, -v, 1f),
                        _ => new Vector3(-u, -v, -1f),
                    };
                    d.Normalize();
                    Color c = d.y >= 0f ? Color.Lerp(hor, zen, Mathf.Sqrt(d.y)) : Color.Lerp(hor * 0.55f, ground, Mathf.Sqrt(-d.y));
                    float s = Mathf.Max(0f, Vector3.Dot(d, toSun));
                    c += glow * (Mathf.Pow(s, 6f) * 1.2f + Mathf.Pow(s, 64f) * 4f) * Mathf.Clamp01(1f - Mathf.Abs(d.y) * 1.5f);
                    skyPixels[y * n + x] = c;
                }
                skyReflection.SetPixels(skyPixels, (CubemapFace)f);
            }
            skyReflection.Apply(true);
            if (RenderSettings.customReflectionTexture != skyReflection) RenderSettings.customReflectionTexture = skyReflection;
        }

        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();

        /// <summary>
        /// Матеріали дороги (мокнуть), фар і ламп (світяться) замінюємо на копії й далі міняємо лише їх:
        /// у редакторі спільні матеріали — це файли проєкту, і зміни в грі лишились би в них.
        /// </summary>
        void CollectMaterials()
        {
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (copies.TryGetValue(m, out var known))
                    {
                        mats[i] = known;
                        changed = true;
                        continue;
                    }
                    string n = m.name;
                    bool wet = (WetNames.Contains(n) || n.Contains("asphalt") || n.Contains("Asphalt")) && m.HasProperty(SmoothId) && m.HasProperty(BaseColorId);
                    bool glow = GlowNames.Contains(n) && m.HasProperty(EmissionId);
                    bool lamp = m == lampGlow;
                    float dayFrac = EveningDayFraction(n);
                    bool evening = dayFrac >= 0f && m.HasProperty(EmissionId);
                    if (!wet && !glow && !lamp && !evening) continue;
                    var copy = new Material(m) { name = n + " (день-ніч)" };
                    copies[m] = copy;
                    if (wet) wetMats.Add((copy, m.GetFloat(SmoothId), m.GetColor(BaseColorId), copy.IsKeywordEnabled(GlossMapKw)));
                    else if (glow) glowMats.Add((copy, m.GetColor(EmissionId), m.IsKeywordEnabled("_EMISSION")));
                    else if (evening)
                    {
                        copy.EnableKeyword("_EMISSION");
                        eveningMats.Add((copy, m.GetColor(EmissionId), dayFrac));
                    }
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            if (lampGlow != null)
            {
                lampGlowBase = lampGlow.GetColor(EmissionId);
                lampGlow = copies.TryGetValue(lampGlow, out var lg) ? lg : new Material(lampGlow);
            }
        }

        float appliedWet = -1f;

        void ApplyWet()
        {
            if (Mathf.Abs(Wet - appliedWet) < 0.01f) return;
            appliedWet = Wet;
            foreach (var (m, smooth, color, glossMap) in wetMats)
            {
                if (m == null) continue;
                // Мокре — темніше й блищить. Шорстка карта текстурованих матеріалів (асфальт, плитка) не дала б
                // блиску, тож коли мокро — вода «вкриває» її: рівна гладкість по всій поверхні.
                if (glossMap)
                {
                    bool cover = Wet > 0.3f;
                    if (cover) { m.DisableKeyword(GlossMapKw); m.SetFloat(MetallicId, 0f); }
                    else m.EnableKeyword(GlossMapKw);
                    m.SetFloat(SmoothId, cover ? Mathf.Lerp(0.5f, 0.93f, Mathf.InverseLerp(0.3f, 1f, Wet)) : smooth);
                }
                else m.SetFloat(SmoothId, Mathf.Lerp(smooth, smooth >= 0.85f ? 1f : 0.88f, Wet));
                Color c = color * Mathf.Lerp(1f, 0.55f, Wet);
                c.a = color.a;
                m.SetColor(BaseColorId, c);
            }
        }

        // ------------------------------------------------------------ Дощ

        void CreateRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            rain = go.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = 1.1f;
            main.startSpeed = 0f;
            main.startSize = 0.025f;
            main.startColor = new Color(0.78f, 0.82f, 0.88f, 0.4f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 9000;
            main.playOnAwake = false;
            var vel = rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.2f, -0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(-24f, -20f);
            vel.z = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 1f, 44f);
            var emission = rain.emission;
            emission.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.035f;
            r.lengthScale = 1f;
            r.sharedMaterial = rainMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            rain.Play();
        }

        void ApplyRain(float dt)
        {
            var cam = Camera.main;
            if (rain != null && cam != null)
            {
                Vector3 fwd = cam.transform.forward;
                fwd.y = 0f;
                rain.transform.position = cam.transform.position + Vector3.up * 13f + fwd.normalized * 8f;
                var em = rain.emission;
                em.rateOverTime = 8000f * Rain;
            }
            if (rainAudio != null)
            {
                rainAudio.volume = 0.5f * Rain;
                if (Rain > 0.01f && !rainAudio.isPlaying) rainAudio.Play();
                else if (Rain <= 0.01f && rainAudio.isPlaying) rainAudio.Stop();
            }

            // Гроза в сильний дощ: спалах, а за 1–3 с — грім.
            if (Rain > 0.75f && Time.time > nextThunder)
            {
                nextThunder = Time.time + Random.Range(18f, 45f);
                lightning = 1f;
                thunderDelay = Random.Range(0.8f, 2.8f);
            }
            if (thunderDelay > 0f)
            {
                thunderDelay -= dt;
                if (thunderDelay <= 0f && thunderAudio != null) thunderAudio.Play();
            }
        }

        // ------------------------------------------------------------ Звук

        void CreateAudio()
        {
            rainAudio = gameObject.AddComponent<AudioSource>();
            rainAudio.clip = MakeRainClip();
            rainAudio.loop = true;
            rainAudio.spatialBlend = 0f;
            rainAudio.volume = 0f;
            thunderAudio = gameObject.AddComponent<AudioSource>();
            thunderAudio.clip = MakeThunderClip();
            thunderAudio.spatialBlend = 0f;
            thunderAudio.volume = 0.8f;
        }

        /// <summary>Шум дощу: рожевий шум + дрібні «краплі», зациклено без шву.</summary>
        static AudioClip MakeRainClip()
        {
            const int rate = 44100;
            int n = rate * 4;
            var data = new float[n];
            var rng = new System.Random(7);
            float b0 = 0, b1 = 0, b2 = 0, hp = 0, prev = 0;
            for (int i = 0; i < n; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                b0 = 0.99765f * b0 + w * 0.099046f;
                b1 = 0.963f * b1 + w * 0.2965164f;
                b2 = 0.57f * b2 + w * 1.0526913f;
                float pink = (b0 + b1 + b2 + w * 0.1848f) * 0.11f;
                hp = 0.93f * (hp + pink - prev);   // прибираємо гул
                prev = pink;
                float drop = rng.NextDouble() < 0.0009 ? ((float)rng.NextDouble() - 0.5f) * 0.6f : 0f;
                data[i] = hp * 0.8f + drop;
            }
            // Плавний перехід кінця в початок.
            int fade = rate / 4;
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                data[i] = data[i] * t + data[n - fade + i] * (1f - t);
            }
            var clip = AudioClip.Create("Rain", n - fade, 1, rate, false);
            var trimmed = new float[n - fade];
            System.Array.Copy(data, trimmed, n - fade);
            clip.SetData(trimmed, 0);
            return clip;
        }

        /// <summary>Грім: низький шум, що наростає й повільно затихає.</summary>
        static AudioClip MakeThunderClip()
        {
            const int rate = 44100;
            int n = rate * 5;
            var data = new float[n];
            var rng = new System.Random(11);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp += (w - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                float env = Mathf.Clamp01(t / 0.15f) * Mathf.Exp(-t * 0.9f) * (0.7f + 0.3f * Mathf.Sin(t * 7f + Mathf.Sin(t * 3f)));
                data[i] = lp2 * 9f * env;
            }
            var clip = AudioClip.Create("Thunder", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
