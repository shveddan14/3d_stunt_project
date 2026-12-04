using UnityEngine;

namespace Stunt
{
    /// <summary>Налаштування гравця (гучність, підказки). Зберігаються в PlayerPrefs.</summary>
    public static class GameSettings
    {
        const string KeyVolume = "stunt.volume", KeyEngine = "stunt.engineVolume", KeyHints = "stunt.hints", KeyQuality = "stunt.quality";

        public static readonly string[] QualityNames = { "Низька", "Середня", "Висока" };

        /// <summary>Якість графіки: 0 — низька (швидко), 1 — середня, 2 — висока.</summary>
        public static int Quality
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyQuality, 1), 0, 2);
            set { PlayerPrefs.SetInt(KeyQuality, Mathf.Clamp(value, 0, 2)); ApplyQuality(); }
        }

        /// <summary>Тіні, згладжування, роздільність рендеру, деталізація на відстані.</summary>
        public static void ApplyQuality()
        {
            int q = Quality;
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (rp != null)
            {
                rp.shadowDistance = q == 0 ? 45f : q == 1 ? 75f : 110f;
                rp.shadowCascadeCount = q == 0 ? 2 : 4;
                rp.msaaSampleCount = q == 0 ? 1 : q == 1 ? 2 : 4;
                rp.renderScale = q == 0 ? 0.75f : 1f;
            }
            QualitySettings.lodBias = q == 0 ? 0.6f : q == 1 ? 1f : 1.6f;
            var cam = Camera.main;
            if (cam != null) cam.farClipPlane = q == 0 ? 350f : q == 1 ? 550f : 750f;
        }

        public static readonly string[] TimeNames = { "Цикл", "Ранок", "День", "Захід", "Ніч" };
        public static readonly string[] WeatherNames = { "Змінна", "Ясно", "Хмарно", "Дощ", "Після дощу" };

        /// <summary>Час доби: 0 — день іде сам (цикл), 1 — ранок, 2 — день, 3 — захід, 4 — ніч.</summary>
        public static int TimeMode
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("stunt.time", 0), 0, TimeNames.Length - 1);
            set => PlayerPrefs.SetInt("stunt.time", Mathf.Clamp(value, 0, TimeNames.Length - 1));
        }

        /// <summary>Погода: 0 — змінюється сама, 1 — ясно, 2 — хмарно, 3 — дощ, 4 — після дощу (мокро, без дощу).</summary>
        public static int WeatherMode
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("stunt.weather", 0), 0, WeatherNames.Length - 1);
            set => PlayerPrefs.SetInt("stunt.weather", Mathf.Clamp(value, 0, WeatherNames.Length - 1));
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat(KeyVolume, 1f);
            set { PlayerPrefs.SetFloat(KeyVolume, Mathf.Clamp01(value)); AudioListener.volume = Mathf.Clamp01(value); }
        }

        public static float EngineVolume
        {
            get => PlayerPrefs.GetFloat(KeyEngine, 0.8f);
            set => PlayerPrefs.SetFloat(KeyEngine, Mathf.Clamp01(value));
        }

        public static bool Hints
        {
            get => PlayerPrefs.GetInt(KeyHints, 1) == 1;
            set => PlayerPrefs.SetInt(KeyHints, value ? 1 : 0);
        }

        public static void Apply()
        {
            AudioListener.volume = Volume;
            ApplyQuality();
        }
        public static void Save() => PlayerPrefs.Save();
    }
}
