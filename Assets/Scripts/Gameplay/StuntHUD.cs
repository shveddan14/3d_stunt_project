using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Простий HUD прототипу на IMGUI: очки, поточне вілі, рекорди, швидкість
    /// і вертикальний індикатор кута з зеленою зоною балансу.
    /// Для справжньої гри замінимо на UI Toolkit.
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

        GUIStyle big, normal, small, center;
        float lastScale = -1f;

        static readonly Color Green = new Color(0.25f, 0.85f, 0.35f);
        static readonly Color Yellow = new Color(0.95f, 0.8f, 0.2f);
        static readonly Color Red = new Color(0.96f, 0.22f, 0.17f);
        static readonly Color Back = new Color(0.05f, 0.05f, 0.06f, 0.62f);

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
            messageTime = Time.time;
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
        }

        void BuildStyles(float s)
        {
            lastScale = s;
            // Той самий стиль, що й у меню: масивний шрифт для чисел і повідомлень.
            big = new GUIStyle(GUI.skin.label) { font = UiKit.Heavy, fontStyle = UiKit.HeavyFS, fontSize = Mathf.RoundToInt(32 * s) };
            normal = new GUIStyle(GUI.skin.label) { font = UiKit.Body, fontSize = Mathf.RoundToInt(20 * s), fontStyle = FontStyle.Bold };
            small = new GUIStyle(GUI.skin.label) { font = UiKit.Body, fontSize = Mathf.RoundToInt(15 * s) };
            center = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(30 * s) };
            foreach (var st in new[] { big, normal, small, center }) st.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (bike == null || scoring == null || MainMenu.IsOpen) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || big == null) BuildStyles(s);

            DrawStats(s);
            DrawAngleGauge(s);
            DrawMessage(s);
            if (showControls) DrawControls(s);
            if (showFps)
            {
                var r = new Rect(Screen.width - 150 * s, Screen.height - 50 * s, 130 * s, 34 * s);
                Box(r);
                GUI.Label(r, $"{fpsSmooth:0} FPS", new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter });
            }
        }

        void DrawStats(float s)
        {
            float x = 24 * s, y = 20 * s, w = 430 * s;
            Box(new Rect(x - 10 * s, y - 8 * s, w, 250 * s));

            GUI.Label(new Rect(x, y, w, 44 * s), $"Очки: {scoring.TotalScore}", big);
            GUI.color = Yellow;
            GUI.Label(new Rect(x, y + 10 * s, w - 30 * s, 30 * s), $"Бали: {Progress.Credits}", new GUIStyle(normal) { alignment = TextAnchor.UpperRight });
            GUI.color = Color.white;
            y += 48 * s;
            GUI.Label(new Rect(x, y, w, 30 * s), $"{bike.profile.displayName} · {bike.SpeedKmh:0} км/год", normal);
            y += 34 * s;
            if (bike.profile.hasClutch) DrawDrivetrain(new Rect(x, y - 4 * s, w - 30 * s, 22 * s), s);

            if (scoring.ComboActive)
            {
                GUI.color = Yellow;
                int shown = Mathf.RoundToInt(scoring.ComboPoints);
                GUI.Label(new Rect(x, y, w, 30 * s),
                    scoring.Multiplier > 1 ? $"КОМБО ×{scoring.Multiplier}:  {shown}" : $"Трюк:  +{shown}", normal);
                GUI.color = Color.white;
                y += 30 * s;
                var chainStyle = new GUIStyle(small) { wordWrap = true };
                GUI.Label(new Rect(x, y, w - 20 * s, 40 * s), scoring.ChainText, chainStyle);

                // Смужка часу на наступний трюк.
                if (scoring.GapProgress > 0f)
                {
                    var bar = new Rect(x, y + 34 * s, (w - 30 * s) * (1f - scoring.GapProgress), 4 * s);
                    GUI.color = Yellow;
                    GUI.DrawTexture(bar, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 30 * s), bike.profile.alwaysStanding ? "Стоїш" : bike.Standing ? "Стоїш на підножках" : "Сидиш", normal);
            }
            y += 68 * s;

            if (bike.InWheelie)
                GUI.Label(new Rect(x, y - 26 * s, w, 24 * s), $"Вілі: {scoring.CurrentWheelieDistance:0.0} м", small);

            GUI.Label(new Rect(x, y, w, 24 * s), $"Рекорд вілі: {scoring.BestDistance:0.0} м", small);
            y += 22 * s;
            GUI.Label(new Rect(x, y, w, 24 * s), $"Найбільше комбо: {scoring.BestCombo}", small);
            y += 22 * s;
            GUI.Label(new Rect(x, y, w, 24 * s), $"Найдовше 12 годин: {scoring.BestTwelveOClock:0.0} с", small);
        }

        /// <summary>Передача, оберти і зчеплення (пітбайк). Малюється справа від швидкості.</summary>
        void DrawDrivetrain(Rect r, float s)
        {
            // Рядок під швидкістю зайнятий режимом/комбо, тому показуємо праворуч від панелі.
            var area = new Rect(r.x + r.width + 30 * s, 20 * s, 230 * s, 96 * s);
            Box(area);
            string box = bike.profile.clutchControl ? "" : "  · авто";
            GUI.Label(new Rect(area.x + 12 * s, area.y + 6 * s, 220 * s, 30 * s), $"Передача {bike.Gear}{box}", normal);
            var bar = new Rect(area.x + 12 * s, area.y + 42 * s, area.width - 24 * s, 14 * s);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = bike.Rpm01 > 0.9f ? Red : bike.Rpm01 > 0.6f ? Yellow : Green;
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * bike.Rpm01, bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (bike.ClutchIn)
            {
                GUI.color = Yellow;
                GUI.Label(new Rect(area.x + 12 * s, area.y + 62 * s, 200 * s, 26 * s), "ЗЧЕПЛЕННЯ", small);
                GUI.color = Color.white;
            }
        }

        void DrawAngleGauge(float s)
        {
            var p = bike.profile;
            // Шкала від перекидання вперед (стопі, внизу) до перекидання назад (вілі, вгорі).
            float lo = -p.StoppieCrashAngle, hi = p.CrashAngle;
            float h = 460 * s, w = 34 * s;
            float x = Screen.width - 120 * s, y = (Screen.height - h) * 0.5f;
            float Y(float angle) => y + h - h * ((angle - lo) / (hi - lo));

            Box(new Rect(x - 14 * s, y - 40 * s, w + 90 * s, h + 80 * s));
            var grey = new Color(0.4f, 0.4f, 0.4f);

            // Вілі (вгору від нуля).
            Band(x, w, Y(0f), Y(p.minWheelieAngle), grey);
            Band(x, w, Y(p.minWheelieAngle), Y(p.GreenZoneMin), Yellow);
            Band(x, w, Y(p.GreenZoneMin), Y(p.GreenZoneMax), Green);
            Band(x, w, Y(p.GreenZoneMax), Y(hi), Red);
            // Стопі (вниз від нуля).
            float sb = p.stoppieBalancePoint;
            Band(x, w, Y(-p.minStoppieAngle), Y(0f), grey);
            Band(x, w, Y(-(sb - 12f)), Y(-p.minStoppieAngle), Yellow);
            Band(x, w, Y(-(sb + 4f)), Y(-(sb - 12f)), Green);
            Band(x, w, Y(lo), Y(-(sb + 4f)), Red);

            // Нуль і точки балансу.
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x - 4 * s, Y(0f) - 1.5f * s, w + 8 * s, 3 * s), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 4 * s, Y(p.balancePoint) - 1 * s, w + 8 * s, 2 * s), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 4 * s, Y(-sb) - 1 * s, w + 8 * s, 2 * s), Texture2D.whiteTexture);

            // Поточний кут.
            float my = Y(Mathf.Clamp(bike.Pitch, lo, hi));
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 10 * s, my - 4 * s, w + 20 * s, 8 * s), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x - 8 * s, my - 2 * s, w + 16 * s, 4 * s), Texture2D.whiteTexture);

            GUI.Label(new Rect(x - 6 * s, y - 34 * s, 120 * s, 28 * s), "Кут", normal);
            GUI.Label(new Rect(x + w + 8 * s, my - 14 * s, 80 * s, 28 * s), $"{Mathf.Abs(bike.Pitch):0}°", normal);
            GUI.Label(new Rect(x + w + 8 * s, Y(p.balancePoint) - 22 * s, 80 * s, 22 * s), "вілі", small);
            GUI.Label(new Rect(x + w + 8 * s, Y(-sb) + 2 * s, 80 * s, 22 * s), "стопі", small);
        }

        static void Band(float x, float w, float yBottom, float yTop, Color c)
        {
            if (yBottom <= yTop) return;
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, yTop, w, yBottom - yTop), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void DrawMessage(float s)
        {
            if (string.IsNullOrEmpty(message)) return;
            float age = Time.time - messageTime;
            bool sticky = bike.State == BikeState.Crashed && !messageGood;
            if (age > 2.5f && !sticky) return;
            float alpha = sticky ? 1f : Mathf.Clamp01(2.5f - age);
            var c = messageGood ? Green : Red;
            c.a = alpha;
            var r = new Rect(0, Screen.height * 0.16f, Screen.width, 100 * s);
            GUI.color = new Color(0, 0, 0, 0.6f * alpha);
            GUI.Label(new Rect(r.x + 2 * s, r.y + 2 * s, r.width, r.height), message, center);
            GUI.color = c;
            GUI.Label(r, message, center);
            GUI.color = Color.white;
        }

        void DrawControls(float s)
        {
            string text =
                "Ctrl / X — ривок (вирвати колесо)      W / RT — газ: піднімає      S / LT — заднє гальмо: опускає\n" +
                "A D / лівий стік — поворот (у стопі — розворот)      Space / A — переднє гальмо: на швидкості робить стопі\n" +
                "W + Space на місці — бернаут      E / Y — встати на підножки      R / Back — респавн      H — сховати підказку\n" +
                "1 2 3 — транспорт      T — інша локація      Esc / Start — меню      F3 — FPS";
            float w = 1000 * s, h = 98 * s;
            var r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 16 * s, w, h);
            Box(r);
            var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(r, text, st);
        }

        static void Box(Rect r) => UiKit.CardFill(r, Back);
    }
}
