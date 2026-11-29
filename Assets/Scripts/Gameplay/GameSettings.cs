using UnityEngine;

namespace Stunt
{
    /// <summary>Налаштування гравця (гучність, підказки). Зберігаються в PlayerPrefs.</summary>
    public static class GameSettings
    {
        const string KeyVolume = "stunt.volume", KeyEngine = "stunt.engineVolume", KeyHints = "stunt.hints";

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

        public static void Apply() => AudioListener.volume = Volume;
        public static void Save() => PlayerPrefs.Save();
    }
}
