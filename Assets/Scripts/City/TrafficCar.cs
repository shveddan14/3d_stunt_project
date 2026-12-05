using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Машина міського трафіку. Їде по правій смузі від перехрестя до перехрестя, на перехресті
    /// випадково їде прямо або повертає (кривою Безьє), стоїть на червоне, тримає дистанцію до машини
    /// попереду, гальмує перед байком і сигналить.
    ///
    /// Тіло кінематичне: машину не зіштовхнеш, а от байк від удару об неї падає.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TrafficCar : MonoBehaviour, ITransitVehicle
    {
        [Tooltip("Місто, до якого належить машина.")]
        public TrafficSystem system;

        [Header("Старт (задає генератор)")]
        [Tooltip("Перехрестя, з якого машина виїжджає на старті.")]
        public int startI, startJ, startDir;
        [Range(0f, 1f)] public float startProgress;

        [Header("Їзда")]
        public float maxSpeed = 11f;
        public float accel = 2.5f;
        public float brake = 6f;
        [Tooltip("Комфортне сповільнення для розрахунку гальмівного шляху.")]
        public float plannedDecel = 4f;
        public float length = 4.4f;

        [Header("Візуал")]
        public Transform[] wheels;
        public float wheelRadius = 0.33f;

        [Header("Міський транспорт (тролейбус, автобус)")]
        [Tooltip("Маршрут по колу: перехрестя-повороти. Порожньо — звичайна машина, що їде куди заманеться.")]
        public Vector2Int[] route;
        [Tooltip("Зупинки на маршруті.")]
        public BusStop[] stops;
        [Tooltip("Пасажири в салоні: видимий — місце зайняте.")]
        public GameObject[] seats;
        [Tooltip("Двері (праворуч), у координатах транспорту.")]
        public Vector3[] doors;
        [Tooltip("Скільки стоїть на зупинці, с.")]
        public float dwellTime = 5f;

        public float Speed { get; private set; }
        public Vector3 Forward => transform.forward;
        /// <summary>Зараз проїжджає перехрестя.</summary>
        public bool InIntersection => turning;

        TrafficSystem sys;
        Rigidbody rb;
        AudioSource horn;
        float honkCooldown;
        float stuckTime;   // скільки стоїмо не на червоне — запобіжник від заторів
        float ignoreCarsFor;

        // Поточна ділянка: або пряма смуга, або проїзд перехрестя кривою.
        bool turning;
        Vector3 segA, segB;          // пряма
        Vector3 p0, p1, p2;          // крива
        float turnLen, turnT;
        float segPos, segLen;
        int toI, toJ, dir;           // їдемо до перехрестя (toI, toJ) з напрямком dir
        int nextDir;
        float wheelAngle;
        int fromI, fromJ, routeNext;
        BusStop lastStop, atStop;
        float dwell;

        public int PassengerCount
        {
            get
            {
                int n = 0;
                if (seats != null) foreach (var s in seats) if (s != null && s.activeSelf) n++;
                return n;
            }
        }
        public int FreeSeats => (seats != null ? seats.Length : 0) - PassengerCount;

        /// <summary>Хтось зайшов у салон — сідає на випадкове вільне місце.</summary>
        public void AddPassenger() => SetRandomSeat(false, true);
        /// <summary>Хтось вийшов — звільняє випадкове місце.</summary>
        public void RemovePassenger() => SetRandomSeat(true, false);

        void SetRandomSeat(bool from, bool to)
        {
            if (seats == null || seats.Length == 0) return;
            int start = Random.Range(0, seats.Length);
            for (int k = 0; k < seats.Length; k++)
            {
                var s = seats[(start + k) % seats.Length];
                if (s != null && s.activeSelf == from) { s.SetActive(to); return; }
            }
        }

        /// <summary>Точка біля дверей k на тротуарі (у світі).</summary>
        public Vector3 DoorWorld(int k)
        {
            if (doors == null || doors.Length == 0) return transform.position + transform.right * 1.6f;
            return transform.TransformPoint(doors[k % doors.Length]);
        }

        void Start()
        {
            sys = system != null ? system : TrafficSystem.Instance;
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (sys == null)
            {
                enabled = false;
                return;
            }
            sys.cars.Add(this);

            horn = gameObject.AddComponent<AudioSource>();
            horn.clip = TrafficSystem.HonkClip;
            horn.spatialBlend = 1f;
            horn.minDistance = 4f;
            horn.maxDistance = 70f;
            horn.volume = 0.7f;
            horn.playOnAwake = false;

            if (route != null && route.Length > 1) routeNext = 1;
            BeginSegment(startI, startJ, startDir);
            segPos = segLen * startProgress;
            Speed = maxSpeed * 0.6f;
            Place(segA + (segB - segA).normalized * segPos, (segB - segA).normalized, true);
        }

        void OnDestroy()
        {
            if (sys != null) sys.cars.Remove(this);
        }

        void BeginSegment(int fromI, int fromJ, int d)
        {
            TrafficSystem.Step(d, out int di, out int dj);
            dir = d;
            this.fromI = fromI;
            this.fromJ = fromJ;
            if (lastStop != null && (lastStop.i != fromI || lastStop.j != fromJ || lastStop.dir != d)) lastStop = null;
            toI = fromI + di;
            toJ = fromJ + dj;
            segA = sys.LaneStart(fromI, fromJ, d);
            segB = sys.LaneEnd(toI, toJ, d);
            segLen = Vector3.Distance(segA, segB);
            segPos = 0f;
            turning = false;
            nextDir = ChooseNextDir(toI, toJ, d);
        }

        /// <summary>Прямо — найчастіше, поворот — рідше, розворот — лише в глухому куті.</summary>
        int ChooseNextDir(int i, int j, int d)
        {
            if (route != null && route.Length > 1)
            {
                // Маршрут: їдемо до наступного повороту, там беремо наступний.
                if (route[routeNext].x == i && route[routeNext].y == j) routeNext = (routeNext + 1) % route.Length;
                Vector2Int t = route[routeNext];
                int want = t.x > i ? 1 : t.x < i ? 3 : t.y > j ? 0 : 2;
                if (sys.HasRoad(i, j, want)) return want;
            }
            int straight = d, right = (d + 1) & 3, left = (d + 3) & 3, back = (d + 2) & 3;
            float r = Random.value;
            int[] order = r < 0.5f ? new[] { straight, right, left }
                        : r < 0.75f ? new[] { right, straight, left }
                        : new[] { left, straight, right };
            foreach (int nd in order)
                if (sys.HasRoad(i, j, nd)) return nd;
            return back;
        }

        void BeginTurn()
        {
            turning = true;
            p0 = sys.LaneEnd(toI, toJ, dir);
            p2 = sys.LaneStart(toI, toJ, nextDir);
            p1 = sys.TurnControl(toI, toJ, dir, nextDir);
            if (nextDir == ((dir + 2) & 3)) p1 = sys.Node(toI, toJ) + TrafficSystem.Dir(dir) * 2f; // розворот
            turnLen = Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2);
            turnT = 0f;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            honkCooldown -= dt;
            ignoreCarsFor -= dt;
            float target = turning ? maxSpeed * 0.6f : maxSpeed;
            bool waitingForLight = false;

            // Світлофор: зупинка перед стоп-лінією — передній бампер перед зеброю.
            if (!turning)
            {
                float toStop = segLen - segPos - (length * 0.5f + 3.3f);
                var signal = sys.SignalFor(toI, toJ, dir);
                bool mustStop = signal == Signal.Red || (signal == Signal.Yellow && toStop > 6f);
                if (mustStop && toStop > -0.5f)
                {
                    target = Mathf.Min(target, StopSpeed(toStop));
                    waitingForLight = toStop < 12f;
                }
            }

            // Зупинка: під'їхати, постояти, поки люди виходять і заходять.
            if (atStop != null)
            {
                dwell += dt;
                target = 0f;
                waitingForLight = true;
                if ((dwell > dwellTime && !atStop.Busy) || dwell > dwellTime + 12f) { lastStop = atStop; atStop = null; }
            }
            else if (stops != null && !turning)
            {
                foreach (var st in stops)
                {
                    if (st == null || st == lastStop || st.i != fromI || st.j != fromJ || st.dir != dir) continue;
                    float dist = st.along - segPos;
                    if (dist < -1f) continue;
                    target = Mathf.Min(target, StopSpeed(dist));
                    if (dist < 0.9f && Speed < 0.5f)
                    {
                        atStop = st;
                        dwell = 0f;
                        st.Arrive(this);
                    }
                }
            }

            // Машина попереду і байк.
            Vector3 pos = transform.position, fwd = transform.forward;
            if (ignoreCarsFor <= 0f)
            foreach (var other in sys.cars)
            {
                if (other == this) continue;
                Vector3 rel = other.transform.position - pos;
                float ahead = Vector3.Dot(rel, fwd);
                if (ahead <= 0f || ahead > 30f) continue;
                float side = Mathf.Abs(Vector3.Dot(rel, transform.right));
                if (side > 2f) continue;
                float align = Vector3.Dot(other.Forward, fwd);
                if (align < -0.5f) continue;                 // зустрічна — їде своєю смугою
                if (align < 0.5f)
                {
                    // Поперечна: пропускаємо лише ту, що вже на перехресті, і лише зблизька.
                    if (ahead > 9f) continue;
                    if (turning && !other.InIntersection) continue;
                    if (turning && other.InIntersection && GetInstanceID() < other.GetInstanceID()) continue;
                }
                float gap = ahead - (length + other.length) * 0.5f - 2f;
                target = Mathf.Min(target, Mathf.Min(StopSpeed(gap), other.Speed + gap * 0.5f));
            }
            if (sys.bike != null)
            {
                Vector3 rel = sys.bike.transform.position - pos;
                float ahead = Vector3.Dot(rel, fwd);
                float side = Mathf.Abs(Vector3.Dot(rel, transform.right));
                if (ahead > 0f && ahead < 22f && side < 2.2f)
                {
                    float gap = ahead - length * 0.5f - 2.5f;
                    target = Mathf.Min(target, StopSpeed(gap));
                    if (honkCooldown <= 0f && ahead < 16f && (Speed > 3f || gap < 3f))
                    {
                        horn.pitch = Random.Range(0.9f, 1.1f);
                        horn.Play();
                        honkCooldown = Random.Range(2.5f, 4f);
                    }
                }
            }

            // Тролейбус гравця — як машина попереду.
            foreach (var pb in PlayerBus.All)
            {
                Vector3 rel = pb.transform.position - pos;
                float ahead = Vector3.Dot(rel, fwd);
                if (ahead <= 0f || ahead > 32f) continue;
                if (Mathf.Abs(Vector3.Dot(rel, transform.right)) > 2.8f) continue;
                float gap = ahead - (length + pb.length) * 0.5f - 2f;
                target = Mathf.Min(target, StopSpeed(gap));
            }

            // Пішоходи на дорозі (на зебрі або збиті) — пропускаємо.
            foreach (var ped in sys.pedestrians)
            {
                if (ped == null || !ped.OnRoad) continue;
                Vector3 rel = ped.transform.position - pos;
                float ahead = Vector3.Dot(rel, fwd);
                if (ahead <= 0f || ahead > 15f) continue;
                if (Mathf.Abs(Vector3.Dot(rel, transform.right)) > 2.6f) continue;
                target = Mathf.Min(target, StopSpeed(ahead - length * 0.5f - 1.5f));
            }

            // Запобіжник: застрягли посеред перехрестя (машини заблокували одна одну) —
            // трохи прослизаємо крізь затор. У черзі на світлофор не спрацьовує.
            if (Speed < 0.3f && turning && !waitingForLight) stuckTime += dt;
            else stuckTime = 0f;
            if (stuckTime > 5f)
            {
                ignoreCarsFor = 1.5f;
                stuckTime = 0f;
            }

            float rate = target < Speed ? brake : accel;
            Speed = Mathf.MoveTowards(Speed, Mathf.Max(0f, target), rate * dt);
            Advance(Speed * dt);
        }

        /// <summary>Швидкість, з якою ще встигаємо м'яко зупинитись за distance метрів.</summary>
        float StopSpeed(float distance) => Mathf.Sqrt(2f * plannedDecel * Mathf.Max(0f, distance - 0.3f));

        void Advance(float step)
        {
            if (!turning)
            {
                segPos += step;
                if (segPos >= segLen)
                {
                    float extra = segPos - segLen;
                    BeginTurn();
                    AdvanceTurn(extra);
                    return;
                }
                Vector3 d = (segB - segA) / Mathf.Max(0.01f, segLen);
                Place(segA + d * segPos, d, false);
            }
            else AdvanceTurn(step);
        }

        void AdvanceTurn(float step)
        {
            turnT += step / Mathf.Max(0.5f, turnLen);
            if (turnT >= 1f)
            {
                float extra = (turnT - 1f) * turnLen;
                BeginSegment(toI, toJ, nextDir);
                segPos = extra;
                Vector3 d = (segB - segA) / Mathf.Max(0.01f, segLen);
                Place(segA + d * segPos, d, false);
                return;
            }
            float t = turnT, u = 1f - t;
            Vector3 pos = u * u * p0 + 2f * u * t * p1 + t * t * p2;
            Vector3 tangent = 2f * u * (p1 - p0) + 2f * t * (p2 - p1);
            Place(pos, tangent.normalized, false);
        }

        void Place(Vector3 pos, Vector3 forward, bool teleport)
        {
            // Логіка — на пласкій сітці міста; на екрані — на кривих вулицях і пагорбах.
            if (sys.Warped)
            {
                Vector3 f = forward.sqrMagnitude > 1e-6f ? forward : Vector3.forward;
                forward = sys.WarpDir(pos, f);
                pos = sys.Warp(pos);
            }
            if (forward.sqrMagnitude < 1e-6f) forward = transform.forward;
            var rot = Quaternion.LookRotation(forward, Vector3.up);
            if (teleport)
            {
                transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
            }
            else
            {
                rb.MovePosition(pos);
                rb.MoveRotation(rot);
            }
        }

        void Update()
        {
            if (wheels == null) return;
            wheelAngle += Speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
            foreach (var w in wheels)
                if (w != null) w.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f);
        }
    }
}
