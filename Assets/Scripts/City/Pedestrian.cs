using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Пішохід. Ходить доріжкою навколо кварталу від кута до кута; на куті іноді переходить дорогу
    /// по зебрі — лише коли машинам на цій дорозі горить червоний і часу вистачить. Машини
    /// пропускають тих, хто на дорозі.
    ///
    /// Від байка, що мчить прямо на нього, відскакує вбік. Якщо байк таки зачепив — падає
    /// (стає фізичним тілом), за кілька секунд підводиться і йде далі. Байк від цього не падає.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Pedestrian : MonoBehaviour
    {
        [Tooltip("Місто, до якого належить пішохід.")]
        public TrafficSystem system;

        [Header("Старт (задає генератор)")]
        public int startBi, startBj, startSx = 1, startSz = 1;
        [Range(0f, 1f)] public float startProgress;

        [Header("Хода")]
        public float walkSpeed = 1.3f;
        [Tooltip("Наскільки швидше йде по зебрі.")]
        public float crossSpeedFactor = 1.45f;
        [Tooltip("Як часто на куті вирішує перейти дорогу (вага проти «йти далі тротуаром»).")]
        public float crossWeight = 0.7f;

        [Header("Тіло (задає генератор)")]
        public Transform legL, legR, armL, armR;

        enum State { Walking, Waiting, Crossing, Knocked, GettingUp }

        /// <summary>Зараз на проїжджій частині — машини мають пропустити.</summary>
        public bool OnRoad => state == State.Crossing || state == State.Knocked || state == State.GettingUp && wasCrossing;

        TrafficSystem sys;
        Rigidbody rb, bikeRb;
        CapsuleCollider col;
        State state;

        // Ділянка шляху від a до b.
        Vector3 a, b;
        float len, pos;
        // Кут, до якого йдемо, і кут, з якого вийшли (щоб не розвертатись без потреби).
        int bi, bj, sx, sz;
        int prevBi, prevBj, prevSx, prevSz;

        // Очікування на переході.
        int waitNi, waitNj, waitCarDir, crossBi, crossBj, crossSx, crossSz;
        float waited;
        bool wasCrossing;

        // Ухиляння від байка: зсув від доріжки.
        Vector3 dodge, dodgeTarget;
        float dodgeCooldown, dodgeHold;

        float knockedTime, getUpT;
        Vector3 getUpFrom;
        Quaternion getUpFromRot;

        float phase, moveSpeed;
        Renderer visual;
        float y;

        static readonly List<Option> options = new List<Option>(4);
        struct Option { public int bi, bj, sx, sz, carDir, ni, nj; public bool cross; public float w; }

        void Start()
        {
            sys = system != null ? system : TrafficSystem.Instance;
            rb = GetComponent<Rigidbody>();
            col = GetComponent<CapsuleCollider>();
            rb.isKinematic = true;
            if (sys == null)
            {
                enabled = false;
                return;
            }
            sys.pedestrians.Add(this);
            visual = GetComponentInChildren<Renderer>();

            bi = startBi;
            bj = startBj;
            sx = startSx;
            sz = startSz;
            // Старт: на ребрі кварталу між кутом (sx, sz) і сусіднім.
            prevBi = bi; prevBj = bj; prevSx = sx; prevSz = sz;
            BeginWalk(bi, bj, -sx, sz);
            pos = len * startProgress;
            phase = Random.value * 10f;
            y = TrafficSystem.CurbHeight;
            Vector3 startDir = WalkDir();
            startDir.y = 0f;
            transform.SetPositionAndRotation(PathPoint(), Quaternion.LookRotation(startDir.sqrMagnitude > 1e-6f ? startDir : Vector3.forward));
        }

        void OnDestroy()
        {
            if (sys != null) sys.pedestrians.Remove(this);
        }

        // ------------------------------------------------------------ Маршрут

        void BeginWalk(int nbi, int nbj, int nsx, int nsz)
        {
            a = sys.Corner(bi, bj, sx, sz);
            prevBi = bi; prevBj = bj; prevSx = sx; prevSz = sz;
            bi = nbi; bj = nbj; sx = nsx; sz = nsz;
            b = sys.Corner(bi, bj, sx, sz);
            len = Vector3.Distance(a, b);
            pos = 0f;
        }

        void ArriveAtCorner()
        {
            options.Clear();
            Add(bi, bj, -sx, sz, false, 0, 1f);
            Add(bi, bj, sx, -sz, false, 0, 1f);
            // Перехід уздовж X — через дорогу, якою машини їдуть північ/південь, і навпаки.
            if (sys.HasBlock(bi + sx, bj)) Add(bi + sx, bj, -sx, sz, true, 0, crossWeight);
            if (sys.HasBlock(bi, bj + sz)) Add(bi, bj + sz, sx, -sz, true, 1, crossWeight);

            float total = 0f;
            foreach (var o in options) total += o.w;
            float r = Random.value * total;
            Option pick = options[0];
            foreach (var o in options)
            {
                pick = o;
                r -= o.w;
                if (r <= 0f) break;
            }

            if (!pick.cross)
            {
                BeginWalk(pick.bi, pick.bj, pick.sx, pick.sz);
                state = State.Walking;
                return;
            }
            waitNi = bi + (sx + 1) / 2;
            waitNj = bj + (sz + 1) / 2;
            waitCarDir = pick.carDir;
            crossBi = pick.bi; crossBj = pick.bj; crossSx = pick.sx; crossSz = pick.sz;
            waited = 0f;
            state = State.Waiting;
        }

        void Add(int nbi, int nbj, int nsx, int nsz, bool cross, int carDir, float w)
        {
            // Не повертаємось туди, звідки прийшли (якщо є інший шлях).
            if (nbi == prevBi && nbj == prevBj && nsx == prevSx && nsz == prevSz) w *= 0.05f;
            options.Add(new Option { bi = nbi, bj = nbj, sx = nsx, sz = nsz, cross = cross, carDir = carDir, w = w });
        }

        float CrossSpeed => walkSpeed * crossSpeedFactor;

        Vector3 PathPoint()
        {
            Vector3 p = a + (b - a) * (len > 0.01f ? pos / len : 0f);
            p.y = y;
            return sys.Warp(p); // пласка доріжка → крива вулиця на пагорбах
        }

        /// <summary>Напрямок ходьби вздовж поточного відрізка — у світі.</summary>
        Vector3 WalkDir() => sys.WarpDir(a + (b - a) * (len > 0.01f ? pos / len : 0f), b - a);

        // ------------------------------------------------------------ Кадр

        void Update()
        {
            float dt = Time.deltaTime;
            if (state == State.Knocked) { UpdateKnocked(dt); return; }
            if (state == State.GettingUp) { UpdateGettingUp(dt); return; }

            float speed = 0f;
            switch (state)
            {
                case State.Walking:
                case State.Crossing:
                    speed = state == State.Crossing ? CrossSpeed : walkSpeed;
                    pos += speed * dt;
                    if (state == State.Crossing)
                    {
                        // Зійти з бордюру на дорогу і піднятись на протилежному боці.
                        bool onCurb = pos < sys.sidewalkInset || pos > len - sys.sidewalkInset;
                        y = Mathf.MoveTowards(y, onCurb ? TrafficSystem.CurbHeight : 0f, dt * 1.5f);
                    }
                    if (pos >= len)
                    {
                        pos = len;
                        y = TrafficSystem.CurbHeight;
                        wasCrossing = false;
                        ArriveAtCorner();
                    }
                    break;

                case State.Waiting:
                    waited += dt;
                    float crossTime = (Vector3.Distance(sys.Corner(bi, bj, sx, sz), sys.Corner(crossBi, crossBj, crossSx, crossSz))) / CrossSpeed;
                    if (sys.SignalFor(waitNi, waitNj, waitCarDir) == Signal.Red &&
                        sys.RedTimeLeft(waitNi, waitNj, waitCarDir) > crossTime + 1f)
                    {
                        BeginWalk(crossBi, crossBj, crossSx, crossSz);
                        state = State.Crossing;
                        wasCrossing = true;
                    }
                    else if (waited > 40f)
                    {
                        // Набридло чекати — іде далі тротуаром.
                        BeginWalk(bi, bj, sx == prevSx ? -sx : sx, sx == prevSx ? sz : -sz);
                        state = State.Walking;
                    }
                    break;
            }

            UpdateDodge(dt);

            Vector3 target = PathPoint() + dodge;
            Vector3 delta = target - transform.position;
            delta.y = 0f;
            moveSpeed = Mathf.Lerp(moveSpeed, delta.magnitude / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-10f * dt));
            Vector3 face = state == State.Waiting
                ? sys.Warp(sys.Corner(crossBi, crossBj, crossSx, crossSz)) - transform.position
                : (delta.sqrMagnitude > 1e-6f ? delta : WalkDir());
            face.y = 0f;
            Quaternion rot = transform.rotation;
            if (face.sqrMagnitude > 1e-4f)
                rot = Quaternion.RotateTowards(rot, Quaternion.LookRotation(face), 360f * dt);
            transform.SetPositionAndRotation(target, rot);

            // Анімацію рахуємо лише для видимих (оптимізація).
            if (visual == null || visual.isVisible) Animate(dt, moveSpeed);
        }

        void Animate(float dt, float speed)
        {
            float amount = Mathf.Clamp01(speed / 1.2f);
            phase += speed * dt * 4.5f;
            float s = Mathf.Sin(phase) * 32f * amount;
            if (legL != null) legL.localRotation = Quaternion.Euler(s, 0f, 0f);
            if (legR != null) legR.localRotation = Quaternion.Euler(-s, 0f, 0f);
            if (armL != null) armL.localRotation = Quaternion.Euler(-s * 0.8f, 0f, 0f);
            if (armR != null) armR.localRotation = Quaternion.Euler(s * 0.8f, 0f, 0f);
        }

        // ------------------------------------------------------------ Байк

        Rigidbody BikeBody
        {
            get
            {
                if (bikeRb == null && sys.bike != null) bikeRb = sys.bike.GetComponent<Rigidbody>();
                return bikeRb;
            }
        }

        /// <summary>Байк летить прямо на нас — відскакуємо вбік (не завжди встигаємо).</summary>
        void UpdateDodge(float dt)
        {
            dodgeCooldown -= dt;
            dodgeHold -= dt;
            var body = BikeBody;
            if (body != null && dodgeCooldown <= 0f && sys.bike.State == BikeState.Riding)
            {
                Vector3 v = body.linearVelocity;
                v.y = 0f;
                Vector3 rel = transform.position - body.position;
                rel.y = 0f;
                float speed = v.magnitude;
                if (speed > 4f && rel.magnitude < 12f)
                {
                    Vector3 dir = v / speed;
                    float along = Vector3.Dot(rel, dir);
                    float t = along / speed;
                    Vector3 lateral = rel - dir * along;
                    if (t > 0.1f && t < 1.1f && lateral.magnitude < 1.3f)
                    {
                        dodgeCooldown = 2f;
                        if (Random.value < 0.75f)
                        {
                            Vector3 side = lateral.sqrMagnitude > 0.01f ? lateral.normalized : Vector3.Cross(Vector3.up, dir);
                            dodgeTarget = side * 1.8f;
                            dodgeHold = 1.2f;
                        }
                    }
                }
            }
            if (dodgeHold <= 0f) dodgeTarget = Vector3.zero;
            float rate = dodgeHold > 0f ? 6f : 1.2f; // відскок різкий, повернення на доріжку повільне
            dodge = Vector3.MoveTowards(dodge, dodgeTarget, rate * dt);
        }

        void OnTriggerEnter(Collider other)
        {
            if (state == State.Knocked || state == State.GettingUp || sys == null) return;
            var bike = other.GetComponentInParent<WheelieBike>();
            if (bike == null || bike != sys.bike || bike.State != BikeState.Riding) return;
            var body = BikeBody;
            Vector3 v = body != null ? body.linearVelocity : Vector3.zero;
            if (v.magnitude < 2.5f) return; // повільно — просто обійде

            wasCrossing = state == State.Crossing;
            state = State.Knocked;
            knockedTime = 0f;
            foreach (var c in bike.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, c, true);
            col.isTrigger = false;
            rb.isKinematic = false;
            rb.linearVelocity = new Vector3(v.x, 0f, v.z) * 0.6f + Vector3.up * 2.5f;
            rb.angularVelocity = Random.onUnitSphere * 6f;
            Animate(0f, 0f);

            var hud = FindFirstObjectByType<StuntHUD>();
            if (hud != null) hud.ShowMessage("Обережно, пішохід!", false);
        }

        void UpdateKnocked(float dt)
        {
            knockedTime += dt;
            if (knockedTime < 3.5f && !(knockedTime > 2f && rb.linearVelocity.sqrMagnitude < 0.05f)) return;
            state = State.GettingUp;
            getUpT = 0f;
            rb.isKinematic = true;
            col.isTrigger = true;
            getUpFrom = transform.position;
            getUpFromRot = transform.rotation;
            dodge = dodgeTarget = Vector3.zero;
        }

        void UpdateGettingUp(float dt)
        {
            getUpT += dt / 1.3f;
            float k = Mathf.SmoothStep(0f, 1f, getUpT);
            Vector3 target = PathPoint();
            Vector3 face = WalkDir();
            face.y = 0f;
            Quaternion up = Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : Vector3.forward);
            transform.SetPositionAndRotation(Vector3.Lerp(getUpFrom, target, k), Quaternion.Slerp(getUpFromRot, up, k));
            if (getUpT < 1f) return;
            if (sys.bike != null)
                foreach (var c in sys.bike.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, c, false);
            state = wasCrossing ? State.Crossing : State.Walking;
            if (!wasCrossing && pos >= len) ArriveAtCorner();
        }
    }
}
