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

        enum Page { Main, Garage, Settings, Help }
        Page page;
        int sel;
        int garageSel;
        int ownedVehicle;
        string toast;
        bool toastGood;
        float toastTime;
        Camera cam;

        static readonly string[] Items = { "Їхати", "Гараж", "Налаштування", "Як їздити", "Вийти" };
        static readonly string[] VehicleWhere = { "на електросамокаті", "на пітбайку", "на електробайку" };
        static readonly string[] PlaceWhere = { "на парковці", "у місті" };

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
                    if (left) PreviewVehicle((garageSel + Progress.Vehicles.Length - 1) % Progress.Vehicles.Length);
                    if (right) PreviewVehicle((garageSel + 1) % Progress.Vehicles.Length);
                    if (enter) VehicleAction(garageSel);
                    else if (back) page = Page.Main;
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
                case 1: page = Page.Garage; garageSel = bike.CurrentVehicle; break;
                case 2: page = Page.Settings; break;
                case 3: page = Page.Help; break;
                case 4:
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
                    Toast($"{place.name}: треба ще {place.price - Progress.Credits} балів", false);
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
            else Toast($"Треба ще {v.price - Progress.Credits} балів", false);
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
            string cr = $"Бали  {Progress.Credits}";
            float cw = UiKit.PillWidth(cr, credits, s) + 10 * s;
            var crRect = new Rect(Screen.width - cw - 60 * s, 60 * s, cw, 56 * s);
            UiKit.PillFill(crRect, UiKit.PillDark);
            UiKit.PillOutline(crRect, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.5f));
            GUI.Label(crRect, cr, credits);

            switch (page)
            {
                case Page.Main: DrawMain(x, y, s); break;
                case Page.Garage: DrawGarage(x, y, s); break;
                case Page.Settings: DrawSettings(x, y, s); break;
                case Page.Help: DrawHelp(x, y, s); break;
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
                string label = unlocked ? place.name : $"{place.name} · {place.price}";
                float w = UiKit.PillWidth(label, pillText, s);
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

            // Транспорт — пігулки; вибраний видно на фоні.
            float px = x;
            for (int i = 0; i < Progress.Vehicles.Length; i++)
            {
                var v = Progress.Vehicles[i];
                float w = UiKit.PillWidth(v.name, pillText, s);
                if (UiKit.Pill(new Rect(px, y, w, 50 * s), v.name, pillText, garageSel == i, !Progress.IsUnlocked(v)))
                    PreviewVehicle(i);
                px += w + 14 * s;
            }
            y += 66 * s;

            var veh = Progress.Vehicles[garageSel];
            GUI.Label(new Rect(x + 4 * s, y, 640 * s, 60 * s), veh.info, bodyGrey);
            y += 62 * s;

            // Головна кнопка: їхати / відкрити / скільки бракує.
            bool unlocked = Progress.IsUnlocked(veh);
            int need = veh.price - Progress.Credits;
            string action = unlocked ? "Їхати на ньому" : need <= 0 ? $"Відкрити за {veh.price}" : $"Закрито · треба ще {need}";
            var hs = new GUIStyle(header) { alignment = TextAnchor.MiddleCenter };
            var ar = new Rect(x, y, UiKit.PillWidth(action, hs, s) + 30 * s, 64 * s);
            bool hover = ar.Contains(Event.current.mousePosition);
            Color fill = unlocked ? UiKit.Red : need <= 0 ? UiKit.Gold : new Color(0.25f, 0.25f, 0.27f, 0.85f);
            if (hover && (unlocked || need <= 0)) fill = Color.Lerp(fill, Color.white, 0.15f);
            UiKit.PillFill(ar, fill);
            hs.normal.textColor = !unlocked && need <= 0 ? new Color(0.1f, 0.08f, 0.02f) : Color.white;
            GUI.Label(ar, action, hs);
            if (GUI.Button(ar, GUIContent.none, GUIStyle.none)) VehicleAction(garageSel);
            y += 92 * s;

            // Кольори.
            var cos = bike.GetComponent<BikeCosmetics>();
            int c = Progress.Paint;
            if (Swatches(x, ref y, s, "Фарба рами", Progress.Paints, ref c)) { Progress.Paint = c; if (cos) cos.Apply(); }
            c = Progress.Helmet;
            if (Swatches(x, ref y, s, "Шолом", Progress.Helmets, ref c)) { Progress.Helmet = c; if (cos) cos.Apply(); }
            c = Progress.Jacket;
            if (Swatches(x, ref y, s, "Куртка", Progress.Jackets, ref c)) { Progress.Jacket = c; if (cos) cos.Apply(); }

            BackHint(x, y, s, "←→ транспорт     Enter — їхати / відкрити     Esc — назад");
        }

        /// <summary>Ряд круглих кольорів. Клік по відкритому — вибрати, по закритому — купити.</summary>
        bool Swatches(float x, ref float y, float s, string label, ShopItem[] items, ref int selected)
        {
            GUI.Label(new Rect(x + 4 * s, y, 400 * s, 36 * s), label, header);
            y += 44 * s;
            float size = 54 * s, gap = 26 * s;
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
                    else Toast($"«{it.name}»: треба ще {it.price - Progress.Credits} балів", false);
                }
                var ps = new GUIStyle(price);
                ps.normal.textColor = unlocked ? new Color(1f, 1f, 1f, 0.75f) : UiKit.Gold;
                GUI.Label(new Rect(r.x - gap * 0.5f, r.yMax + 6 * s, size + gap, 22 * s), unlocked ? it.name : it.price.ToString(), ps);
            }
            y += size + 40 * s;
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
            y += 80 * s;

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
                { "1 2 3", "транспорт;  Esc — меню" },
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

        void BackHint(float x, float y, float s, string hint)
        {
            var r = new Rect(x, y, UiKit.PillWidth("‹ Назад", pillText, s), 50 * s);
            if (UiKit.Pill(r, "‹ Назад", pillText, false)) page = Page.Main;
            GUI.Label(new Rect(r.xMax + 20 * s, y + 14 * s, 800 * s, 30 * s), hint, small);
        }
    }
}
