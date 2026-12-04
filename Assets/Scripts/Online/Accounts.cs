using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudSave;
using Unity.Services.Core;
using Unity.Services.Leaderboards;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Акаунти гравців через Unity Gaming Services:
    ///  • на старті — вхід гостем (або тихий вхід у збережений акаунт);
    ///  • реєстрація (гостьовий прогрес переходить в акаунт), вхід, вихід, нікнейм;
    ///  • прогрес (бали, відкриті речі, кольори, рекорди) зберігається в хмарі (Cloud Save) і однаковий на Mac/Windows;
    ///  • рекорди відправляються в таблиці лідерів (найдовше вілі, найбільше комбо).
    /// Без інтернету чи без прив'язаного проєкту гра працює як раніше, локально.
    /// </summary>
    public class Accounts : MonoBehaviour
    {
        public static Accounts Instance { get; private set; }

        public const string BoardWheelie = "longest_wheelie";
        public const string BoardCombo = "best_combo";
        const string CloudKey = "progress";

        public bool Ready { get; private set; }
        public bool Busy { get; private set; }
        public bool Online => Ready && UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn;
        public bool IsGuest => string.IsNullOrEmpty(Username);
        public string Username { get; private set; }
        public string PlayerName => Online ? AuthenticationService.Instance.PlayerName : null;
        public string Status { get; private set; } = "Підключення…";
        public string LastError { get; private set; }

        string lastSynced;
        float syncTimer;
        double submittedWheelie = -1, submittedCombo = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("Accounts");
            DontDestroyOnLoad(go);
            go.AddComponent<Accounts>();
        }

        async void Awake()
        {
            Instance = this;
            try
            {
                await UnityServices.InitializeAsync();
                Debug.Log("[Accounts] Unity Services ініціалізовано");
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync(); // або тихо в збережений акаунт
                Ready = true;
                await RefreshInfo();
                Debug.Log($"[Accounts] Вхід: {AuthenticationService.Instance.PlayerId} ({(IsGuest ? "гість" : Username)})");
                await Pull();
            }
            catch (Exception e)
            {
                Status = "Офлайн — прогрес зберігається лише на цьому комп'ютері";
                LastError = e.Message;
                Debug.LogWarning("[Accounts] Офлайн: " + e.Message);
            }
        }

        void Update()
        {
            if (!Online || Busy) return;
            syncTimer += Time.unscaledDeltaTime;
            if (syncTimer < 10f) return;
            syncTimer = 0f;
            _ = Push();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && Online) _ = Push();
        }

        void OnApplicationQuit()
        {
            if (Online) _ = Push();
        }

        async Task RefreshInfo()
        {
            var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
            Username = info.Username;
            await AuthenticationService.Instance.GetPlayerNameAsync();
            Status = IsGuest ? "Граєш як гість" : $"Акаунт: {Username}";
        }

        // ------------------------------------------------------------ Акаунт

        /// <summary>Створити акаунт. Гість зберігає весь свій прогрес — він просто отримує логін і пароль.</summary>
        public void SignUp(string username, string password, string nickname) => Run(async () =>
        {
            if (Online && IsGuest)
                await AuthenticationService.Instance.AddUsernamePasswordAsync(username, password);
            else
            {
                if (Online) AuthenticationService.Instance.SignOut(true);
                await AuthenticationService.Instance.SignUpWithUsernamePasswordAsync(username, password);
            }
            Ready = true;
            if (!string.IsNullOrWhiteSpace(nickname)) await AuthenticationService.Instance.UpdatePlayerNameAsync(nickname.Trim());
            await RefreshInfo();
            await Push(force: true);
            return "Акаунт створено!";
        });

        /// <summary>Увійти в акаунт: прогрес береться з хмари.</summary>
        public void SignIn(string username, string password) => Run(async () =>
        {
            if (Online) { await Push(); AuthenticationService.Instance.SignOut(true); }
            await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(username, password);
            Ready = true;
            await RefreshInfo();
            Progress.ResetLocal();
            await Pull();
            return $"Вітаємо, {DisplayName}!";
        });

        /// <summary>Вийти: прогрес лишається в акаунті, на цьому комп'ютері починається новий гість.</summary>
        public void SignOut() => Run(async () =>
        {
            await Push(force: true);
            AuthenticationService.Instance.SignOut(true);
            Progress.ResetLocal();
            ReloadScoring();
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            await RefreshInfo();
            submittedWheelie = submittedCombo = -1;
            lastSynced = null;
            return "Ти вийшов з акаунта";
        });

        public void SetNickname(string nickname) => Run(async () =>
        {
            await AuthenticationService.Instance.UpdatePlayerNameAsync(nickname.Trim());
            return "Нік змінено: " + DisplayName;
        });

        /// <summary>Нік без службового «#1234», який додає сервіс.</summary>
        public string DisplayName => CleanName(PlayerName) ?? (IsGuest ? "Гість" : Username);

        public static string CleanName(string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            int hash = n.LastIndexOf('#');
            return hash > 0 ? n.Substring(0, hash) : n;
        }

        async void Run(Func<Task<string>> action)
        {
            if (Busy) return;
            Busy = true;
            LastError = null;
            try
            {
                Status = await action();
            }
            catch (Exception e)
            {
                LastError = Friendly(e);
                Debug.LogWarning("[Accounts] " + e);
                try
                {
                    // Після невдалого входу лишаємось гостем, щоб гра працювала далі.
                    if (!AuthenticationService.Instance.IsSignedIn) { await AuthenticationService.Instance.SignInAnonymouslyAsync(); await RefreshInfo(); }
                }
                catch { /* офлайн */ }
            }
            finally
            {
                Busy = false;
            }
        }

        static string Friendly(Exception e)
        {
            string m = e.Message ?? "";
            if (e is AuthenticationException ae)
            {
                if (ae.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked || m.Contains("exist", StringComparison.OrdinalIgnoreCase))
                    return "Такий логін уже зайнятий";
                if (m.Contains("password", StringComparison.OrdinalIgnoreCase) && m.Contains("invalid", StringComparison.OrdinalIgnoreCase))
                    return "Неправильний логін або пароль";
            }
            if (m.Contains("WRONG_USERNAME_PASSWORD", StringComparison.OrdinalIgnoreCase) || m.Contains("Invalid username or password", StringComparison.OrdinalIgnoreCase))
                return "Неправильний логін або пароль";
            if (m.Contains("Password does not match requirements", StringComparison.OrdinalIgnoreCase))
                return "Пароль: 8–30 символів, велика й маленька літера, цифра і символ (напр. !)";
            if (m.Contains("Username does not match requirements", StringComparison.OrdinalIgnoreCase))
                return "Логін: 3–20 символів, лише латиниця, цифри і . - @ _";
            if (m.Contains("network", StringComparison.OrdinalIgnoreCase) || m.Contains("connect", StringComparison.OrdinalIgnoreCase))
                return "Немає зв'язку з сервером";
            return m.Length > 140 ? m.Substring(0, 140) + "…" : m;
        }

        // ------------------------------------------------------------ Хмарне збереження

        /// <summary>Завантажити прогрес з хмари. Якщо там порожньо — віддати туди локальний.</summary>
        async Task Pull()
        {
            var items = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { CloudKey });
            if (items.TryGetValue(CloudKey, out var item))
            {
                string json = item.Value.GetAsString();
                Progress.Import(json);
                lastSynced = Progress.Export();
                ReloadScoring();
                Debug.Log("[Accounts] Прогрес завантажено з хмари");
            }
            else
            {
                await Push(force: true);
                Debug.Log("[Accounts] У хмарі порожньо — збережено локальний прогрес");
            }
        }

        /// <summary>Зберегти прогрес у хмару (якщо змінився) і відправити нові рекорди.</summary>
        async Task Push(bool force = false)
        {
            if (!Online) return;
            string json = Progress.Export();
            if (force || json != lastSynced)
            {
                await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object> { { CloudKey, json } });
                lastSynced = json;
                Debug.Log("[Accounts] Прогрес збережено в хмару");
            }
            await SubmitRecords();
        }

        async Task SubmitRecords()
        {
            double wheelie = Math.Round(PlayerPrefs.GetFloat("stunt.bestDistance", 0f), 1);
            double combo = PlayerPrefs.GetInt("stunt.bestCombo", 0);
            try
            {
                if (wheelie > 0 && wheelie > submittedWheelie)
                {
                    await LeaderboardsService.Instance.AddPlayerScoreAsync(BoardWheelie, wheelie);
                    submittedWheelie = wheelie;
                }
                if (combo > 0 && combo > submittedCombo)
                {
                    await LeaderboardsService.Instance.AddPlayerScoreAsync(BoardCombo, combo);
                    submittedCombo = combo;
                }
            }
            catch (Exception e)
            {
                // Таблиці ще не створені на сервері — не заважаємо грі.
                Debug.LogWarning("[Accounts] Рекорд не відправлено: " + e.Message);
                submittedWheelie = Math.Max(submittedWheelie, wheelie);
                submittedCombo = Math.Max(submittedCombo, combo);
            }
        }

        /// <summary>Після зміни прогресу: оновити рекорди в грі, кольори, і пересісти з закритого транспорту/локації.</summary>
        static void ReloadScoring()
        {
            var s = FindFirstObjectByType<WheelieScoring>();
            if (s != null) s.ReloadRecords();
            var cos = FindFirstObjectByType<BikeCosmetics>();
            if (cos != null) cos.Apply();
            var bike = FindFirstObjectByType<WheelieBike>();
            if (bike != null && !Progress.VehicleUnlocked(bike.CurrentVehicle)) bike.SwitchVehicle(0);
            var spawns = FindFirstObjectByType<SpawnSelector>();
            if (spawns != null && !Progress.PlaceUnlocked(spawns.Current)) spawns.Select(0);
        }

        // ------------------------------------------------------------ Таблиці лідерів

        public struct Row
        {
            public int rank;
            public string name;
            public double score;
            public bool me;
        }

        /// <summary>Топ гравців і власне місце (може бути за межами топу).</summary>
        public async Task<(List<Row> top, Row? mine)> GetBoard(string id, int limit = 10)
        {
            var top = new List<Row>();
            Row? mine = null;
            if (!Online) return (top, null);
            await SubmitRecords();
            var page = await LeaderboardsService.Instance.GetScoresAsync(id, new GetScoresOptions { Limit = limit });
            string me = AuthenticationService.Instance.PlayerId;
            foreach (var e in page.Results)
                top.Add(new Row { rank = e.Rank + 1, name = CleanName(e.PlayerName), score = e.Score, me = e.PlayerId == me });
            try
            {
                var p = await LeaderboardsService.Instance.GetPlayerScoreAsync(id);
                mine = new Row { rank = p.Rank + 1, name = CleanName(p.PlayerName), score = p.Score, me = true };
            }
            catch (Exception) { /* ще немає результату */ }
            return (top, mine);
        }
    }
}
