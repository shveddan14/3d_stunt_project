using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Трафік на трасах між містами. Траса — 4 смуги (по 2 в кожен бік, рух правосторонній).
    /// Машини їдуть 75–115 км/год, тримають дистанцію, обганяють повільніших лівою смугою і
    /// повертаються вправо, пригальмовують і сигналять, якщо попереду в смузі байк.
    /// Доїхавши до кінця траси (в'їзд у місто), машина зникає і з'являється на початку смуги,
    /// коли там ніхто не бачить.
    ///
    /// Машини кінематичні: їх не зіштовхнеш, а байк від удару падає.
    /// </summary>
    public class HighwayTraffic : MonoBehaviour
    {
        [Serializable]
        public class Road
        {
            [Tooltip("Вісь траси, точки кожні ~4 м.")]
            public Vector3[] points;
            [NonSerialized] public float[] dist;
            [NonSerialized] public Vector3[] right;
            [NonSerialized] public float length;
        }

        public Road[] roads;
        public HighwayCar[] cars;
        public WheelieBike bike;

        [Tooltip("Центри смуг від осі траси: ліва (швидка) і права.")]
        public float innerLane = 2.1f, outerLane = 6.2f;
        public float laneChangeSpeed = 1.6f;

        readonly Dictionary<int, List<HighwayCar>> groups = new Dictionary<int, List<HighwayCar>>();
        float respawnTimer;

        void Start()
        {
            if (bike == null) bike = FindFirstObjectByType<WheelieBike>();
            foreach (var r in roads) Prepare(r);
            foreach (var c in cars)
            {
                if (c == null) continue;
                c.Init(this);
                Place(c, true);
            }
        }

        static void Prepare(Road r)
        {
            int n = r.points.Length;
            r.dist = new float[n];
            r.right = new Vector3[n];
            for (int i = 1; i < n; i++) r.dist[i] = r.dist[i - 1] + Vector3.Distance(r.points[i - 1], r.points[i]);
            r.length = r.dist[n - 1];
            for (int i = 0; i < n; i++)
            {
                Vector3 t = r.points[Mathf.Min(n - 1, i + 1)] - r.points[Mathf.Max(0, i - 1)];
                t.y = 0f;
                r.right[i] = Vector3.Cross(Vector3.up, t.normalized);
            }
        }

        /// <summary>Точка на осі траси на відстані s від початку: позиція, напрямок, «праворуч».</summary>
        public static void Sample(Road r, float s, out Vector3 pos, out Vector3 tangent, out Vector3 right)
        {
            s = Mathf.Clamp(s, 0f, r.length);
            int lo = 0, hi = r.dist.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (r.dist[mid] <= s) lo = mid; else hi = mid;
            }
            float seg = Mathf.Max(0.001f, r.dist[hi] - r.dist[lo]);
            float t = (s - r.dist[lo]) / seg;
            pos = Vector3.Lerp(r.points[lo], r.points[hi], t);
            tangent = (r.points[hi] - r.points[lo]).normalized;
            right = Vector3.Lerp(r.right[lo], r.right[hi], t).normalized;
        }

        public float LaneOffset(int slot) => slot == 0 ? innerLane : outerLane;

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            LocateBike();

            // Групуємо машини: траса × напрямок, сортуємо за пройденим шляхом.
            foreach (var g in groups.Values) g.Clear();
            foreach (var c in cars)
            {
                if (c == null || !c.Active) continue;
                int key = c.road * 2 + (c.dir > 0 ? 0 : 1);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<HighwayCar>();
                list.Add(c);
            }
            foreach (var list in groups.Values)
            {
                list.Sort((a, b) => a.s.CompareTo(b.s));
                for (int i = 0; i < list.Count; i++) Drive(list, i, dt);
            }

            respawnTimer -= dt;
            if (respawnTimer <= 0f)
            {
                respawnTimer = 0.5f;
                TryRespawn();
            }
        }

        int bikeRoad = -1;
        float bikeS, bikeLat, bikeSpeedAlong;

        /// <summary>Де байк відносно трас: яка траса, скільки від її початку, наскільки вбік від осі.</summary>
        void LocateBike()
        {
            bikeRoad = -1;
            if (bike == null || bike.State != BikeState.Riding) return;
            Vector3 bp = bike.transform.position;
            float best = 14f * 14f;
            for (int r = 0; r < roads.Length; r++)
            {
                var road = roads[r];
                var pts = road.points;
                for (int i = 0; i < pts.Length; i++)
                {
                    Vector3 d = bp - pts[i];
                    if (Mathf.Abs(d.y) > 4f) continue;
                    d.y = 0f;
                    float m = d.sqrMagnitude;
                    if (m >= best) continue;
                    best = m;
                    Vector3 t = pts[Mathf.Min(pts.Length - 1, i + 1)] - pts[Mathf.Max(0, i - 1)];
                    t.y = 0f;
                    t.Normalize();
                    bikeRoad = r;
                    bikeS = Mathf.Clamp(road.dist[i] + Vector3.Dot(d, t), 0f, road.length);
                    bikeLat = Vector3.Dot(d, road.right[i]);
                    bikeSpeedAlong = Vector3.Dot(bike.transform.forward, t) * bike.Speed;
                }
            }
        }

        /// <summary>Найближча машина попереду в смузі (з урахуванням тих, хто перестроюється).</summary>
        static HighwayCar Leader(List<HighwayCar> list, int i, float offset, out float gap)
        {
            var me = list[i];
            for (int k = i + 1; k < list.Count; k++)
            {
                var o = list[k];
                if (Mathf.Abs(o.offset - offset) > 2.6f && Mathf.Abs(o.targetOffset - offset) > 2.6f) continue;
                gap = o.s - me.s - (o.length + me.length) * 0.5f;
                return o;
            }
            gap = float.MaxValue;
            return null;
        }

        /// <summary>Чи вільна смуга з offset на ділянці [s − back, s + front].</summary>
        static bool LaneClear(List<HighwayCar> list, HighwayCar me, float offset, float back, float front)
        {
            foreach (var o in list)
            {
                if (o == me) continue;
                if (Mathf.Abs(o.offset - offset) > 2.6f && Mathf.Abs(o.targetOffset - offset) > 2.6f) continue;
                float d = o.s - me.s;
                if (d > -back && d < front) return false;
            }
            return true;
        }

        void Drive(List<HighwayCar> list, int i, float dt)
        {
            var c = list[i];
            var road = roads[c.road];
            float target = c.cruise;

            var lead = Leader(list, i, c.targetOffset, out float gap);
            if (lead != null && gap < 90f)
                target = Mathf.Min(target, Mathf.Min(StopSpeed(gap - 6f), lead.speed + (gap - 6f - c.speed * 0.9f) * 0.25f));

            // Байк у смузі попереду — рахуємо вздовж траси (на поворотах «по прямій» не можна).
            bool bikeAhead = false;
            if (bikeRoad == c.road)
            {
                float sb = c.dir > 0 ? bikeS : road.length - bikeS;
                float ahead = sb - c.s;
                float side = Mathf.Abs(bikeLat - c.offset);
                // Поруч і ще не об'їхала з запасом — стоїть, поки не розминеться.
                if (ahead > -c.length * 0.5f - 1f && ahead <= c.length * 0.5f + 2f && side < 2.1f)
                {
                    bikeAhead = true;
                    target = 0f;
                }
                else if (ahead > 0f && ahead < 90f && Mathf.Min(side, Mathf.Abs(bikeLat - c.targetOffset)) < 2.6f)
                {
                    bikeAhead = true;
                    float bikeAlong = Mathf.Max(0f, bikeSpeedAlong * c.dir);
                    target = Mathf.Min(target, Mathf.Min(StopSpeed(ahead - c.length * 0.5f - 6f), bikeAlong + (ahead - 14f) * 0.3f));
                    if (ahead < 40f) c.Honk();
                }
            }

            // Обгін: повільна машина чи байк попереду — у ліву смугу, якщо вільно.
            c.laneTimer -= dt;
            bool blocked = bikeAhead || (lead != null && gap < 45f && lead.speed < c.cruise - 2f);
            if (c.laneTimer <= 0f && Mathf.Approximately(c.offset, c.targetOffset))
            {
                int other = 1 - c.slot;
                float otherOffset = c.dir * LaneOffset(other);
                if (blocked && c.slot == 1 && LaneClear(list, c, otherOffset, 30f, 40f))
                {
                    c.slot = 0;
                    c.targetOffset = otherOffset;
                    c.laneTimer = 4f;
                }
                else if (!blocked && c.slot == 0 && LaneClear(list, c, otherOffset, 20f, 60f) && UnityEngine.Random.value < 0.02f)
                {
                    c.slot = 1;           // тримайся правої
                    c.targetOffset = otherOffset;
                    c.laneTimer = 4f;
                }
                else if (blocked && c.slot == 0 && LaneClear(list, c, otherOffset, 25f, 40f))
                {
                    c.slot = 1;           // ліва зайнята повільним — праворуч вільно
                    c.targetOffset = otherOffset;
                    c.laneTimer = 4f;
                }
            }
            c.offset = Mathf.MoveTowards(c.offset, c.targetOffset, (bikeAhead ? 3.5f : laneChangeSpeed) * dt);

            float rate = target < c.speed ? 7f : 2.2f;
            c.speed = Mathf.MoveTowards(c.speed, Mathf.Max(0f, target), rate * dt);
            c.s += c.speed * dt;

            if (c.s > road.length - 2f)
            {
                c.SetActive(false); // в'їхала в місто — чекає на повторну появу
                return;
            }
            Place(c, false);
        }

        static float StopSpeed(float distance) => Mathf.Sqrt(2f * 5f * Mathf.Max(0f, distance));

        void Place(HighwayCar c, bool teleport)
        {
            var road = roads[c.road];
            float sc = c.dir > 0 ? c.s : road.length - c.s;
            Sample(road, sc, out var p, out var t, out var r);
            Vector3 fwd = t * c.dir;
            // Під час перестроювання машина трохи повертає в бік нової смуги.
            float steer = Mathf.Clamp(c.targetOffset - c.offset, -1f, 1f) * c.dir * 0.06f;
            Vector3 look = (fwd + r * steer).normalized;
            Vector3 pos = p + r * c.offset + Vector3.up * 0.02f;
            c.Move(pos, Quaternion.LookRotation(look, Vector3.up), teleport);
        }

        /// <summary>Машини, що доїхали до кінця, з'являються на початку своєї смуги — коли там нікого й ніхто не бачить.</summary>
        void TryRespawn()
        {
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            foreach (var c in cars)
            {
                if (c == null || c.Active) continue;
                var road = roads[c.road];
                float startS = 3f;
                float sc = c.dir > 0 ? startS : road.length - startS;
                Sample(road, sc, out var p, out _, out _);
                if ((p - camPos).sqrMagnitude < 140f * 140f) continue;
                int key = c.road * 2 + (c.dir > 0 ? 0 : 1);
                c.slot = UnityEngine.Random.value < 0.6f ? 1 : 0;
                c.offset = c.targetOffset = c.dir * LaneOffset(c.slot);
                c.s = startS;
                if (groups.TryGetValue(key, out var list) && !LaneClear(list, c, c.offset, 5f, 45f)) continue;
                c.speed = c.cruise * 0.85f;
                c.SetActive(true);
                Place(c, true);
            }
        }
    }
}
