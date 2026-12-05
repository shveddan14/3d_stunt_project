using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Ігровий інтерфейс у стилі меню (той самий шрифт, хром, пігулки):
    ///  • зліва вгорі — очки, бали, рекорди;
    ///  • по центру вгорі — комбо: великий множник, очки, ланцюжок трюків, час до наступного трюку;
    ///  • зліва внизу — спідометр (і передача з обертами для пітбайка);
    ///  • справа — шкала кута з зонами балансу для вілі (вгору) і стопі (вниз);
    ///  • по центру — повідомлення з анімацією; знизу — компактні підказки клавіш (H — сховати).
    /// </summary>
    public class StuntHUD : MonoBehaviour
    {
        public WheelieBike bike;
        public WheelieScoring scoring;
        public bool showControls = true;
        [Tooltip("F3 — лічильник кадрів на секунду.")]
        public bool showFps;
        float fpsSmooth = 60f;

        string message;
        bool messageGood;
        float messageTime;

        float lastScale = -1f;
        GUIStyle scoreNum, label, smallGrey, multStyle, comboNum, chainStyle, speedNum, unit, msgBig, msgSmall, chipKey, chipText, gaugeText, trickNow;
        float shownScore;

        static readonly Color Green = new Color(0.3f, 0.88f, 0.4f);
        static readonly Color Yellow = new Color(0.98f, 0.8f, 0.25f);
        static readonly Color Red = new Color(0.96f, 0.22f, 0.17f);
        static readonly Color Panel = new Color(0.03f, 0.03f, 0.04f, 0.42f);

        void OnEnable()
        {
            if (scoring != null) scoring.Message += OnMessage;
            if (bike != null) bike.VehicleChanged += OnVehicleChanged;
        }

        void OnDisable()
        {
            if (scoring != null) scoring.Message -= OnMessage;
            if (bike != null) bike.VehicleChanged -= OnVehicleChanged;
        }

        void OnVehicleChanged() => OnMessage(bike.profile.displayName, true);

        public void ShowMessage(string text, bool good) => OnMessage(text, good);

        void OnMessage(string text, bool good)
        {
            message = text;
            messageGood = good;
            messageTime = Time.unscaledTime;
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame)
            {
                GameSettings.Hints = !GameSettings.Hints;
                GameSettings.Save();
            }
            showControls = GameSettings.Hints;
            if (kb != null && kb.f3Key.wasPressedThisFrame) showFps = !showFps;
            fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(1e-4f, Time.unscaledDeltaTime), 0.05f);
            if (scoring != null)
                shownScore = Mathf.MoveTowards(shownScore, scoring.TotalScore, Mathf.Max(50f, Mathf.Abs(scoring.TotalScore - shownScore) * 4f) * Time.unscaledDeltaTime);
        }

        void BuildStyles(float s)
        {
            lastScale = s;
            var fs = UiKit.HeavyFS;
            scoreNum = UiKit.Style(UiKit.Heavy, 58 * s, Color.white, fs);
            label = UiKit.Style(UiKit.Body, 17 * s, UiKit.Grey, FontStyle.Bold);
            smallGrey = UiKit.Style(UiKit.Body, 16 * s, UiKit.Grey);
            multStyle = UiKit.Style(UiKit.Heavy, 78 * s, Color.white, fs, TextAnchor.MiddleRight);
            comboNum = UiKit.Style(UiKit.Heavy, 44 * s, Color.white, fs, TextAnchor.MiddleLeft);
            chainStyle = UiKit.Style(UiKit.Body, 20 * s, new Color(1f, 1f, 1f, 0.85f), FontStyle.Bold, TextAnchor.MiddleCenter);
            trickNow = UiKit.Style(UiKit.Heavy, 26 * s, Yellow, fs, TextAnchor.MiddleCenter);
            speedNum = UiKit.Style(UiKit.Heavy, 80 * s, Color.white, fs, TextAnchor.LowerLeft);
            unit = UiKit.Style(UiKit.Body, 20 * s, UiKit.Grey, FontStyle.Bold, TextAnchor.LowerLeft);
            msgBig = UiKit.Style(UiKit.Heavy, 44 * s, Color.white, fs, TextAnchor.MiddleCenter);
            msgSmall = UiKit.Style(UiKit.Body, 22 * s, new Color(1f, 1f, 1f, 0.85f), FontStyle.Bold, TextAnchor.MiddleCenter);
            chipKey = UiKit.Style(UiKit.Heavy, 15 * s, new Color(0.08f, 0.08f, 0.09f), fs, TextAnchor.MiddleCenter);
            chipText = UiKit.Style(UiKit.Body, 15 * s, new Color(1f, 1f, 1f, 0.85f), FontStyle.Bold, TextAnchor.MiddleLeft);
            gaugeText = UiKit.Style(UiKit.Heavy, 20 * s, Color.white, fs, TextAnchor.MiddleCenter);
        }

        void OnGUI()
        {
            if (PlayerBus.Driving != null) return; // за кермом тролейбуса — свій екран
            if (bike == null || scoring == null || MainMenu.IsOpen || MapHUD.BigOpen) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || scoreNum == null) BuildStyles(s);

            DrawScore(s);
            DrawCombo(s);
            DrawSpeedo(s);
            DrawAngleGauge(s);
            DrawMessage(s);
            if (showControls) DrawControls(s);
            if (showFps)
            {
                string f = $"{fpsSmooth:0} FPS";
                float w = UiKit.PillWidth(f, chipText, s);
                var r = new Rect(Screen.width - w - 24 * s, Screen.height - 48 * s, w, 32 * s);
                UiKit.PillFill(r, Panel);
                GUI.Label(r, f, new GUIStyle(chipText) { alignment = TextAnchor.MiddleCenter });
            }
        }

        // ------------------------------------------------------------ Очки

        void DrawScore(float s)
        {
            float x = 32 * s, y = 22 * s;
            UiKit.CardFill(new Rect(x - 16 * s, y - 10 * s, 380 * s, 184 * s), Panel);
            GUI.Label(new Rect(x, y, 300 * s, 22 * s), "ОЧКИ", label);
            UiKit.Chrome(new Rect(x - 2 * s, y + 14 * s, 360 * s, 70 * s), Mathf.RoundToInt(shownScore).ToString("N0").Replace(',', ' '), scoreNum, s);
            y += 92 * s;

            string cr = Progress.Money(Progress.Credits);
            var cs = new GUIStyle(chipText) { alignment = TextAnchor.MiddleCenter };
            cs.normal.textColor = Yellow;
            float cw = UiKit.PillWidth(cr, cs, s);
            var crr = new Rect(x - 2 * s, y, cw, 30 * s);
            UiKit.PillFill(crr, new Color(0f, 0f, 0f, 0.4f));
            UiKit.PillOutline(crr, new Color(Yellow.r, Yellow.g, Yellow.b, 0.45f));
            GUI.Label(crr, cr, cs);
            GUI.Label(new Rect(crr.xMax + 12 * s, y + 5 * s, 240 * s, 22 * s),
                $"рекорд {scoring.BestDistance:0.0} м · комбо {scoring.BestCombo:N0}".Replace(',', ' '), smallGrey);

            // Майстерність трюків: рівень і смужка до наступного.
            y += 40 * s;
            int lvl = StuntSkill.Level;
            GUI.Label(new Rect(x, y - 2 * s, 220 * s, 22 * s), $"МАЙСТЕРНІСТЬ  {lvl}", label);
            float bx = x + 190 * s, bw = 150 * s;
            UiKit.PillFill(new Rect(bx, y + 4 * s, bw, 8 * s), new Color(0f, 0f, 0f, 0.4f));
            UiKit.PillFill(new Rect(bx, y + 4 * s, Mathf.Max(8 * s, bw * StuntSkill.Progress01), 8 * s), UiKit.Green);
        }

        // ------------------------------------------------------------ Комбо

        void DrawCombo(float s)
        {
            float cx = Screen.width * 0.5f, y = 30 * s;
            if (scoring.ComboActive)
            {
                int pts = Mathf.RoundToInt(scoring.ComboPoints);
                // Множник (×N) хромом зліва від центру, очки — справа.
                string m = $"×{scoring.Multiplier}";
                var mr = new Rect(cx - 260 * s, y, 250 * s, 90 * s);
                if (scoring.Multiplier > 1) UiKit.Chrome(mr, m, multStyle, s);
                var cs = new GUIStyle(comboNum);
                cs.normal.textColor = scoring.Multiplier > 1 ? Yellow : Color.white;
                UiKit.Shadowed(new Rect(scoring.Multiplier > 1 ? cx + 4 * s : cx - 80 * s, y + 6 * s, 320 * s, 80 * s),
                    $"+{pts:N0}".Replace(',', ' '), cs, s);
                y += 96 * s;

                UiKit.Shadowed(new Rect(cx - 400 * s, y, 800 * s, 28 * s), scoring.ChainText, chainStyle, s);
                y += 34 * s;

                // Скільки часу лишилось на наступний трюк — пігулка, що скорочується до центру.
                if (scoring.GapProgress > 0f)
                {
                    float full = 320 * s, w = full * (1f - scoring.GapProgress);
                    UiKit.PillFill(new Rect(cx - full * 0.5f, y, full, 8 * s), new Color(0f, 0f, 0f, 0.35f));
                    UiKit.PillFill(new Rect(cx - w * 0.5f, y, Mathf.Max(8 * s, w), 8 * s), Yellow);
                }
                y += 18 * s;
            }

            // Поточний трюк зараз (вілі — з відстанню, 12 годин — з часом).
            string now = null;
            if (bike.InWheelie && bike.State == BikeState.Riding)
                now = bike.AtTwelveOClock ? $"12 ГОДИН · {scoring.CurrentTwelveOClock:0.0} с" : $"ВІЛІ · {scoring.CurrentWheelieDistance:0.0} м";
            else if (bike.InStoppie) now = "СТОПІ";
            else if (bike.InBurnout) now = "БЕРНАУТ";
            if (now != null)
            {
                float w = UiKit.PillWidth(now, trickNow, s) + 10 * s;
                var r = new Rect(cx - w * 0.5f, y, w, 40 * s);
                UiKit.PillFill(r, new Color(0f, 0f, 0f, 0.45f));
                GUI.Label(r, now, trickNow);
            }
        }

        // ------------------------------------------------------------ Спідометр

        void DrawSpeedo(float s)
        {
            float x = 32 * s, bottom = Screen.height - (showControls ? 74 : 26) * s;
            var p = bike.profile;
            float panelH = p.hasClutch ? 168 * s : 132 * s;
            UiKit.CardFill(new Rect(x - 16 * s, bottom - panelH, 300 * s, panelH + 10 * s), Panel);

            float y = bottom - panelH + 14 * s;
            string mode = p.alwaysStanding ? "стоїш" : bike.Standing ? "на підніжках" : "сидиш";
            GUI.Label(new Rect(x, y, 280 * s, 22 * s), $"{p.displayName.ToUpperInvariant()} · {mode}", label);
            y += 20 * s;
            string spd = $"{bike.SpeedKmh:0}";
            var sr = new Rect(x - 2 * s, y, 200 * s, 84 * s);
            UiKit.Shadowed(sr, spd, speedNum, s);
            float sw = speedNum.CalcSize(new GUIContent(spd)).x;
            GUI.Label(new Rect(x + sw + 8 * s, y, 100 * s, 72 * s), "км/год", unit);
            y += 90 * s;

            if (p.hasClutch)
            {
                // Передача в білому колі і сегментна шкала обертів.
                var gr = new Rect(x, y, 34 * s, 34 * s);
                UiKit.PillFill(gr, Color.white);
                GUI.Label(gr, bike.Gear.ToString(), new GUIStyle(gaugeText) { normal = { textColor = new Color(0.08f, 0.08f, 0.09f) } });
                const int seg = 14;
                float bx = x + 46 * s, bw = 210 * s, segW = (bw - (seg - 1) * 3 * s) / seg;
                int lit = Mathf.RoundToInt(bike.Rpm01 * seg);
                for (int i = 0; i < seg; i++)
                {
                    float t = i / (seg - 1f);
                    Color c = t > 0.85f ? Red : t > 0.6f ? Yellow : Green;
                    if (i >= lit) c = new Color(1f, 1f, 1f, 0.15f);
                    UiKit.PillFill(new Rect(bx + i * (segW + 3 * s), y + 9 * s, segW, 16 * s), c);
                }
                if (bike.ClutchIn)
                    GUI.Label(new Rect(bx, y + 26 * s, 200 * s, 20 * s), "ЗЧЕПЛЕННЯ", new GUIStyle(label) { normal = { textColor = Yellow } });
            }
        }

        // ------------------------------------------------------------ Шкала кута

        void DrawAngleGauge(float s)
        {
            var p = bike.profile;
            // Шкала від перекидання вперед (стопі, внизу) до перекидання назад (вілі, вгорі).
            float lo = -p.StoppieCrashAngle, hi = p.CrashAngle;
            float h = 400 * s, w = 16 * s;
            float x = Screen.width - 74 * s, y = (Screen.height - h) * 0.5f + 20 * s;
            float Y(float angle) => y + h - h * ((angle - lo) / (hi - lo));

            UiKit.PillFill(new Rect(x - 18 * s, y - 46 * s, w + 36 * s, h + 70 * s), Panel);
            GUI.Label(new Rect(x - 30 * s, y - 40 * s, w + 60 * s, 24 * s), "КУТ", new GUIStyle(label) { alignment = TextAnchor.MiddleCenter });

            // Трек і зони.
            UiKit.PillFill(new Rect(x, y, w, h), new Color(1f, 1f, 1f, 0.12f));
            var grey = new Color(1f, 1f, 1f, 0.22f);
            Band(x, w, Y(0f), Y(p.minWheelieAngle), grey);
            Band(x, w, Y(p.minWheelieAngle), Y(p.GreenZoneMin), Yellow);
            Band(x, w, Y(p.GreenZoneMin), Y(p.GreenZoneMax), Green);
            Band(x, w, Y(p.GreenZoneMax), Y(hi), Red);
            float sb = p.stoppieBalancePoint;
            Band(x, w, Y(-p.minStoppieAngle), Y(0f), grey);
            Band(x, w, Y(-(sb - 12f)), Y(-p.minStoppieAngle), Yellow);
            Band(x, w, Y(-(sb + 4f)), Y(-(sb - 12f)), Green);
            Band(x, w, Y(lo), Y(-(sb + 4f)), Red);

            // Нуль.
            UiKit.Fill(new Rect(x - 6 * s, Y(0f) - 1 * s, w + 12 * s, 2 * s), new Color(1f, 1f, 1f, 0.8f));

            // Маркер поточного кута: біла пігулка, а в «зеленій» зоні — зелена підсвітка.
            float angle = Mathf.Clamp(bike.Pitch, lo, hi);
            float my = Y(angle);
            bool inGreen = (bike.Pitch >= p.GreenZoneMin && bike.Pitch <= p.GreenZoneMax) || (bike.Pitch <= -(sb - 12f) && bike.Pitch >= -(sb + 4f));
            bool danger = bike.Pitch > p.GreenZoneMax || bike.Pitch < -(sb + 4f);
            var mk = new Rect(x - 10 * s, my - 6 * s, w + 20 * s, 12 * s);
            UiKit.PillFill(new Rect(mk.x - 2 * s, mk.y - 2 * s, mk.width + 4 * s, mk.height + 4 * s), new Color(0f, 0f, 0f, 0.6f));
            UiKit.PillFill(mk, inGreen ? Green : danger ? Red : Color.white);
            if (Mathf.Abs(bike.Pitch) > 1f)
            {
                string a = $"{Mathf.Abs(bike.Pitch):0}°";
                float aw = UiKit.PillWidth(a, gaugeText, s);
                var ar = new Rect(x - aw - 22 * s, my - 15 * s, aw, 30 * s);
                UiKit.PillFill(ar, new Color(0f, 0f, 0f, 0.55f));
                GUI.Label(ar, a, gaugeText);
            }
        }

        static void Band(float x, float w, float yBottom, float yTop, Color c)
        {
            if (yBottom <= yTop) return;
            UiKit.Fill(new Rect(x + 2, yTop, w - 4, yBottom - yTop), c);
        }

        // ------------------------------------------------------------ Повідомлення

        void DrawMessage(float s)
        {
            var foot = OnFoot.Instance;
            if (foot != null && foot.Active)
            {
                DrawFootHint(s, foot);
                return;
            }
            bool crashed = bike.State == BikeState.Crashed;
            if (crashed)
            {
                // Падіння — велике червоне повідомлення, поки гравець не респавниться.
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 4f);
                var st = new GUIStyle(msgBig) { fontSize = Mathf.RoundToInt(64 * s) };
                st.normal.textColor = new Color(Red.r, Red.g, Red.b, pulse);
                UiKit.Shadowed(new Rect(0, Screen.height * 0.3f, Screen.width, 80 * s), "ПЕРЕКИНУВСЯ!", st, s);
                string hint = foot != null && foot.CanGetUp ? "F — встати      R — респавн" : "R — респавн";
                float hw = UiKit.PillWidth(hint, msgSmall, s) + 10 * s;
                var hr = new Rect((Screen.width - hw) * 0.5f, Screen.height * 0.3f + 90 * s, hw, 42 * s);
                UiKit.PillFill(hr, Color.white);
                GUI.Label(hr, hint, new GUIStyle(msgSmall) { normal = { textColor = new Color(0.08f, 0.08f, 0.09f) } });
                if (!messageGood && !string.IsNullOrEmpty(message) && message.Contains("−"))
                    UiKit.Shadowed(new Rect(0, hr.yMax + 10 * s, Screen.width, 30 * s), message.Split('\n')[0].Replace("Перекинувся!", "Комбо згоріло").Trim(), msgSmall, s);
                return;
            }

            if (string.IsNullOrEmpty(message)) return;
            float age = Time.unscaledTime - messageTime;
            const float life = 2.4f;
            if (age > life) return;
            float alpha = Mathf.Clamp01((life - age) / 0.5f);
            float pop = 1f + 0.25f * Mathf.Clamp01(1f - age / 0.15f); // короткий «стрибок» на появі
            var lines = message.Split('\n');
            var big = new GUIStyle(msgBig) { fontSize = Mathf.RoundToInt(44 * s * pop) };
            Color c = messageGood ? (lines[0].Contains("РЕКОРД") || lines[0].Contains("Рекорд") ? Yellow : Green) : Red;
            big.normal.textColor = new Color(c.r, c.g, c.b, alpha);
            float y = Screen.height * 0.26f;
            var shadow = new GUIStyle(big);
            shadow.normal.textColor = new Color(0f, 0f, 0f, 0.6f * alpha);
            GUI.Label(new Rect(2 * s, y + 3 * s, Screen.width, 60 * s), lines[0], shadow);
            GUI.Label(new Rect(0, y, Screen.width, 60 * s), lines[0], big);
            for (int i = 1; i < lines.Length; i++)
            {
                var sm = new GUIStyle(msgSmall);
                sm.normal.textColor = new Color(1f, 1f, 1f, 0.85f * alpha);
                UiKit.Shadowed(new Rect(0, y + 58 * s + (i - 1) * 30 * s, Screen.width, 30 * s), lines[i], sm, s);
            }
        }

        /// <summary>Пішки: як дійти до байка і сісти.</summary>
        void DrawFootHint(float s, OnFoot foot)
        {
            bool near = foot.NearBike;
            string hint = near
                ? (bike.State == BikeState.Crashed ? "F — підняти байк і сісти" : "F — сісти на байк")
                : $"Пішки · до байка {Vector3.Distance(foot.transform.position, bike.BikeCenter):0} м";
            float hw = UiKit.PillWidth(hint, msgSmall, s) + 10 * s;
            var hr = new Rect((Screen.width - hw) * 0.5f, Screen.height * 0.3f + 90 * s, hw, 42 * s);
            UiKit.PillFill(hr, near ? Color.white : new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(hr, hint, new GUIStyle(msgSmall) { normal = { textColor = near ? new Color(0.08f, 0.08f, 0.09f) : Color.white } });
            if (!near)
                UiKit.Shadowed(new Rect(0, hr.yMax + 10 * s, Screen.width, 30 * s), "W S — іти   A D — поворот   Shift — бігти   Space — стрибок", msgSmall, s);
        }

        // ------------------------------------------------------------ Підказки

        static readonly string[,] Chips =
        {
            { "Ctrl", "ривок" }, { "W", "газ" }, { "S", "заднє гальмо" }, { "Space", "стопі" }, { "A D", "поворот" },
            { "E", "підніжки" }, { "F", "злізти" }, { "R", "респавн" }, { "M", "карта" }, { "Esc", "меню" }, { "H", "сховати" },
        };

        void DrawControls(float s)
        {
            float gap = 18 * s, total = 0f;
            int n = Chips.GetLength(0);
            var widths = new float[n];
            for (int i = 0; i < n; i++)
            {
                float kw = Mathf.Max(30 * s, chipKey.CalcSize(new GUIContent(Chips[i, 0])).x + 16 * s);
                widths[i] = kw + 6 * s + chipText.CalcSize(new GUIContent(Chips[i, 1])).x;
                total += widths[i] + (i > 0 ? gap : 0f);
            }
            float x = (Screen.width - total) * 0.5f, y = Screen.height - 46 * s;
            UiKit.PillFill(new Rect(x - 16 * s, y - 7 * s, total + 32 * s, 40 * s), Panel);
            for (int i = 0; i < n; i++)
            {
                float kw = Mathf.Max(30 * s, chipKey.CalcSize(new GUIContent(Chips[i, 0])).x + 16 * s);
                var kr = new Rect(x, y, kw, 26 * s);
                UiKit.PillFill(kr, new Color(1f, 1f, 1f, 0.92f));
                GUI.Label(kr, Chips[i, 0], chipKey);
                GUI.Label(new Rect(kr.xMax + 6 * s, y, 200 * s, 26 * s), Chips[i, 1], chipText);
                x += widths[i] + gap;
            }
        }
    }
}
