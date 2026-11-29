using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Головне меню (IMGUI): відкривається на старті гри і по Esc / Start. Гра на паузі.
    /// Вкладки: транспорт, локація, вигляд (фарба, шолом, куртка). Закрите відкривається за бали.
    /// Транспорт і кольори міняються одразу (видно на байку праворуч), локація — після «Поїхали!».
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        public WheelieBike bike;
        public SpawnSelector spawns;
        public bool openOnStart = true;

        enum Tab { Vehicle, Place, Look }
        Tab tab;
        int selPlace;
        string toast;
        float toastTime;

        GUIStyle title, header, text, small, button, bigButton, tabOn, tabOff, swatchLabel;
        float lastScale = -1f;

        static readonly Color Panel = new Color(0.05f, 0.06f, 0.08f, 0.88f);
        static readonly Color Card = new Color(1f, 1f, 1f, 0.06f);
        static readonly Color CardSelected = new Color(0.25f, 0.85f, 0.35f, 0.18f);
        static readonly Color Accent = new Color(0.25f, 0.85f, 0.35f);
        static readonly Color Gold = new Color(0.95f, 0.8f, 0.2f);
        static readonly Color Muted = new Color(1f, 1f, 1f, 0.55f);

        void Start()
        {
            if (openOnStart) Open();
        }

        void OnDestroy()
        {
            if (IsOpen) SetPaused(false);
            IsOpen = false;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool toggle = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            bool go = IsOpen && ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                                 || (pad != null && pad.buttonSouth.wasPressedThisFrame));
            if (go || (toggle && IsOpen)) Go();
            else if (toggle) Open();
        }

        public void Open()
        {
            IsOpen = true;
            selPlace = spawns != null ? spawns.Current : 0;
            SetPaused(true);
        }

        void Go()
        {
            if (spawns != null && selPlace != spawns.Current && Progress.PlaceUnlocked(selPlace)) spawns.Select(selPlace);
            IsOpen = false;
            SetPaused(false);
        }

        static void SetPaused(bool paused)
        {
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }

        // ------------------------------------------------------------ Малювання

        void BuildStyles(float s)
        {
            lastScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = R(52, s), fontStyle = FontStyle.Bold };
            header = new GUIStyle(GUI.skin.label) { fontSize = R(26, s), fontStyle = FontStyle.Bold };
            text = new GUIStyle(GUI.skin.label) { fontSize = R(19, s), wordWrap = true };
            small = new GUIStyle(GUI.skin.label) { fontSize = R(16, s), wordWrap = true };
            swatchLabel = new GUIStyle(small) { alignment = TextAnchor.UpperCenter, wordWrap = false };
            foreach (var st in new[] { title, header, text, small, swatchLabel }) st.normal.textColor = Color.white;
            button = new GUIStyle(GUI.skin.button) { fontSize = R(19, s), fontStyle = FontStyle.Bold };
            bigButton = new GUIStyle(GUI.skin.button) { fontSize = R(30, s), fontStyle = FontStyle.Bold };
            tabOn = new GUIStyle(GUI.skin.button) { fontSize = R(21, s), fontStyle = FontStyle.Bold };
            tabOn.normal.textColor = tabOn.hover.textColor = Accent;
            tabOff = new GUIStyle(GUI.skin.button) { fontSize = R(21, s) };
        }

        static int R(float v, float s) => Mathf.RoundToInt(v * s);

        void OnGUI()
        {
            if (!IsOpen || bike == null) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || title == null) BuildStyles(s);

            // Панель зліва; праворуч видно байк.
            float pad = 40 * s;
            var panel = new Rect(pad, pad, Mathf.Min(820 * s, Screen.width - 2 * pad), Screen.height - 2 * pad);
            Fill(panel, Panel);
            float x = panel.x + 36 * s, w = panel.width - 72 * s, y = panel.y + 26 * s;

            GUI.Label(new Rect(x, y, w, 64 * s), "3D STUNT", title);
            GUI.color = Gold;
            GUI.Label(new Rect(x, y + 14 * s, w, 40 * s), $"Бали: {Progress.Credits}", new GUIStyle(header) { alignment = TextAnchor.UpperRight });
            GUI.color = Color.white;
            y += 70 * s;
            GUI.color = Muted;
            GUI.Label(new Rect(x, y, w, 26 * s), "Бали дають за кожне зараховане комбо — стільки ж, скільки очок.", small);
            GUI.color = Color.white;
            y += 40 * s;

            // Вкладки.
            string[] names = { "Транспорт", "Локація", "Вигляд" };
            float tw = (w - 20 * s) / 3f;
            for (int k = 0; k < 3; k++)
                if (GUI.Button(new Rect(x + k * (tw + 10 * s), y, tw, 48 * s), names[k], (int)tab == k ? tabOn : tabOff))
                    tab = (Tab)k;
            y += 68 * s;

            float bottom = panel.yMax - 110 * s;
            switch (tab)
            {
                case Tab.Vehicle: DrawVehicles(x, y, w, s); break;
                case Tab.Place: DrawPlaces(x, y, w, s); break;
                case Tab.Look: DrawLook(x, y, w, s); break;
            }

            if (toast != null && Time.unscaledTime - toastTime < 2.5f)
            {
                GUI.color = Gold;
                GUI.Label(new Rect(x, bottom - 34 * s, w, 30 * s), toast, new GUIStyle(text) { alignment = TextAnchor.MiddleCenter });
                GUI.color = Color.white;
            }

            var goRect = new Rect(x, bottom, w, 70 * s);
            GUI.backgroundColor = Accent;
            if (GUI.Button(goRect, "Поїхали!", bigButton)) Go();
            GUI.backgroundColor = Color.white;
            GUI.color = Muted;
            GUI.Label(new Rect(x, goRect.yMax + 4 * s, w, 24 * s), "Enter — поїхали      Esc — меню під час гри",
                new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });
            GUI.color = Color.white;
        }

        void DrawVehicles(float x, float y, float w, float s)
        {
            for (int i = 0; i < Progress.Vehicles.Length; i++)
            {
                bool selected = bike.CurrentVehicle == i;
                if (DrawCard(x, ref y, w, s, Progress.Vehicles[i], selected))
                    bike.SwitchVehicle(i);
            }
        }

        void DrawPlaces(float x, float y, float w, float s)
        {
            for (int i = 0; i < Progress.Places.Length; i++)
            {
                if (DrawCard(x, ref y, w, s, Progress.Places[i], selPlace == i))
                    selPlace = i;
            }
        }

        /// <summary>Картка: назва, опис і кнопка «Вибрати» / «Відкрити». true — вибрали.</summary>
        bool DrawCard(float x, ref float y, float w, float s, ShopItem item, bool selected)
        {
            float h = 104 * s;
            var r = new Rect(x, y, w, h);
            Fill(r, selected ? CardSelected : Card);
            bool unlocked = Progress.IsUnlocked(item);
            float bw = 230 * s;

            GUI.Label(new Rect(x + 18 * s, y + 12 * s, w - bw - 40 * s, 34 * s), item.name, header);
            GUI.color = Muted;
            GUI.Label(new Rect(x + 18 * s, y + 50 * s, w - bw - 40 * s, 50 * s), item.info, small);
            GUI.color = Color.white;

            var b = new Rect(r.xMax - bw - 18 * s, y + (h - 52 * s) * 0.5f, bw, 52 * s);
            bool picked = false;
            if (selected)
            {
                GUI.color = Accent;
                GUI.Label(b, "Вибрано", new GUIStyle(header) { alignment = TextAnchor.MiddleCenter });
                GUI.color = Color.white;
            }
            else if (unlocked) picked = GUI.Button(b, "Вибрати", button);
            else picked = BuyButton(b, item);

            y += h + 14 * s;
            return picked;
        }

        /// <summary>Кнопка «Відкрити за N». true — щойно відкрили.</summary>
        bool BuyButton(Rect b, ShopItem item)
        {
            int need = item.price - Progress.Credits;
            if (need > 0)
            {
                GUI.enabled = false;
                GUI.Button(b, $"Закрито · {item.price}", button);
                GUI.enabled = true;
                return false;
            }
            GUI.backgroundColor = Gold;
            bool click = GUI.Button(b, $"Відкрити · {item.price}", button);
            GUI.backgroundColor = Color.white;
            if (click && Progress.TryUnlock(item))
            {
                toast = $"Відкрито: {item.name}!";
                toastTime = Time.unscaledTime;
                return true;
            }
            return false;
        }

        void DrawLook(float x, float y, float w, float s)
        {
            var cos = bike.GetComponent<BikeCosmetics>();
            int v = Progress.Paint;
            if (SwatchRow(x, ref y, w, s, "Фарба рами", Progress.Paints, ref v)) { Progress.Paint = v; if (cos) cos.Apply(); }
            v = Progress.Helmet;
            if (SwatchRow(x, ref y, w, s, "Шолом", Progress.Helmets, ref v)) { Progress.Helmet = v; if (cos) cos.Apply(); }
            v = Progress.Jacket;
            if (SwatchRow(x, ref y, w, s, "Куртка", Progress.Jackets, ref v)) { Progress.Jacket = v; if (cos) cos.Apply(); }
        }

        /// <summary>Ряд кольорових квадратиків. Клік по відкритому — вибрати, по закритому — купити.</summary>
        bool SwatchRow(float x, ref float y, float w, float s, string label, ShopItem[] items, ref int selected)
        {
            GUI.Label(new Rect(x, y, w, 34 * s), label, header);
            y += 40 * s;
            float size = 76 * s, gap = Mathf.Min(40 * s, (w - items.Length * size) / Mathf.Max(1, items.Length - 1));
            bool changed = false;
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var r = new Rect(x + i * (size + gap), y, size, size);
                bool unlocked = Progress.IsUnlocked(item);
                if (i == selected) Fill(new Rect(r.x - 4 * s, r.y - 4 * s, r.width + 8 * s, r.height + 8 * s), Accent);
                Color c = item.color.a > 0f ? item.color : new Color(0.95f, 0.45f, 0.08f); // заводська — помаранчева рамка
                Fill(r, unlocked ? c : c * 0.35f + new Color(0f, 0f, 0f, 0.65f));
                if (item.color.a <= 0f)
                    GUI.Label(r, "завод", new GUIStyle(swatchLabel) { alignment = TextAnchor.MiddleCenter });

                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    if (unlocked) { selected = i; changed = true; }
                    else if (Progress.TryUnlock(item))
                    {
                        selected = i;
                        changed = true;
                        toast = $"Відкрито: {label.ToLower()} «{item.name}»!";
                        toastTime = Time.unscaledTime;
                    }
                    else
                    {
                        toast = $"Не вистачає {item.price - Progress.Credits} балів";
                        toastTime = Time.unscaledTime;
                    }
                }
                GUI.color = unlocked ? Color.white : Muted;
                GUI.Label(new Rect(r.x - gap * 0.5f, r.yMax + 6 * s, size + gap, 24 * s),
                    unlocked ? item.name : $"{item.price}", swatchLabel);
                GUI.color = Color.white;
            }
            y += size + 46 * s;
            return changed;
        }

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
