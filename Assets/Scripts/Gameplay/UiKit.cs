using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Спільний стиль інтерфейсу (IMGUI): жирний шрифт з системи, «хромований» текст,
    /// заокруглені плашки і кнопки-пігулки, градієнти. Текстури генеруються кодом.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Red = new Color(0.96f, 0.22f, 0.17f);
        public static readonly Color Gold = new Color(0.98f, 0.8f, 0.25f);
        public static readonly Color Green = new Color(0.3f, 0.88f, 0.4f);
        public static readonly Color Grey = new Color(1f, 1f, 1f, 0.62f);
        public static readonly Color PillDark = new Color(0.1f, 0.1f, 0.11f, 0.72f);
        public static readonly Color Silver = new Color(0.66f, 0.68f, 0.73f);

        static Font heavy, body;
        static Texture2D pill, pillRing, card, fadeLeft, fadeBottom;
        static GUIStyle pillStyle, ringStyle, cardStyle;

        /// <summary>Тестовий перемикач: примусово вбудований шрифт (як на Windows).</summary>
        public static bool ForceBuiltinFont;

        /// <summary>Масивний шрифт для заголовків і пунктів меню (з кирилицею).</summary>
        public static Font Heavy => heavy != null ? heavy : heavy = OsFont(new[] { "Arial Black" });
        public static Font Body => body != null ? body : body = OsFont(new[] { "Helvetica Neue" });

        /// <summary>
        /// Системний шрифт — лише на Mac і лише якщо він справді встановлений. Інакше (Windows тощо) —
        /// вбудований у Unity шрифт з кирилицею: він є в кожній збірці, тож текст не зникне.
        /// </summary>
        static Font OsFont(string[] names)
        {
            bool mac = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
            if (mac && !ForceBuiltinFont)
            {
                var installed = Font.GetOSInstalledFontNames();
                foreach (var n in names)
                    if (System.Array.IndexOf(installed, n) >= 0)
                        return Font.CreateDynamicFontFromOSFont(n, 48);
            }
            return Builtin;
        }

        /// <summary>Накреслення для «масивного» тексту: вбудований шрифт робимо жирним.</summary>
        public static FontStyle HeavyFS => Heavy == Builtin ? FontStyle.Bold : FontStyle.Normal;

        static Font builtin;
        static Font Builtin => builtin != null ? builtin : builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>Скинути кеш шрифтів (після зміни ForceBuiltinFont).</summary>
        public static void ResetFonts() { heavy = null; body = null; }

        public static GUIStyle Style(Font font, float size, Color color, FontStyle fs = FontStyle.Normal, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            var st = new GUIStyle(GUI.skin.label)
            {
                font = font,
                fontSize = Mathf.Max(8, Mathf.RoundToInt(size)),
                fontStyle = fs,
                alignment = anchor,
                richText = true,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            };
            st.normal.textColor = color;
            return st;
        }

        /// <summary>Хромований текст: тінь, сріблястий низ і білий верх.</summary>
        public static void Chrome(Rect r, string text, GUIStyle st, float s)
        {
            var old = st.normal.textColor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.55f);
            GUI.Label(new Rect(r.x + 2 * s, r.y + 4 * s, r.width, r.height), text, st);
            st.normal.textColor = Silver;
            GUI.Label(r, text, st);
            // Верхня половина літер — біла (як відблиск на металі).
            GUI.BeginGroup(new Rect(r.x, r.y, r.width + 40 * s, r.height * 0.56f));
            st.normal.textColor = Color.white;
            GUI.Label(new Rect(0f, 0f, r.width, r.height), text, st);
            GUI.EndGroup();
            st.normal.textColor = old;
        }

        public static void Shadowed(Rect r, string text, GUIStyle st, float s)
        {
            var old = st.normal.textColor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.5f);
            GUI.Label(new Rect(r.x + 1.5f * s, r.y + 2.5f * s, r.width, r.height), text, st);
            st.normal.textColor = old;
            GUI.Label(r, text, st);
        }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Заокруглена плашка (кінці — півкола).</summary>
        public static void PillFill(Rect r, Color c) => Draw(r, c, PillStyle);
        public static void PillOutline(Rect r, Color c) => Draw(r, c, RingStyle);
        public static void CardFill(Rect r, Color c) => Draw(r, c, CardStyle);

        static void Draw(Rect r, Color c, GUIStyle st)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = c;
            st.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        /// <summary>Затемнення зліва (під меню) і знизу — щоб текст читався на будь-якому фоні.</summary>
        public static void Vignette(float leftPortion)
        {
            if (fadeLeft == null) fadeLeft = Gradient(256, 1, x => Mathf.Pow(1f - x, 1.6f) * 0.88f);
            if (fadeBottom == null) fadeBottom = Gradient(1, 128, t => t * t * 0.75f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width * leftPortion, Screen.height), fadeLeft);
            GUI.DrawTexture(new Rect(0, Screen.height * 0.62f, Screen.width, Screen.height * 0.38f), fadeBottom);
        }

        /// <summary>Пігулка-кнопка з текстом. selected — біла з темним текстом.</summary>
        public static bool Pill(Rect r, string text, GUIStyle st, bool selected, bool dim = false)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (selected) PillFill(r, new Color(0.96f, 0.96f, 0.95f));
            else
            {
                PillFill(r, hover ? new Color(0.2f, 0.2f, 0.22f, 0.85f) : PillDark);
                PillOutline(r, new Color(1f, 1f, 1f, hover ? 0.45f : 0.22f));
            }
            var old = st.normal.textColor;
            st.normal.textColor = selected ? new Color(0.08f, 0.08f, 0.09f) : dim ? new Color(1f, 1f, 1f, 0.4f) : new Color(1f, 1f, 1f, 0.78f);
            GUI.Label(r, text, st);
            st.normal.textColor = old;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        public static float PillWidth(string text, GUIStyle st, float s) => st.CalcSize(new GUIContent(text)).x + 40 * s;

        static GUIStyle PillStyle => pillStyle ??= Sliced(pill = pill != null ? pill : Rounded(64, 32, false), 31);
        static GUIStyle RingStyle => ringStyle ??= Sliced(pillRing = pillRing != null ? pillRing : Rounded(64, 32, true), 31);
        static GUIStyle CardStyle => cardStyle ??= Sliced(card = card != null ? card : Rounded(48, 18, false), 20);

        static GUIStyle Sliced(Texture2D tex, int border)
        {
            var st = new GUIStyle();
            st.normal.background = tex;
            st.border = new RectOffset(border, border, border, border);
            return st;
        }

        /// <summary>Біла заокруглена текстура (або лише обвідка) з м'якими краями.</summary>
        static Texture2D Rounded(int size, float radius, bool ring)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float qx = Mathf.Max(Mathf.Abs(px - half) - (half - radius), 0f);
                float qy = Mathf.Max(Mathf.Abs(py - half) - (half - radius), 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - radius; // < 0 — всередині
                float a = Mathf.Clamp01(0.5f - d);
                if (ring) a = Mathf.Min(a, Mathf.Clamp01(d + 2.5f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        static Texture2D Gradient(int w, int h, System.Func<float, float> alpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float t = w > 1 ? x / (w - 1f) : 1f - y / (h - 1f); // по горизонталі — зліва направо; по вертикалі — знизу вгору
                tex.SetPixel(x, y, new Color(0.02f, 0.02f, 0.03f, alpha(t)));
            }
            tex.Apply();
            return tex;
        }
    }
}
