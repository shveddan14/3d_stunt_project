using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Мультиплеєрні сесії: створити гру (отримати код для друзів), увійти за кодом, список відкритих ігор, вийти.
    /// Сесія сама піднімає мережу (з'єднання через сервери Unity, без відкриття портів) і спавнить NetRider кожному.
    /// </summary>
    public class NetSession : MonoBehaviour
    {
        public static NetSession Instance { get; private set; }

        public const int MaxPlayers = 8;
        const string SessionType = "stunt-freeroam";

        public ISession Current { get; private set; }
        public bool InSession => Current != null;
        public bool Busy { get; private set; }
        public string Message { get; private set; }
        public bool MessageIsError { get; private set; }
        public List<ISessionInfo> Found { get; private set; } = new List<ISessionInfo>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("NetSession");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetSession>();
        }

        /// <summary>Тест: запуск гри з «-join КОД» сам заходить у гру за кодом і закриває меню.</summary>
        System.Collections.IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-join");
            if (i < 0 || i + 1 >= args.Length) yield break;
            float t = 0f;
            while ((Accounts.Instance == null || !Accounts.Instance.Online) && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            JoinByCode(args[i + 1]);
            while (Busy) yield return null;
            var menu = FindFirstObjectByType<MainMenu>();
            if (menu != null) menu.CloseMenu();
        }

        bool Ready()
        {
            if (Accounts.Instance != null && Accounts.Instance.Online) return true;
            Say("Немає зв'язку з сервером — мультиплеєр недоступний", true);
            return false;
        }

        void Say(string m, bool error = false)
        {
            Message = m;
            MessageIsError = error;
        }

        /// <summary>Створити гру: інші зможуть зайти за кодом або зі списку.</summary>
        public void Host(string displayName) => Run(async () =>
        {
            var options = new SessionOptions
            {
                Name = $"{displayName}",
                MaxPlayers = MaxPlayers,
                Type = SessionType,
            }.WithRelayNetwork();
            var s = await MultiplayerService.Instance.CreateSessionAsync(options);
            Attach(s);
            Debug.Log($"[Net] Створено гру {s.Id}, код {s.Code}");
            return $"Гру створено! Код для друзів: {s.Code}";
        });

        public void JoinByCode(string code) => Run(async () =>
        {
            var s = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant(),
                new JoinSessionOptions { Type = SessionType });
            Attach(s);
            Debug.Log($"[Net] Увійшов у гру {s.Id} за кодом");
            return $"Ти в грі «{s.Name}»";
        });

        public void JoinById(string id) => Run(async () =>
        {
            var s = await MultiplayerService.Instance.JoinSessionByIdAsync(id, new JoinSessionOptions { Type = SessionType });
            Attach(s);
            Debug.Log($"[Net] Увійшов у гру {s.Id}");
            return $"Ти в грі «{s.Name}»";
        });

        /// <summary>Оновити список відкритих ігор (з вільними місцями).</summary>
        public void Refresh() => Run(async () =>
        {
            var res = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions
            {
                Count = 20,
                FilterOptions = new List<FilterOption>
                {
                    new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater),
                },
                SortOptions = new List<SortOption> { new SortOption(SortOrder.Descending, SortField.CreationTime) },
            });
            Found = new List<ISessionInfo>(res.Sessions);
            return Found.Count == 0 ? "Відкритих ігор поки немає — створи свою!" : $"Знайдено ігор: {Found.Count}";
        }, quietBusy: true);

        public void Leave() => Run(async () =>
        {
            if (Current != null)
            {
                var s = Current;
                Current = null;
                await s.LeaveAsync();
            }
            return "Ти вийшов з мультиплеєра";
        });

        void Attach(ISession s)
        {
            Current = s;
            s.RemovedFromSession += () => { Current = null; Say("Гру завершено (хост вийшов)", true); };
            s.Deleted += () => { Current = null; Say("Гру завершено", true); };
        }

        async void Run(Func<Task<string>> action, bool quietBusy = false)
        {
            if (Busy || !Ready()) return;
            Busy = true;
            if (!quietBusy) Say("Зачекай…");
            try
            {
                Say(await action());
            }
            catch (SessionException e)
            {
                Debug.LogWarning("[Net] " + e);
                Say(Friendly(e.Error.ToString(), e.Message), true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Net] " + e);
                Say(Friendly("", e.Message), true);
            }
            finally
            {
                Busy = false;
            }
        }

        static string Friendly(string code, string msg)
        {
            string all = code + " " + msg;
            if (all.Contains("NotFound", StringComparison.OrdinalIgnoreCase) || all.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return "Гру з таким кодом не знайдено";
            if (all.Contains("Full", StringComparison.OrdinalIgnoreCase)) return "У цій грі вже немає вільних місць";
            if (all.Contains("AlreadyInSession", StringComparison.OrdinalIgnoreCase) || all.Contains("already", StringComparison.OrdinalIgnoreCase))
                return "Ти вже в грі — спершу вийди";
            return msg.Length > 140 ? msg.Substring(0, 140) + "…" : msg;
        }

        async void OnApplicationQuit()
        {
            if (Current != null)
            {
                try { await Current.LeaveAsync(); } catch { /* виходимо однаково */ }
            }
        }
    }
}
