using System.Linq;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Мультиплеєр у грі: нік і поточний трюк над байком кожного гравця, таблиця очок сесії
    /// праворуч угорі (Tab — сховати/показати) і код гри для друзів.
    /// </summary>
    public class MultiplayerHUD : MonoBehaviour
    {
        bool showTable = true;
        GUIStyle nameStyle, trickStyle, row, title;
        float lastScale = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject("MultiplayerHUD");
            DontDestroyOnLoad(go);
            go.AddComponent<MultiplayerHUD>();
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame) showTable = !showTable;
        }

        void OnGUI()
        {
            var ns = NetSession.Instance;
            if (ns == null || !ns.InSession || MainMenu.IsOpen) return;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            if (!Mathf.Approximately(s, lastScale) || nameStyle == null)
            {
                lastScale = s;
                nameStyle = UiKit.Style(UiKit.Heavy, 20 * s, Color.white, UiKit.HeavyFS, TextAnchor.MiddleCenter);
                trickStyle = UiKit.Style(UiKit.Body, 16 * s, UiKit.Gold, FontStyle.Bold, TextAnchor.MiddleCenter);
                row = UiKit.Style(UiKit.Body, 18 * s, Color.white, FontStyle.Bold);
                title = UiKit.Style(UiKit.Heavy, 20 * s, UiKit.Gold, UiKit.HeavyFS);
            }

            // Ніки над іншими гравцями.
            var cam = Camera.main;
            if (cam != null)
                foreach (var r in NetRider.All)
                {
                    if (r == null || r.IsOwner || !r.Visible) continue;
                    Vector3 sp = cam.WorldToScreenPoint(r.HeadPosition);
                    if (sp.z <= 0f) continue;
                    float dist = sp.z;
                    if (dist > 120f) continue;
                    float y = Screen.height - sp.y;
                    string nm = r.Nick;
                    float w = UiKit.PillWidth(nm, nameStyle, s);
                    var rect = new Rect(sp.x - w * 0.5f, y - 18 * s, w, 34 * s);
                    UiKit.PillFill(rect, new Color(0f, 0f, 0f, 0.55f));
                    GUI.Label(rect, nm, nameStyle);
                    if (!string.IsNullOrEmpty(r.Trick))
                        UiKit.Shadowed(new Rect(sp.x - 150 * s, y - 46 * s, 300 * s, 26 * s), r.Trick, trickStyle, s);
                }

            // Таблиця сесії.
            if (!showTable) return;
            var players = NetRider.All.Where(p => p != null).OrderByDescending(p => p.Score).ToList();
            float x = Screen.width - 330 * s, top = 24 * s, h = (64 + players.Count * 30) * s;
            UiKit.CardFill(new Rect(x - 12 * s, top - 10 * s, 316 * s, h + 30 * s), new Color(0.05f, 0.05f, 0.06f, 0.62f));
            GUI.Label(new Rect(x, top, 300 * s, 28 * s), $"Гравці {players.Count}/{NetSession.MaxPlayers} · код {ns.Current.Code}", title);
            float yy = top + 36 * s;
            int place = 1;
            foreach (var p in players)
            {
                var st = new GUIStyle(row);
                if (p.IsOwner) st.normal.textColor = UiKit.Gold;
                GUI.Label(new Rect(x, yy, 30 * s, 26 * s), place.ToString(), st);
                GUI.Label(new Rect(x + 28 * s, yy, 180 * s, 26 * s), p.Nick, new GUIStyle(st) { clipping = TextClipping.Clip });
                GUI.Label(new Rect(x + 200 * s, yy, 90 * s, 26 * s), p.Score.ToString(), new GUIStyle(st) { alignment = TextAnchor.UpperRight });
                yy += 30 * s;
                place++;
            }
            GUI.Label(new Rect(x, yy + 2 * s, 300 * s, 22 * s), "Tab — сховати", UiKit.Style(UiKit.Body, 14 * s, UiKit.Grey));
        }
    }
}
