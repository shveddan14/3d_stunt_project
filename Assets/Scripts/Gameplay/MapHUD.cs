using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Міні-мапа (справа внизу, обертається разом з гравцем — «вперед» завжди вгору) і велика карта на M:
    /// увесь світ, місця з назвами (закриті — сірі з ціною), де ти зараз, інші гравці в мультиплеєрі.
    /// </summary>
    public class MapHUD : MonoBehaviour
    {
        public static bool BigOpen { get; private set; }
        static int closedFrame = -1;
        /// <summary>Esc, що закрив карту, не повинен відкрити меню.</summary>
        public static bool ConsumedEscThisFrame => Time.frameCount == closedFrame;

        [Tooltip("Скільки метрів видно від центру міні-мапи до краю.")]
        public float minimapRadius = 230f;

        WheelieBike bike;
        Texture2D arrow, dot;
        RenderTexture miniRT;
        GUIStyle label, labelLocked, title, hint, north;
        float lastScale = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject("MapHUD");
            DontDestroyOnLoad(go);
            go.AddComponent<MapHUD>();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || MainMenu.IsOpen) { if (BigOpen) BigOpen = false; return; }
            if (kb.mKey.wasPressedThisFrame) BigOpen = !BigOpen;
            else if (BigOpen && kb.escapeKey.wasPressedThisFrame)
            {
                BigOpen = false;
                closedFrame = Time.frameCount;
            }
        }

        Vector3 PlayerPos => OnFoot.Instance != null && OnFoot.Instance.Active ? OnFoot.Instance.transform.position : bike.transform.position;
        float PlayerHeading => OnFoot.Instance != null && OnFoot.Instance.Active ? OnFoot.Instance.Yaw : bike.Heading;

        void BuildStyles(float s)
        {
            lastScale = s;
            label = UiKit.Style(UiKit.Heavy, 18 * s, Color.white, UiKit.HeavyFS, TextAnchor.MiddleCenter);
            labelLocked = UiKit.Style(UiKit.Body, 16 * s, new Color(1f, 1f, 1f, 0.6f), FontStyle.Bold, TextAnchor.MiddleCenter);
            title = UiKit.Style(UiKit.Heavy, 44 * s, Color.white, UiKit.HeavyFS);
            hint = UiKit.Style(UiKit.Body, 18 * s, UiKit.Grey, FontStyle.Bold, TextAnchor.MiddleCenter);
            north = UiKit.Style(UiKit.Heavy, 14 * s, Color.white, UiKit.HeavyFS, TextAnchor.MiddleCenter);
            if (arrow == null) arrow = MakeArrow(64);
            if (dot == null) dot = MakeDot(32);
        }

        void OnGUI()
        {
            var map = WorldMap.Instance;
            if (map == null || map.texture == null || MainMenu.IsOpen) return;
            if (bike == null) bike = FindFirstObjectByType<WheelieBike>();
            if (bike == null) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || label == null) BuildStyles(s);

            if (BigOpen) DrawBigMap(map, s);
            else DrawMinimap(map, s);
        }

        // ------------------------------------------------------------ Міні-мапа

        void DrawMinimap(WorldMap map, float s)
        {
            float size = 230 * s;
            var r = new Rect(Screen.width - size - 28 * s, Screen.height - size - 64 * s, size, size);
            UiKit.CardFill(new Rect(r.x - 6 * s, r.y - 6 * s, r.width + 12 * s, r.height + 12 * s), new Color(0.03f, 0.03f, 0.04f, 0.7f));

            float ppm = size * 0.5f / minimapRadius;              // пікселів на метр
            float texW = map.MetersPerUV_X * ppm, texH = map.MetersPerUV_Y * ppm;
            Vector2 uv = map.ToUV(PlayerPos);
            float heading = PlayerHeading;

            // Карту малюємо в окрему текстуру з поворотом — так вона не вилазить за рамку.
            int rtSize = Mathf.RoundToInt(size);
            if (miniRT == null || miniRT.width != rtSize)
            {
                if (miniRT != null) miniRT.Release();
                miniRT = new RenderTexture(rtSize, rtSize, 0, RenderTextureFormat.ARGB32) { name = "Minimap" };
            }
            if (Event.current.type == EventType.Repaint)
            {
                var prev = RenderTexture.active;
                RenderTexture.active = miniRT;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, rtSize, rtSize, 0);
                GL.Clear(true, true, new Color(0.2f, 0.27f, 0.17f));
                var cc = new Vector3(rtSize * 0.5f, rtSize * 0.5f, 0f);
                GL.MultMatrix(Matrix4x4.Translate(cc) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -heading)) * Matrix4x4.Translate(-cc));
                Graphics.DrawTexture(new Rect(cc.x - uv.x * texW, cc.y - (1f - uv.y) * texH, texW, texH), map.texture);
                GL.PopMatrix();
                RenderTexture.active = prev;
            }
            GUI.DrawTexture(r, miniRT);

            GUI.BeginGroup(r);
            var c = new Vector2(size * 0.5f, size * 0.5f);
            // Інші гравці.
            foreach (var p in NetRider.All)
            {
                if (p == null || p.IsOwner) continue;
                Vector2 rel = Rel(p.HeadPosition - PlayerPos, heading) * ppm;
                if (rel.magnitude > size * 0.48f) rel = rel.normalized * size * 0.48f;
                GUI.color = UiKit.Gold;
                GUI.DrawTexture(new Rect(c.x + rel.x - 6 * s, c.y - rel.y - 6 * s, 12 * s, 12 * s), dot);
                GUI.color = Color.white;
            }
            // Гравець — стрілка вгору.
            GUI.color = UiKit.Red;
            GUI.DrawTexture(new Rect(c.x - 11 * s, c.y - 13 * s, 22 * s, 26 * s), arrow);
            GUI.color = Color.white;
            GUI.EndGroup();

            // Північ на рамці.
            Vector2 n = Rel(Vector3.forward, heading).normalized;
            Vector2 np = new Vector2(r.center.x + n.x * size * 0.5f, r.center.y - n.y * size * 0.5f);
            var nr = new Rect(np.x - 13 * s, np.y - 13 * s, 26 * s, 26 * s);
            UiKit.PillFill(nr, UiKit.Red);
            GUI.Label(nr, "Пн", north);
            GUI.Label(new Rect(r.x, r.yMax + 8 * s, r.width, 22 * s), "M — карта", hint);
            var dn = DayNight.Instance;
            if (dn != null)
            {
                int h = Mathf.FloorToInt(dn.Hour), m = Mathf.FloorToInt((dn.Hour - h) * 60f);
                string clock = $"{h:00}:{m:00} · {dn.WeatherName}";
                float cw = UiKit.PillWidth(clock, hint, s);
                var cr = new Rect(r.center.x - cw * 0.5f, r.y - 46 * s, cw, 30 * s);
                UiKit.PillFill(cr, new Color(0.03f, 0.03f, 0.04f, 0.7f));
                GUI.Label(cr, clock, hint);
            }
        }

        /// <summary>Вектор у світі → координати міні-мапи (x — праворуч, y — вгору), коли «вперед» = вгору.</summary>
        static Vector2 Rel(Vector3 d, float heading)
        {
            var q = Quaternion.Euler(0f, -heading, 0f) * d;
            return new Vector2(q.x, q.z);
        }

        // ------------------------------------------------------------ Велика карта

        void DrawBigMap(WorldMap map, float s)
        {
            UiKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.03f, 0.82f));
            float margin = 70 * s, top = 110 * s;
            float aspect = map.MetersPerUV_X / map.MetersPerUV_Y;
            float mw = Screen.width - margin * 2, mh = Screen.height - top - margin;
            if (mw / mh > aspect) mw = mh * aspect; else mh = mw / aspect;
            var r = new Rect((Screen.width - mw) * 0.5f, top, mw, mh);
            UiKit.CardFill(new Rect(r.x - 8 * s, r.y - 8 * s, r.width + 16 * s, r.height + 16 * s), new Color(1f, 1f, 1f, 0.08f));
            GUI.DrawTexture(r, map.texture);
            UiKit.Chrome(new Rect(r.x, 30 * s, 600 * s, 70 * s), "Карта", title, s);

            Vector2 ToScreen(Vector3 w)
            {
                var uv = map.ToUV(w);
                return new Vector2(r.x + uv.x * r.width, r.y + (1f - uv.y) * r.height);
            }

            // Місця.
            if (map.labels != null)
                foreach (var l in map.labels)
                {
                    Vector2 p = ToScreen(l.position);
                    bool unlocked = l.place < 0 || Progress.PlaceUnlocked(l.place);
                    string text = unlocked ? l.name : $"{l.name} · {Progress.Money(Progress.Places[Mathf.Clamp(l.place, 0, Progress.Places.Length - 1)].price)}";
                    var st = unlocked ? label : labelLocked;
                    float w = UiKit.PillWidth(text, st, s);
                    var lr = new Rect(p.x - w * 0.5f, p.y - 17 * s, w, 34 * s);
                    UiKit.PillFill(lr, unlocked ? new Color(0f, 0f, 0f, 0.65f) : new Color(0.1f, 0.1f, 0.1f, 0.55f));
                    if (unlocked) UiKit.PillOutline(lr, new Color(1f, 1f, 1f, 0.35f));
                    GUI.Label(lr, text, st);
                }

            // Депо — тут робота водієм тролейбуса (автобуса).
            foreach (var bus in PlayerBus.All)
            {
                Vector2 p = ToScreen(bus.DepotPosition);
                string text = $"Депо · {(bus.trolley ? "тролейбус" : "автобус")} №{bus.routeNumber}";
                float w = UiKit.PillWidth(text, label, s);
                var lr = new Rect(p.x - w * 0.5f, p.y - 17 * s, w, 34 * s);
                UiKit.PillFill(lr, new Color(0.05f, 0.3f, 0.12f, 0.8f));
                UiKit.PillOutline(lr, new Color(0.4f, 1f, 0.5f, 0.6f));
                GUI.Label(lr, text, label);
            }

            // Інші гравці.
            foreach (var p in NetRider.All)
            {
                if (p == null || p.IsOwner) continue;
                Vector2 sp = ToScreen(p.HeadPosition);
                GUI.color = UiKit.Gold;
                GUI.DrawTexture(new Rect(sp.x - 7 * s, sp.y - 7 * s, 14 * s, 14 * s), dot);
                GUI.color = Color.white;
                UiKit.Shadowed(new Rect(sp.x - 100 * s, sp.y - 30 * s, 200 * s, 22 * s), p.Nick, hint, s);
            }

            // Ти — стрілка за напрямком руху.
            Vector2 me = ToScreen(PlayerPos);
            var old = GUI.matrix;
            GUIUtility.RotateAroundPivot(PlayerHeading, me);
            GUI.color = UiKit.Red;
            GUI.DrawTexture(new Rect(me.x - 12 * s, me.y - 14 * s, 24 * s, 28 * s), arrow);
            GUI.color = Color.white;
            GUI.matrix = old;
            UiKit.Shadowed(new Rect(me.x - 60 * s, me.y + 14 * s, 120 * s, 22 * s), "ти", hint, s);

            GUI.Label(new Rect(0, Screen.height - 46 * s, Screen.width, 30 * s),
                "M / Esc — закрити      сірі місця ще закриті — відкриваються в меню за гроші", hint);
        }

        // ------------------------------------------------------------ Текстури

        static Texture2D MakeArrow(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Наконечник угорі (у текстурі y вгору = верх картинки на екрані).
                float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n;
                float halfW = 0.46f * (1f - v);                // ширшає донизу
                bool body = v > 0.04f && v < 0.98f && Mathf.Abs(u) < halfW;
                bool notch = v < 0.3f && Mathf.Abs(u) < (0.3f - v) * 0.9f; // виріз знизу
                float a = body && !notch ? 1f : 0f;
                bool edge = a > 0f && (Mathf.Abs(u) > halfW - 0.06f || v < 0.08f);
                t.SetPixel(x, y, edge ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            return t;
        }

        static Texture2D MakeDot(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude / (n * 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 6f)));
            }
            t.Apply();
            return t;
        }
    }
}
