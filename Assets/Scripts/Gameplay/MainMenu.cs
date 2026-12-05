using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Головне меню. Фон — сама гра: камера збоку дивиться на байк, піднятий у вілі, на вибраній локації.
    /// Зліва — назва, рядок «на чому і де катаєш», великі пункти (Їхати, Гараж, Налаштування, Як їздити)
    /// і пігулки локацій унизу. Гра на паузі, поки меню відкрите.
    ///
    /// Клавіатура: W/S або ↑↓ — пункт, A/D або ←→ — локація, Enter — вибрати, Esc — назад / в гру.
    /// Геймпад: хрестовина, A, B, Start.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        public WheelieBike bike;
        public SpawnSelector spawns;
        public FollowCamera followCam;
        public bool openOnStart = true;

        enum Page { Main, Garage, Tuning, Colors, Settings, Help, Leaders, Account, Multi }
        Page page;
        int sel;
        int garageSel;
        int ownedVehicle;
        string toast;
        bool toastGood;
        float toastTime;
        Camera cam;

        static readonly string[] Items = { "Їхати", "Мультиплеєр", "Гараж", "Рекорди", "Акаунт", "Налаштування", "Як їздити", "Вийти" };
        static readonly string[] VehicleWhere = { "на електросамокаті", "на пітбайку 125", "на електробайку Лайт",
            "на самокаті Дуал", "на пітбайку 190", "на електробайку Міні", "на електробайку Вольт" };
        static readonly string[] PlaceWhere = { "на парковці", "у місті", "у Східному місті", "у Північному місті", "у Західному місті", "у лісі" };

        float lastScale = -1f;
        Vector2 lastMouse;
        bool mouseMoved;
        GUIStyle title, subtitle, line, itemBig, item, pillText, header, body, bodyGrey, small, price, credits;

        void Start()
        {
            cam = followCam != null ? followCam.GetComponent<Camera>() : Camera.main;
            GameSettings.Apply();
            if (openOnStart) Open();
        }

        void OnDestroy()
        {
            if (IsOpen) SetPaused(false);
            IsOpen = false;
        }

        // ------------------------------------------------------------ Відкрити / закрити

        public void Open()
        {
            IsOpen = true;
            page = Page.Main;
            sel = 0;
            ownedVehicle = Mathf.Max(0, bike.CurrentVehicle);
            garageSel = ownedVehicle;
            SetPaused(true);
            if (followCam != null) followCam.enabled = false;
        }

        /// <summary>Закрити меню і повернутися в гру.</summary>
        public void CloseMenu() { if (IsOpen) Close(); }

        void Close()
        {
            // Дивились у гаражі закритий транспорт — повертаємось на свій.
            if (!Progress.VehicleUnlocked(bike.CurrentVehicle)) bike.SwitchVehicle(ownedVehicle);
            IsOpen = false;
            bike.ShowcasePitch = -1f;
            SetPaused(false);
            if (followCam != null)
            {
                followCam.enabled = true;
                followCam.Snap();
            }
        }

        static void SetPaused(bool paused)
        {
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }

        // ------------------------------------------------------------ Керування

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool esc = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (!IsOpen && (MapHUD.BigOpen || MapHUD.ConsumedEscThisFrame)) esc = false; // Esc закриває карту, а не відкриває меню
            if (!IsOpen)
            {
                if (esc) Open();
                return;
            }

            bool back = esc || (pad != null && pad.buttonEast.wasPressedThisFrame);
            bool up = Pressed(kb, Key.UpArrow, Key.W) || (pad != null && pad.dpad.up.wasPressedThisFrame);
            bool down = Pressed(kb, Key.DownArrow, Key.S) || (pad != null && pad.dpad.down.wasPressedThisFrame);
            bool left = Pressed(kb, Key.LeftArrow, Key.A) || (pad != null && pad.dpad.left.wasPressedThisFrame);
            bool right = Pressed(kb, Key.RightArrow, Key.D) || (pad != null && pad.dpad.right.wasPressedThisFrame);
            bool enter = Pressed(kb, Key.Enter, Key.NumpadEnter) || (pad != null && pad.buttonSouth.wasPressedThisFrame);

            switch (page)
            {
                case Page.Main:
                    if (up) sel = (sel + Items.Length - 1) % Items.Length;
                    if (down) sel = (sel + 1) % Items.Length;
                    if (left) StepPlace(-1);
                    if (right) StepPlace(1);
                    if (enter) Activate(sel);
                    else if (back) Close();
                    break;
                case Page.Garage:
                    if (left || right)
                    {
                        int n = Progress.VehicleOrder.Length, at = System.Array.IndexOf(Progress.VehicleOrder, garageSel);
                        PreviewVehicle(Progress.VehicleOrder[((at < 0 ? 0 : at) + (right ? 1 : n - 1)) % n]);
                    }
                    if (enter) VehicleAction(garageSel);
                    else if (back) page = Page.Main;
                    else if (Pressed(kb, Key.T, Key.T) && Progress.VehicleUnlocked(garageSel)) page = Page.Tuning;
                    else if (Pressed(kb, Key.C, Key.C) && Progress.VehicleUnlocked(garageSel)) page = Page.Colors;
                    break;
                case Page.Tuning:
                case Page.Colors:
                    if (back || enter) page = Page.Garage;
                    break;
                case Page.Account:
                case Page.Multi:
                    if (back) page = Page.Main; // Enter і літери — для полів вводу
                    break;
                default:
                    if (back || enter) page = Page.Main;
                    break;
            }
        }

        static bool Pressed(Keyboard kb, Key a, Key b) => kb != null && (kb[a].wasPressedThisFrame || kb[b].wasPressedThisFrame);

        void Activate(int i)
        {
            sel = i;
            switch (i)
            {
                case 0: Close(); break;
                case 1: page = Page.Multi; if (NetSession.Instance != null && !NetSession.Instance.InSession) NetSession.Instance.Refresh(); break;
                case 2: page = Page.Garage; garageSel = bike.CurrentVehicle; break;
                case 3: page = Page.Leaders; LoadBoards(); break;
                case 4: page = Page.Account; nick = Accounts.Instance != null ? Accounts.Instance.DisplayName : ""; break;
                case 5: page = Page.Settings; break;
                case 6: page = Page.Help; break;
                case 7:
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                    break;
            }
        }

        /// <summary>Наступна відкрита локація — і одразу переносимось туди (фон міняється).</summary>
        void StepPlace(int dir)
        {
            if (spawns == null) return;
            int n = Progress.Places.Length;
            for (int k = 1; k < n; k++)
            {
                int i = ((spawns.Current + dir * k) % n + n) % n;
                if (!Progress.PlaceUnlocked(i)) continue;
                spawns.Select(i);
                return;
            }
            Toast("Інші локації ще закриті", false);
        }

        void PlaceClicked(int i)
        {
            if (spawns == null || i == spawns.Current) return;
            var place = Progress.Places[i];
            if (!Progress.IsUnlocked(place))
            {
                if (!Progress.TryUnlock(place))
                {
                    Toast($"{place.name}: треба ще {Progress.Money(place.price - Progress.Credits)}", false);
                    return;
                }
                Toast($"Відкрито: {place.name}!", true);
            }
            spawns.Select(i);
        }

        void PreviewVehicle(int i)
        {
            garageSel = i;
            bike.SwitchVehicle(i); // видно на фоні, навіть закритий
            if (Progress.VehicleUnlocked(i)) ownedVehicle = i;
        }

        void VehicleAction(int i)
        {
            var v = Progress.Vehicles[i];
            if (Progress.IsUnlocked(v)) { Close(); return; }
            if (Progress.TryUnlock(v))
            {
                ownedVehicle = i;
                Toast($"Відкрито: {v.name}!", true);
            }
            else Toast($"Треба ще {Progress.Money(v.price - Progress.Credits)}", false);
        }

        void Toast(string text, bool good)
        {
            toast = text;
            toastGood = good;
            toastTime = Time.unscaledTime;
        }

        // ------------------------------------------------------------ Камера-вітрина

        void LateUpdate()
        {
            if (!IsOpen || cam == null || bike == null) return;
            bike.ShowcasePitch = Mathf.Min(bike.profile.balancePoint * 0.62f, 46f);

            float t = Time.unscaledTime;
            Vector3 bp = bike.transform.position;
            Quaternion yawRot = Quaternion.Euler(0f, bike.Heading, 0f);
            Vector3 right = yawRot * Vector3.right;
            // Збоку справа від байка, трохи спереду, з повільним погойдуванням.
            Vector3 dir = Quaternion.AngleAxis(-14f + Mathf.Sin(t * 0.22f) * 7f, Vector3.up) * right;
            Vector3 camPos = bp + dir * 5.6f + Vector3.up * 1.15f;
            Quaternion rot = Quaternion.LookRotation(bp + Vector3.up * 1.15f - camPos, Vector3.up);
            camPos -= rot * Vector3.right * 2.4f; // байк — у правій половині екрана
            cam.transform.SetPositionAndRotation(camPos, rot);
        }

        // ------------------------------------------------------------ Малювання

        void BuildStyles(float s)
        {
            lastScale = s;
            title = UiKit.Style(UiKit.Heavy, 104 * s, Color.white, UiKit.HeavyFS);
            subtitle = UiKit.Style(UiKit.Heavy, 46 * s, UiKit.Red, UiKit.HeavyFS);
            line = UiKit.Style(UiKit.Body, 30 * s, UiKit.Grey);
            itemBig = UiKit.Style(UiKit.Heavy, 66 * s, Color.white, UiKit.HeavyFS);
            item = UiKit.Style(UiKit.Heavy, 40 * s, Color.white, UiKit.HeavyFS);
            pillText = UiKit.Style(UiKit.Body, 22 * s, Color.white, FontStyle.Normal, TextAnchor.MiddleCenter);
            header = UiKit.Style(UiKit.Heavy, 30 * s, Color.white, UiKit.HeavyFS);
            body = UiKit.Style(UiKit.Body, 22 * s, Color.white);
            body.wordWrap = true;
            bodyGrey = UiKit.Style(UiKit.Body, 22 * s, UiKit.Grey);
            bodyGrey.wordWrap = true;
            small = UiKit.Style(UiKit.Body, 18 * s, UiKit.Grey);
            price = UiKit.Style(UiKit.Body, 17 * s, Color.white, FontStyle.Bold, TextAnchor.UpperCenter);
            credits = UiKit.Style(UiKit.Heavy, 24 * s, UiKit.Gold, UiKit.HeavyFS, TextAnchor.MiddleCenter);
        }

        void OnGUI()
        {
            if (!IsOpen || bike == null) return;
            float s = Mathf.Max(0.55f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || title == null) BuildStyles(s);

            // Наведення мишкою — лише коли її справді рухали (щоб не заважати клавіатурі).
            if (Event.current.type == EventType.Repaint)
            {
                Vector2 m = Event.current.mousePosition;
                mouseMoved = (m - lastMouse).sqrMagnitude > 1f;
                lastMouse = m;
            }

            UiKit.Vignette(0.62f);
            float x = 150 * s, y = 70 * s;

            // Назва гри.
            UiKit.Chrome(new Rect(x, y, 900 * s, 120 * s), "3D STUNT", title, s);
            y += 112 * s;
            UiKit.Shadowed(new Rect(x + 4 * s, y, 900 * s, 60 * s), "ВІЛІ НА ВУЛИЦЯХ", subtitle, s);
            y += 62 * s;
            UiKit.Fill(new Rect(x + 4 * s, y, 600 * s, 6 * s), UiKit.Red);
            y += 26 * s;

            // Бали — праворуч угорі.
            string cr = $"{Progress.Money(Progress.Credits)}   ·   майстерність {StuntSkill.Level}";
            float cw = UiKit.PillWidth(cr, credits, s) + 10 * s;
            var crRect = new Rect(Screen.width - cw - 60 * s, 60 * s, cw, 56 * s);
            UiKit.PillFill(crRect, UiKit.PillDark);
            UiKit.PillOutline(crRect, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.5f));
            GUI.Label(crRect, cr, credits);
            var acc = Accounts.Instance;
            if (acc != null)
            {
                string who = acc.Online ? (acc.IsGuest ? $"Гість · {acc.DisplayName}" : acc.DisplayName) : "Офлайн";
                float ww = UiKit.PillWidth(who, pillText, s);
                var wr = new Rect(crRect.x - ww - 14 * s, crRect.y + 3 * s, ww, 50 * s);
                if (UiKit.Pill(wr, who, pillText, false, !acc.Online)) { page = Page.Account; nick = acc.DisplayName; }
            }

            switch (page)
            {
                case Page.Main: DrawMain(x, y, s); break;
                case Page.Garage: DrawGarage(x, y, s); break;
                case Page.Tuning: DrawTuning(x, y, s); break;
                case Page.Colors: DrawPartColors(x, y, s); break;
                case Page.Settings: DrawSettings(x, y, s); break;
                case Page.Help: DrawHelp(x, y, s); break;
                case Page.Leaders: DrawLeaders(x, y, s); break;
                case Page.Account: DrawAccount(x, y, s); break;
                case Page.Multi: DrawMulti(x, y, s); break;
            }

            if (toast != null && Time.unscaledTime - toastTime < 2.8f)
            {
                var st = UiKit.Style(UiKit.Heavy, 28 * s, toastGood ? UiKit.Green : UiKit.Gold, UiKit.HeavyFS, TextAnchor.MiddleCenter);
                UiKit.Shadowed(new Rect(0, Screen.height - 70 * s, Screen.width, 40 * s), toast, st, s);
            }
        }

        string Where()
        {
            int v = Mathf.Clamp(bike.CurrentVehicle, 0, VehicleWhere.Length - 1);
            int p = spawns != null ? Mathf.Clamp(spawns.Current, 0, PlaceWhere.Length - 1) : 0;
            return $"Катаєш <color=#ffffff><b>{VehicleWhere[v]}</b></color> <color=#ffffff><b>{PlaceWhere[p]}</b></color>";
        }

        void DrawMain(float x, float y, float s)
        {
            UiKit.Shadowed(new Rect(x + 4 * s, y, 1000 * s, 40 * s), Where(), line, s);
            y += 66 * s;

            for (int i = 0; i < Items.Length; i++)
            {
                bool big = i == sel;
                var st = big ? itemBig : item;
                float h = big ? 84 * s : 56 * s;
                var r = new Rect(x, y, st.CalcSize(new GUIContent(Items[i])).x + 20 * s, h);
                if (mouseMoved && r.Contains(Event.current.mousePosition)) sel = i;
                if (big) UiKit.Chrome(r, Items[i], st, s);
                else UiKit.Shadowed(r, Items[i], st, s);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Activate(i);
                y += h;
            }

            // Локації — пігулки внизу.
            y += 26 * s;
            float px = x;
            for (int i = 0; i < Progress.Places.Length; i++)
            {
                var place = Progress.Places[i];
                bool unlocked = Progress.IsUnlocked(place);
                string label = unlocked ? place.name : $"{place.name} · {Progress.Money(place.price)}";
                float w = UiKit.PillWidth(label, pillText, s);
                if (px + w > x + 860 * s && px > x) { px = x; y += 60 * s; }
                var r = new Rect(px, y, w, 50 * s);
                bool current = spawns != null && spawns.Current == i;
                if (UiKit.Pill(r, label, pillText, current, !unlocked)) PlaceClicked(i);
                px += w + 14 * s;
            }
            GUI.Label(new Rect(x + 4 * s, y + 66 * s, 900 * s, 30 * s), "↑↓ пункт     ←→ локація     Enter — вибрати     Esc — в гру", small);
        }

        void DrawGarage(float x, float y, float s)
        {
            UiKit.Chrome(new Rect(x, y, 600 * s, 84 * s), "Гараж", itemBig, s);
            y += 96 * s;

            // Транспорт — пігулки в порядку самокати → пітбайки → електробайки, з переносом рядка; вибраний видно на фоні.
            float px = x, maxX = x + 760 * s;
            foreach (int i in Progress.VehicleOrder)
            {
                var v = Progress.Vehicles[i];
                float w = UiKit.PillWidth(v.name, pillText, s);
                if (px + w > maxX && px > x) { px = x; y += 54 * s; }
                if (UiKit.Pill(new Rect(px, y, w, 44 * s), v.name, pillText, garageSel == i, !Progress.IsUnlocked(v)))
                    PreviewVehicle(i);
                px += w + 12 * s;
            }
            y += 58 * s;

            var veh = Progress.Vehicles[garageSel];
            GUI.Label(new Rect(x + 4 * s, y, 640 * s, 60 * s), veh.info, bodyGrey);
            y += 62 * s;

            // Головна кнопка: їхати / відкрити / скільки бракує.
            bool unlocked = Progress.IsUnlocked(veh);
            int need = veh.price - Progress.Credits;
            string action = unlocked ? "Їхати на ньому" : need <= 0 ? $"Відкрити за {Progress.Money(veh.price)}" : $"Закрито · треба ще {Progress.Money(need)}";
            var hs = new GUIStyle(header) { alignment = TextAnchor.MiddleCenter };
            var ar = new Rect(x, y, UiKit.PillWidth(action, hs, s) + 30 * s, 64 * s);
            bool hover = ar.Contains(Event.current.mousePosition);
            Color fill = unlocked ? UiKit.Red : need <= 0 ? UiKit.Gold : new Color(0.25f, 0.25f, 0.27f, 0.85f);
            if (hover && (unlocked || need <= 0)) fill = Color.Lerp(fill, Color.white, 0.15f);
            UiKit.PillFill(ar, fill);
            hs.normal.textColor = !unlocked && need <= 0 ? new Color(0.1f, 0.08f, 0.02f) : Color.white;
            GUI.Label(ar, action, hs);
            if (GUI.Button(ar, GUIContent.none, GUIStyle.none)) VehicleAction(garageSel);
            if (unlocked)
            {
                string tl = "Тюнінг двигуна ›";
                var tr = new Rect(ar.xMax + 16 * s, ar.y + 10 * s, UiKit.PillWidth(tl, pillText, s), 44 * s);
                if (UiKit.Pill(tr, tl, pillText, false)) page = Page.Tuning;
                string cl = "Кольори деталей ›";
                var cr = new Rect(tr.xMax + 12 * s, tr.y, UiKit.PillWidth(cl, pillText, s), 44 * s);
                if (UiKit.Pill(cr, cl, pillText, false)) page = Page.Colors;
            }
            y += 92 * s;

            // Кольори.
            var cos = bike.GetComponent<BikeCosmetics>();
            int c = Progress.Paint;
            if (Swatches(x, ref y, s, "Фарба рами", Progress.Paints, ref c)) { Progress.Paint = c; if (cos) cos.Apply(); }
            c = Progress.Helmet;
            if (Swatches(x, ref y, s, "Шолом", Progress.Helmets, ref c)) { Progress.Helmet = c; if (cos) cos.Apply(); }
            c = Progress.Jacket;
            if (Swatches(x, ref y, s, "Худі", Progress.Jackets, ref c)) { Progress.Jacket = c; if (cos) cos.Apply(); }

            BackHint(x, y, s, "←→ транспорт     Enter — їхати / відкрити     T — тюнінг     C — кольори     Esc — назад");
        }

        /// <summary>Тюнінг вибраного транспорту: двигун і стейджі (бензин) або мотор і контролер (електро).</summary>
        void DrawTuning(float x, float y, float s)
        {
            int v = garageSel;
            var veh = Progress.Vehicles[v];
            var baseProfile = bike.vehicles != null && v < bike.vehicles.Length ? bike.vehicles[v].profile : bike.profile;
            UiKit.Chrome(new Rect(x, y, 760 * s, 84 * s), "Тюнінг", itemBig, s);
            y += 96 * s;
            bool petrol = baseProfile.engineKind == EngineKind.Petrol;
            GUI.Label(new Rect(x + 4 * s, y, 760 * s, 40 * s), veh.name + (petrol ? " · бензин" : " · електро"), header);
            y += 50 * s;

            // Характеристики: заводські → з тюнінгом.
            Tuning.Combine(baseProfile.engineKind, v, out float pw, out float tp, out float pu, out _, out _);
            float topK = baseProfile.maxSpeedKmh * tp;
            StatBar(x, ref y, s, "Макс. швидкість", baseProfile.maxSpeedKmh, topK, 130f, $"{topK:0} км/год");
            StatBar(x, ref y, s, "Тяга / розгін", baseProfile.maxAccel, baseProfile.maxAccel * pw, 16f, $"+{(pw - 1f) * 100f:0}%");
            StatBar(x, ref y, s, "Ривок колеса", baseProfile.popImpulse, baseProfile.popImpulse * pu, 220f, $"+{(pu - 1f) * 100f:0}%");
            y += 14 * s;

            var groups = Tuning.GroupsFor(baseProfile.engineKind);
            for (int gi = 0; gi < groups.Length; gi++)
            {
                var g = groups[gi];
                GUI.Label(new Rect(x + 4 * s, y, 500 * s, 36 * s), g.title, header);
                y += 42 * s;
                int eq = Tuning.Equipped(g, v);
                float px = x;
                int hover = -1;
                for (int i = 0; i < g.parts.Length; i++)
                {
                    var part = g.parts[i];
                    bool owned = Tuning.Owned(part, g, v);
                    int pr = Tuning.Price(part, v);
                    string label = owned ? part.name : $"{part.name} · {Progress.Money(pr)}";
                    float w = UiKit.PillWidth(label, pillText, s);
                    var r = new Rect(px, y, w, 44 * s);
                    if (r.Contains(Event.current.mousePosition)) hover = i;
                    if (UiKit.Pill(r, label, pillText, eq == i, !owned))
                    {
                        if (owned) Tuning.Equip(g, v, i);
                        else if (Progress.TryUnlock(Tuning.Item(part, g, v)))
                        {
                            Tuning.Equip(g, v, i);
                            Toast($"Встановлено: {g.title.ToLower()} «{part.name}»!", true);
                        }
                        else { Toast($"«{part.name}»: треба ще {Progress.Money(pr - Progress.Credits)}", false); continue; }
                        if (v == bike.CurrentVehicle) bike.RefreshTuning();
                    }
                    px += w + 12 * s;
                }
                y += 52 * s;
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 56 * s), g.parts[hover >= 0 ? hover : eq].info, bodyGrey);
                y += 56 * s;
            }

            var back = new Rect(x, y + 6 * s, UiKit.PillWidth("‹ Гараж", pillText, s), 50 * s);
            if (UiKit.Pill(back, "‹ Гараж", pillText, false)) page = Page.Garage;
            GUI.Label(new Rect(back.xMax + 20 * s, back.y + 14 * s, 800 * s, 30 * s), "Клік — купити / встановити     Esc — назад у гараж", small);
        }

        /// <summary>Кольори окремих деталей (диски, вилка, пружина, сидіння) — лише ті, що є на вибраному транспорті.</summary>
        void DrawPartColors(float x, float y, float s)
        {
            int v = garageSel;
            var cos = bike.GetComponent<BikeCosmetics>();
            UiKit.Chrome(new Rect(x, y, 760 * s, 84 * s), "Кольори деталей", itemBig, s);
            y += 96 * s;
            GUI.Label(new Rect(x + 4 * s, y, 760 * s, 40 * s), Progress.Vehicles[v].name, header);
            y += 50 * s;
            int shown = 0;
            for (int g = 0; g < Progress.PartColors.Length; g++)
            {
                if (cos != null && !cos.HasPart(g, v)) continue;
                var grp = Progress.PartColors[g];
                int c = Progress.GetPartColor(g);
                if (Swatches(x, ref y, s, grp.title, grp.colors, ref c)) { Progress.SetPartColor(g, c); if (cos) cos.Apply(); }
                y -= 8 * s;
                shown++;
            }
            if (shown == 0)
            {
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 40 * s), "На цьому транспорті нема деталей для фарбування.", bodyGrey);
                y += 50 * s;
            }
            var back = new Rect(x, y + 6 * s, UiKit.PillWidth("‹ Гараж", pillText, s), 50 * s);
            if (UiKit.Pill(back, "‹ Гараж", pillText, false)) page = Page.Garage;
            GUI.Label(new Rect(back.xMax + 20 * s, back.y + 14 * s, 800 * s, 30 * s), "Клік — купити / вибрати колір (діє на всі байки)     Esc — назад", small);
        }

        /// <summary>Смужка характеристики: сіре — заводське, червоне — приріст від тюнінгу.</summary>
        void StatBar(float x, ref float y, float s, string label, float stock, float tuned, float max, string value)
        {
            GUI.Label(new Rect(x + 4 * s, y, 260 * s, 30 * s), label, bodyGrey);
            float bx = x + 270 * s, bw = 380 * s, bh = 12 * s, by = y + 10 * s;
            UiKit.PillFill(new Rect(bx, by, bw, bh), new Color(1f, 1f, 1f, 0.12f));
            float t = Mathf.Clamp01(tuned / max), st = Mathf.Clamp01(stock / max);
            UiKit.PillFill(new Rect(bx, by, Mathf.Max(bh, bw * t), bh), UiKit.Red);
            UiKit.PillFill(new Rect(bx, by, Mathf.Max(bh, bw * st), bh), new Color(0.85f, 0.85f, 0.87f));
            GUI.Label(new Rect(bx + bw + 16 * s, y, 200 * s, 30 * s), value, bodyGrey);
            y += 36 * s;
        }

        /// <summary>Ряд круглих кольорів. Клік по відкритому — вибрати, по закритому — купити.</summary>
        bool Swatches(float x, ref float y, float s, string label, ShopItem[] items, ref int selected)
        {
            GUI.Label(new Rect(x + 4 * s, y, 400 * s, 36 * s), label, header);
            y += 40 * s;
            float size = 46 * s, gap = 26 * s;
            bool changed = false;
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                var r = new Rect(x + 4 * s + i * (size + gap), y, size, size);
                bool unlocked = Progress.IsUnlocked(it);
                if (i == selected) UiKit.PillFill(new Rect(r.x - 5 * s, r.y - 5 * s, r.width + 10 * s, r.height + 10 * s), Color.white);
                Color col = it.color.a > 0f ? it.color : new Color(0.95f, 0.45f, 0.08f);
                UiKit.PillFill(r, unlocked ? col : Color.Lerp(col, new Color(0.1f, 0.1f, 0.1f), 0.6f));
                if (!unlocked) UiKit.PillOutline(r, new Color(1f, 1f, 1f, 0.35f));
                if (it.color.a <= 0f) GUI.Label(r, "завод", UiKit.Style(UiKit.Body, 13 * s, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter));

                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    if (unlocked) { selected = i; changed = true; }
                    else if (Progress.TryUnlock(it)) { selected = i; changed = true; Toast($"Відкрито: {label.ToLower()} «{it.name}»!", true); }
                    else Toast($"«{it.name}»: треба ще {Progress.Money(it.price - Progress.Credits)}", false);
                }
                var ps = new GUIStyle(price);
                ps.normal.textColor = unlocked ? new Color(1f, 1f, 1f, 0.75f) : UiKit.Gold;
                GUI.Label(new Rect(r.x - gap * 0.5f, r.yMax + 6 * s, size + gap, 22 * s), unlocked ? it.name : Progress.Money(it.price), ps);
            }
            y += size + 34 * s;
            return changed;
        }

        void DrawSettings(float x, float y, float s)
        {
            UiKit.Chrome(new Rect(x, y, 800 * s, 84 * s), "Налаштування", itemBig, s);
            y += 110 * s;

            float v = Slider(x, ref y, s, "Загальна гучність", GameSettings.Volume, 1);
            if (!Mathf.Approximately(v, GameSettings.Volume)) GameSettings.Volume = v;
            v = Slider(x, ref y, s, "Звук мотора", GameSettings.EngineVolume, 2);
            if (!Mathf.Approximately(v, GameSettings.EngineVolume)) GameSettings.EngineVolume = v;

            GUI.Label(new Rect(x + 4 * s, y, 500 * s, 36 * s), "Якість графіки", header);
            y += 46 * s;
            float qx = x;
            for (int qi = 0; qi < GameSettings.QualityNames.Length; qi++)
            {
                float qw = UiKit.PillWidth(GameSettings.QualityNames[qi], pillText, s);
                if (UiKit.Pill(new Rect(qx, y, qw, 50 * s), GameSettings.QualityNames[qi], pillText, GameSettings.Quality == qi)) GameSettings.Quality = qi;
                qx += qw + 14 * s;
            }
            y += 72 * s;

            PillRow(x, ref y, s, "Час доби", GameSettings.TimeNames, GameSettings.TimeMode, i => GameSettings.TimeMode = i);
            PillRow(x, ref y, s, "Погода", GameSettings.WeatherNames, GameSettings.WeatherMode, i => GameSettings.WeatherMode = i);

            GUI.Label(new Rect(x + 4 * s, y, 500 * s, 36 * s), "Підказки керування в грі", header);
            y += 46 * s;
            bool hints = GameSettings.Hints;
            float w1 = UiKit.PillWidth("Показувати", pillText, s), w2 = UiKit.PillWidth("Сховати", pillText, s);
            if (UiKit.Pill(new Rect(x, y, w1, 50 * s), "Показувати", pillText, hints)) GameSettings.Hints = true;
            if (UiKit.Pill(new Rect(x + w1 + 14 * s, y, w2, 50 * s), "Сховати", pillText, !hints)) GameSettings.Hints = false;
            y += 90 * s;

            if (Event.current.type == EventType.MouseUp) GameSettings.Save();
            BackHint(x, y, s, "Esc — назад");
        }

        void PillRow(float x, ref float y, float s, string title, string[] names, int current, System.Action<int> set)
        {
            GUI.Label(new Rect(x + 4 * s, y, 500 * s, 36 * s), title, header);
            y += 44 * s;
            float px = x;
            for (int i = 0; i < names.Length; i++)
            {
                float w = UiKit.PillWidth(names[i], pillText, s);
                if (UiKit.Pill(new Rect(px, y, w, 50 * s), names[i], pillText, current == i)) set(i);
                px += w + 14 * s;
            }
            y += 72 * s;
        }

        int dragging;

        float Slider(float x, ref float y, float s, string label, float value, int id)
        {
            GUI.Label(new Rect(x + 4 * s, y, 500 * s, 36 * s), label, header);
            GUI.Label(new Rect(x + 540 * s, y + 6 * s, 120 * s, 36 * s), $"{Mathf.RoundToInt(value * 100)}%", body);
            y += 50 * s;
            var track = new Rect(x + 4 * s, y, 600 * s, 14 * s);
            UiKit.PillFill(track, UiKit.PillDark);
            UiKit.PillFill(new Rect(track.x, track.y, Mathf.Max(track.height, track.width * value), track.height), UiKit.Red);
            UiKit.PillFill(new Rect(track.x + track.width * value - 14 * s, track.y - 7 * s, 28 * s, 28 * s), Color.white);

            // Перетягування мишкою.
            var e = Event.current;
            var hit = new Rect(track.x - 10 * s, track.y - 14 * s, track.width + 20 * s, track.height + 28 * s);
            if (e.type == EventType.MouseDown && hit.Contains(e.mousePosition)) dragging = id;
            if (e.type == EventType.MouseUp) dragging = 0;
            if (dragging == id && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                value = Mathf.Clamp01((e.mousePosition.x - track.x) / track.width);
                e.Use();
            }
            y += 56 * s;
            return value;
        }

        void DrawHelp(float x, float y, float s)
        {
            UiKit.Chrome(new Rect(x, y, 800 * s, 84 * s), "Як їздити", itemBig, s);
            y += 104 * s;
            string[,] rows =
            {
                { "Ctrl", "ривок — вирвати переднє колесо" },
                { "W", "газ: піднімає колесо вище" },
                { "S", "заднє гальмо: опускає колесо" },
                { "Space", "переднє гальмо; на швидкості — стопі" },
                { "A / D", "поворот; у стопі — розворот" },
                { "W + Space", "на місці — бернаут" },
                { "E", "встати на підніжки" },
                { "R / T", "респавн / інша локація" },
                { "1–7", "транспорт;  Esc — меню" },
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float kw = Mathf.Max(UiKit.PillWidth(rows[i, 0], pillText, s), 100 * s);
                var kr = new Rect(x, y, kw, 40 * s);
                UiKit.PillFill(kr, UiKit.PillDark);
                UiKit.PillOutline(kr, new Color(1f, 1f, 1f, 0.25f));
                GUI.Label(kr, rows[i, 0], pillText);
                UiKit.Shadowed(new Rect(x + 170 * s, y + 7 * s, 700 * s, 34 * s), rows[i, 1], body, s);
                y += 48 * s;
            }
            y += 10 * s;
            GUI.Label(new Rect(x + 4 * s, y, 760 * s, 70 * s),
                "Тримай кут у зеленій зоні шкали справа. Трюки підряд складаються в комбо до ×5 — " +
                "воно зараховується після чистого приземлення, падіння все спалює.", bodyGrey);
            y += 90 * s;
            BackHint(x, y, s, "Esc — назад");
        }

        // ------------------------------------------------------------ Рекорди

        string boardMsg;
        List<Accounts.Row> wheelieTop, comboTop;
        Accounts.Row? wheelieMine, comboMine;

        async void LoadBoards()
        {
            var acc = Accounts.Instance;
            wheelieTop = comboTop = null;
            if (acc == null || !acc.Online) { boardMsg = "Немає зв'язку з сервером — рекорди недоступні"; return; }
            boardMsg = "Завантаження…";
            try
            {
                (wheelieTop, wheelieMine) = await acc.GetBoard(Accounts.BoardWheelie);
                (comboTop, comboMine) = await acc.GetBoard(Accounts.BoardCombo);
                boardMsg = null;
            }
            catch (System.Exception e)
            {
                boardMsg = "Таблиці рекордів ще не готові на сервері";
                Debug.LogWarning("[Menu] " + e.Message);
            }
        }

        void DrawLeaders(float x, float y, float s)
        {
            UiKit.Chrome(new Rect(x, y, 800 * s, 84 * s), "Рекорди", itemBig, s);
            y += 100 * s;
            if (boardMsg != null)
            {
                GUI.Label(new Rect(x + 4 * s, y, 800 * s, 40 * s), boardMsg, bodyGrey);
                y += 60 * s;
            }
            else
            {
                float colW = 520 * s;
                DrawBoard(x, y, s, colW, "Найдовше вілі", wheelieTop, wheelieMine, v => $"{v:0.0} м");
                DrawBoard(x + colW + 30 * s, y, s, colW, "Найбільше комбо", comboTop, comboMine, v => $"{v:0}");
                y += 470 * s;
            }
            BackHint(x, y, s, "Esc — назад");
        }

        void DrawBoard(float x, float y, float s, float w, string title, List<Accounts.Row> top, Accounts.Row? mine, System.Func<double, string> fmt)
        {
            GUI.Label(new Rect(x + 4 * s, y, w, 36 * s), title, header);
            y += 46 * s;
            if (top == null || top.Count == 0)
            {
                GUI.Label(new Rect(x + 4 * s, y, w, 30 * s), "Поки порожньо — будь першим!", bodyGrey);
                return;
            }
            bool meShown = false;
            foreach (var r in top)
            {
                DrawRow(x, y, s, w, r, fmt);
                meShown |= r.me;
                y += 34 * s;
            }
            if (!meShown && mine.HasValue)
            {
                GUI.Label(new Rect(x + 4 * s, y, w, 30 * s), "…", bodyGrey);
                y += 26 * s;
                DrawRow(x, y, s, w, mine.Value, fmt);
            }
        }

        void DrawRow(float x, float y, float s, float w, Accounts.Row r, System.Func<double, string> fmt)
        {
            var rr = new Rect(x, y, w, 30 * s);
            if (r.me) UiKit.PillFill(rr, new Color(UiKit.Red.r, UiKit.Red.g, UiKit.Red.b, 0.35f));
            var st = new GUIStyle(body) { wordWrap = false, alignment = TextAnchor.MiddleLeft };
            if (r.rank <= 3) st.normal.textColor = UiKit.Gold;
            GUI.Label(new Rect(x + 12 * s, y, 50 * s, 30 * s), r.rank.ToString(), st);
            string nm = r.name ?? "—";
            if (nm.Length > 20) nm = nm.Substring(0, 19) + "…";
            GUI.Label(new Rect(x + 60 * s, y, w - 190 * s, 30 * s), nm, new GUIStyle(st) { clipping = TextClipping.Clip });
            GUI.Label(new Rect(x + w - 120 * s, y, 108 * s, 30 * s), fmt(r.score), new GUIStyle(st) { alignment = TextAnchor.MiddleRight });
        }

        // ------------------------------------------------------------ Акаунт

        string login = "", password = "", nick = "";

        void DrawAccount(float x, float y, float s)
        {
            var acc = Accounts.Instance;
            UiKit.Chrome(new Rect(x, y, 800 * s, 84 * s), "Акаунт", itemBig, s);
            y += 100 * s;
            if (acc == null || !acc.Online)
            {
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 60 * s), acc != null ? acc.Status : "Немає зв'язку з сервером", bodyGrey);
                BackHint(x, y + 80 * s, s, "Esc — назад");
                return;
            }

            GUI.Label(new Rect(x + 4 * s, y, 760 * s, 34 * s), acc.IsGuest
                ? $"Ти граєш як гість <color=#ffffff><b>{acc.DisplayName}</b></color>. Створи акаунт — і прогрес не загубиться."
                : $"Ти увійшов як <color=#ffffff><b>{acc.Username}</b></color> · нік <color=#ffffff><b>{acc.DisplayName}</b></color>", line);
            y += 50 * s;

            var field = new GUIStyle(GUI.skin.textField) { font = UiKit.Body, fontSize = Mathf.RoundToInt(22 * s), padding = new RectOffset(14, 14, 8, 8) };
            field.normal.textColor = field.focused.textColor = field.hover.textColor = Color.white;
            string Field(string label, string value, bool secret, ref float yy)
            {
                GUI.Label(new Rect(x + 4 * s, yy, 300 * s, 30 * s), label, small);
                yy += 28 * s;
                var r = new Rect(x, yy, 440 * s, 46 * s);
                UiKit.PillFill(r, UiKit.PillDark);
                UiKit.PillOutline(r, new Color(1f, 1f, 1f, 0.3f));
                var inner = new Rect(r.x + 10 * s, r.y + 2 * s, r.width - 20 * s, r.height - 4 * s);
                var transparent = new GUIStyle(field);
                transparent.normal.background = transparent.focused.background = transparent.hover.background = null;
                string v = secret ? GUI.PasswordField(inner, value, '•', 30, transparent) : GUI.TextField(inner, value, 30, transparent);
                yy += 58 * s;
                return v;
            }

            if (acc.IsGuest)
            {
                login = Field("Логін (латиниця, 3–20)", login, false, ref y);
                password = Field("Пароль (8+ символів: Aa, цифра, символ)", password, true, ref y);
                nick = Field("Нік у таблиці рекордів", nick, false, ref y);
                float bx = x;
                bool can = !acc.Busy && login.Length >= 3 && password.Length >= 8;
                if (ActionPill(ref bx, y, s, "Створити акаунт", can, true)) acc.SignUp(login, password, nick);
                if (ActionPill(ref bx, y, s, "Увійти", can, false)) acc.SignIn(login, password);
                y += 66 * s;
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 30 * s), "«Створити» — гостьовий прогрес переходить в акаунт. «Увійти» — завантажиться прогрес акаунта.", small);
                y += 36 * s;
            }
            else
            {
                nick = Field("Нік у таблиці рекордів", nick, false, ref y);
                float bx = x;
                if (ActionPill(ref bx, y, s, "Змінити нік", !acc.Busy && nick.Trim().Length >= 2, true)) acc.SetNickname(nick);
                if (ActionPill(ref bx, y, s, "Вийти з акаунта", !acc.Busy, false)) { acc.SignOut(); login = password = ""; }
                y += 66 * s;
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 30 * s), "Прогрес зберігається на сервері — однаковий на Mac і Windows.", small);
                y += 36 * s;
            }

            string msg = acc.Busy ? "Зачекай…" : acc.LastError ?? acc.Status;
            var ms = new GUIStyle(body) { wordWrap = true };
            ms.normal.textColor = acc.LastError != null && !acc.Busy ? UiKit.Gold : UiKit.Green;
            GUI.Label(new Rect(x + 4 * s, y, 760 * s, 56 * s), msg, ms);
            BackHint(x, y + 66 * s, s, "Esc — назад");
        }

        // ------------------------------------------------------------ Мультиплеєр

        string joinCode = "";

        void DrawMulti(float x, float y, float s)
        {
            var ns = NetSession.Instance;
            var acc = Accounts.Instance;
            UiKit.Chrome(new Rect(x, y, 800 * s, 84 * s), "Мультиплеєр", itemBig, s);
            y += 100 * s;
            if (ns == null || acc == null || !acc.Online)
            {
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 60 * s), "Немає зв'язку з сервером — мультиплеєр недоступний", bodyGrey);
                BackHint(x, y + 80 * s, s, "Esc — назад");
                return;
            }

            if (ns.InSession)
            {
                var cur = ns.Current;
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 34 * s),
                    $"Ти в грі <color=#ffffff><b>«{cur.Name}»</b></color> · гравців {cur.PlayerCount}/{cur.MaxPlayers}", line);
                y += 50 * s;
                GUI.Label(new Rect(x + 4 * s, y, 400 * s, 28 * s), "Код для друзів:", small);
                y += 30 * s;
                var cr = new Rect(x, y, 300 * s, 70 * s);
                UiKit.PillFill(cr, new Color(1f, 1f, 1f, 0.95f));
                var cs = UiKit.Style(UiKit.Heavy, 40 * s, new Color(0.08f, 0.08f, 0.09f), UiKit.HeavyFS, TextAnchor.MiddleCenter);
                GUI.Label(cr, cur.Code ?? "—", cs);
                if (GUI.Button(cr, GUIContent.none, GUIStyle.none)) GUIUtility.systemCopyBuffer = cur.Code;
                GUI.Label(new Rect(cr.xMax + 16 * s, y + 22 * s, 400 * s, 28 * s), "клікни, щоб скопіювати", small);
                y += 96 * s;
                float bx = x;
                if (ActionPill(ref bx, y, s, "Їхати", true, true)) Close();
                if (ActionPill(ref bx, y, s, "Вийти з гри", !ns.Busy, false)) ns.Leave();
                y += 70 * s;
            }
            else
            {
                float bx = x;
                if (ActionPill(ref bx, y, s, "Створити гру", !ns.Busy, true)) ns.Host(acc.DisplayName);
                y += 74 * s;

                // Вхід за кодом.
                GUI.Label(new Rect(x + 4 * s, y, 400 * s, 28 * s), "Увійти за кодом друга", small);
                y += 28 * s;
                var r = new Rect(x, y, 240 * s, 52 * s);
                UiKit.PillFill(r, UiKit.PillDark);
                UiKit.PillOutline(r, new Color(1f, 1f, 1f, 0.3f));
                var fs = new GUIStyle(GUI.skin.textField) { font = UiKit.Heavy, fontStyle = UiKit.HeavyFS, fontSize = Mathf.RoundToInt(26 * s), alignment = TextAnchor.MiddleCenter };
                fs.normal.background = fs.focused.background = fs.hover.background = null;
                fs.normal.textColor = fs.focused.textColor = fs.hover.textColor = Color.white;
                joinCode = GUI.TextField(new Rect(r.x + 10 * s, r.y + 2 * s, r.width - 20 * s, r.height - 4 * s), joinCode, 12, fs).ToUpperInvariant();
                float jx = r.xMax + 14 * s;
                if (ActionPill(ref jx, y - 1 * s, s, "Увійти", !ns.Busy && joinCode.Trim().Length >= 4, false)) ns.JoinByCode(joinCode);
                y += 74 * s;

                // Список відкритих ігор.
                GUI.Label(new Rect(x + 4 * s, y, 400 * s, 34 * s), "Відкриті ігри", header);
                float rx = x + 300 * s;
                if (ActionPill(ref rx, y - 8 * s, s, "Оновити", !ns.Busy, false)) ns.Refresh();
                y += 50 * s;
                int shown = 0;
                foreach (var info in ns.Found)
                {
                    if (shown++ >= 5) break;
                    var row = new Rect(x, y, 600 * s, 48 * s);
                    UiKit.PillFill(row, new Color(1f, 1f, 1f, 0.06f));
                    GUI.Label(new Rect(x + 18 * s, y + 10 * s, 380 * s, 30 * s), info.Name, new GUIStyle(body) { clipping = TextClipping.Clip, wordWrap = false });
                    GUI.Label(new Rect(x + 360 * s, y + 10 * s, 100 * s, 30 * s), $"{info.MaxPlayers - info.AvailableSlots}/{info.MaxPlayers}", bodyGrey);
                    float ex = x + 450 * s;
                    if (ActionPill(ref ex, y - 3 * s, s, "Увійти", !ns.Busy, true)) ns.JoinById(info.Id);
                    y += 56 * s;
                }
            }

            if (!string.IsNullOrEmpty(ns.Message))
            {
                var ms = new GUIStyle(body) { wordWrap = true };
                ms.normal.textColor = ns.MessageIsError ? UiKit.Gold : UiKit.Green;
                GUI.Label(new Rect(x + 4 * s, y, 760 * s, 50 * s), ns.Busy ? "Зачекай…" : ns.Message, ms);
                y += 56 * s;
            }
            BackHint(x, y, s, "Esc — назад");
        }

        bool ActionPill(ref float x, float y, float s, string text, bool enabled, bool primary)
        {
            var hs = new GUIStyle(header) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * s) };
            float w = UiKit.PillWidth(text, hs, s) + 20 * s;
            var r = new Rect(x, y, w, 54 * s);
            x += w + 14 * s;
            Color fill = !enabled ? new Color(0.25f, 0.25f, 0.27f, 0.85f) : primary ? UiKit.Red : new Color(0.2f, 0.2f, 0.22f, 0.9f);
            if (enabled && r.Contains(Event.current.mousePosition)) fill = Color.Lerp(fill, Color.white, 0.15f);
            UiKit.PillFill(r, fill);
            if (!primary && enabled) UiKit.PillOutline(r, new Color(1f, 1f, 1f, 0.35f));
            hs.normal.textColor = enabled ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            GUI.Label(r, text, hs);
            return GUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        void BackHint(float x, float y, float s, string hint)
        {
            var r = new Rect(x, y, UiKit.PillWidth("‹ Назад", pillText, s), 50 * s);
            if (UiKit.Pill(r, "‹ Назад", pillText, false)) page = Page.Main;
            GUI.Label(new Rect(r.xMax + 20 * s, y + 14 * s, 800 * s, 30 * s), hint, small);
        }
    }
}
