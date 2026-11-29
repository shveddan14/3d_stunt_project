using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Замір швидкості в готовій грі: запуск з аргументом -benchmark переносить у місто (навіть закрите),
    /// 20 секунд рахує кадри, пише результат у лог (Player.log) і закриває гру.
    /// На прогрес гравця це не впливає.
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-benchmark") < 0) return;
            new GameObject("Benchmark").AddComponent<Benchmark>();
        }

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int qi = System.Array.IndexOf(args, "-quality");
            int oldQuality = GameSettings.Quality;
            if (qi >= 0 && qi + 1 < args.Length && int.TryParse(args[qi + 1], out int q)) GameSettings.Quality = q;
            yield return new WaitForSecondsRealtime(2f);
            var menu = FindFirstObjectByType<MainMenu>();
            if (menu != null) menu.CloseMenu();
            var spawns = FindFirstObjectByType<SpawnSelector>();
            int prevSpawn = spawns != null ? spawns.Current : 0;
            if (spawns != null) spawns.Select(1, remember: false);
            yield return new WaitForSecondsRealtime(3f);

            var frames = new List<float>();
            float t = 0f;
            while (t < 20f)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime);
                t += Time.unscaledDeltaTime;
            }
            frames.Sort();
            float avg = frames.Count / t;
            float low = 1f / frames[Mathf.Clamp(Mathf.FloorToInt(frames.Count * 0.99f), 0, frames.Count - 1)];
            Debug.Log($"[Benchmark] {Screen.width}x{Screen.height} якість={GameSettings.QualityNames[GameSettings.Quality]} " +
                      $"середній FPS={avg:0} найгірші 1%={low:0} кадрів={frames.Count}");
            if (spawns != null) spawns.Select(prevSpawn, remember: true);
            GameSettings.Quality = oldQuality;
            PlayerPrefs.Save();
            Application.Quit();
        }
    }
}
