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

        string message;
        bool messageGood;
        float messageTime;

        GUIStyle big, normal, small, center;
        float lastScale = -1f;

        static readonly Color Green = new Color(0.25f, 0.85f, 0.35f);
        static readonly Color Yellow = new Color(0.95f, 0.8f, 0.2f);
        static readonly Color Red = new Color(0.9f, 0.25f, 0.2f);
        static readonly Color Back = new Color(0f, 0f, 0f, 0.45f);

        void OnEnable()
        {
            if (scoring != null) scoring.Message += OnMessage;
        }

        void OnDisable()
        {
            if (scoring != null) scoring.Message -= OnMessage;
        }

        void OnMessage(string text, bool good)
        {
            message = text;
            messageGood = good;
            messageTime = Time.time;
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) showControls = !showControls;
        }

        void BuildStyles(float s)
        {
            lastScale = s;
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(34 * s), fontStyle = FontStyle.Bold };
            normal = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s) };
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(15 * s) };
            center = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(30 * s) };
            foreach (var st in new[] { big, normal, small, center }) st.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (bike == null || scoring == null) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || big == null) BuildStyles(s);

            DrawStats(s);
            DrawAngleGauge(s);
            DrawMessage(s);
            if (showControls) DrawControls(s);
        }

        void DrawStats(float s)
        {
            float x = 24 * s, y = 20 * s, w = 430 * s;
            Box(new Rect(x - 10 * s, y - 8 * s, w, 250 * s));

            GUI.Label(new Rect(x, y, w, 44 * s), $"Очки: {scoring.TotalScore}", big);
            y += 48 * s;
            GUI.Label(new Rect(x, y, w, 30 * s), $"{bike.profile.displayName} · {bike.SpeedKmh:0} км/год", normal);
            y += 34 * s;

            if (scoring.Active)
            {
                GUI.color = Yellow;
                GUI.Label(new Rect(x, y, w, 30 * s),
                    $"Вілі: {scoring.CurrentDistance:0.0} м · {scoring.CurrentTime:0.0} с · +{Mathf.RoundToInt(scoring.PendingScore)}",
                    normal);
                GUI.color = Color.white;
                y += 30 * s;
                string mode = bike.AtTwelveOClock ? "12 ГОДИН!" : bike.Standing ? "стоячи" : "сидячи";
                GUI.Label(new Rect(x, y, w, 30 * s), $"Режим: {mode}", normal);
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 30 * s), bike.Standing ? "Стоїш на підножках" : "Сидиш", normal);
                y += 30 * s;
                GUI.Label(new Rect(x, y, w, 30 * s), " ", normal);
            }
            y += 38 * s;

            GUI.Label(new Rect(x, y, w, 24 * s), $"Рекорд вілі: {scoring.BestDistance:0.0} м", small);
            y += 22 * s;
            GUI.Label(new Rect(x, y, w, 24 * s), $"Найбільше за одне вілі: {scoring.BestWheelieScore}", small);
            y += 22 * s;
            GUI.Label(new Rect(x, y, w, 24 * s), $"Найдовше 12 годин: {scoring.BestTwelveOClock:0.0} с", small);
        }

        void DrawAngleGauge(float s)
        {
            var p = bike.profile;
            float maxAngle = p.CrashAngle;
            float h = 380 * s, w = 34 * s;
            float x = Screen.width - 120 * s, y = (Screen.height - h) * 0.5f;

            Box(new Rect(x - 14 * s, y - 40 * s, w + 90 * s, h + 80 * s));

            // Зони знизу вгору.
            Band(x, y, w, h, 0f, p.minWheelieAngle, maxAngle, new Color(0.4f, 0.4f, 0.4f));
            Band(x, y, w, h, p.minWheelieAngle, p.GreenZoneMin, maxAngle, Yellow);
            Band(x, y, w, h, p.GreenZoneMin, p.GreenZoneMax, maxAngle, Green);
            Band(x, y, w, h, p.GreenZoneMax, maxAngle, maxAngle, Red);

            // Точка балансу.
            float by = y + h - h * (p.balancePoint / maxAngle);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x - 4 * s, by - 1 * s, w + 8 * s, 2 * s), Texture2D.whiteTexture);

            // Поточний кут.
            float a = Mathf.Clamp(bike.Pitch, 0f, maxAngle);
            float my = y + h - h * (a / maxAngle);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 10 * s, my - 4 * s, w + 20 * s, 8 * s), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x - 8 * s, my - 2 * s, w + 16 * s, 4 * s), Texture2D.whiteTexture);

            GUI.Label(new Rect(x - 6 * s, y - 34 * s, 120 * s, 28 * s), "Кут", normal);
            GUI.Label(new Rect(x + w + 8 * s, my - 14 * s, 80 * s, 28 * s), $"{bike.Pitch:0}°", normal);
            GUI.Label(new Rect(x + w + 8 * s, by - 34 * s, 80 * s, 22 * s), "баланс", small);
        }

        static void Band(float x, float y, float w, float h, float from, float to, float max, Color c)
        {
            if (to <= from) return;
            float y0 = y + h - h * (to / max);
            float y1 = y + h - h * (from / max);
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, y0, w, y1 - y0), Texture2D.whiteTexture);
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
            var r = new Rect(0, Screen.height * 0.18f, Screen.width, 60 * s);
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
                "A D / лівий стік — поворот      Space / A — переднє гальмо\n" +
                "E / Y — встати на підножки      R / Back — респавн      H — сховати підказку";
            float w = 900 * s, h = 76 * s;
            var r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 16 * s, w, h);
            Box(r);
            var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(r, text, st);
        }

        static void Box(Rect r)
        {
            GUI.color = Back;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
