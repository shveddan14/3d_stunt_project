using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Тролейбус (автобус) з депо, яким керує гравець — тут заробляються гроші.
    ///
    /// Підійди пішки до дверей водія (ліворуч спереду) і натисни F — починається зміна на маршруті.
    /// Їдь маршрутом (наступна зупинка підсвічена зеленим стовпом), зупинись біля неї, відчини двері (E):
    /// люди виходять і заходять. Зачини двері (E) — отримуєш плату за зупинку і за кожного пасажира.
    /// Повне коло — премія. Удари об машини й будинки зменшують заробіток.
    /// F на місці — вийти. Якщо покинути тролейбус і піти далеко, його забирають назад у депо.
    ///
    /// Керування: W — хід, S — гальмо / назад, A/D — кермо, Space — гальмо, E — двері, F — вийти.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerBus : MonoBehaviour, ITransitVehicle
    {
        public static readonly List<PlayerBus> All = new List<PlayerBus>();
        /// <summary>Тролейбус, яким зараз керує гравець (або null).</summary>
        public static PlayerBus Driving { get; private set; }

        [Header("Маршрут")]
        public string routeNumber = "1";
        public bool trolley = true;
        public BusStop[] stops;

        [Header("Модель (задає генератор)")]
        public Transform[] wheels;      // перші два — передні
        public float wheelRadius = 0.5f;
        public GameObject[] seats;
        public Vector3[] doors;
        public Vector3 driverDoor = new Vector3(-1.7f, 0f, 4.4f);
        [Tooltip("Стовп-позначка над наступною зупинкою.")]
        public Transform stopMarker;

        [Header("Їзда")]
        public float length = 11.6f;
        public float maxSpeedKmh = 62f;
        public float reverseKmh = 12f;
        public float accel = 2.0f;
        public float brakeDecel = 6.5f;
        public float coastDecel = 0.35f;
        public float wheelbase = 6.0f;
        public float maxSteer = 38f;
        public float steerRate = 55f;

        [Header("Оплата")]
        public int payPerStop = 40;
        public int payPerPassenger = 15;
        public int loopBonus = 300;
        public int crashPenalty = 30;

        // Публічний стан для HUD і трафіку.
        public float Speed { get; private set; }
        public float SpeedKmh => Speed * 3.6f;
        public bool DoorsOpen { get; private set; }
        public int ShiftEarned { get; private set; }
        public int NextStop { get; private set; }
        public Vector3 DepotPosition => depotPos;

        Rigidbody rb;
        Collider[] ownColliders;
        Vector3 depotPos;
        Quaternion depotRot;
        float yaw, steer, wheelSpin, vy;
        float throttleIn, brakeIn, steerIn;
        BusStop doorStop;
        int servedThisLoop, penaltyDebt, pendingBoard, pendingAlight;
        float hitCooldown, awayTime;
        readonly HashSet<BusStop> servedLoop = new HashSet<BusStop>();
        string message;
        float messageTime;
        bool messageGood;

        // ---------------------------------------------------------------- ITransitVehicle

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
        public void AddPassenger() => SetRandomSeat(false, true);
        public void RemovePassenger() => SetRandomSeat(true, false);
        public Vector3 DoorWorld(int k)
        {
            if (doors == null || doors.Length == 0) return transform.position + transform.right * 1.9f;
            return transform.TransformPoint(doors[k % doors.Length]);
        }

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

        // ---------------------------------------------------------------- Життєвий цикл

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            ownColliders = GetComponentsInChildren<Collider>(true);
            depotPos = transform.position;
            depotRot = transform.rotation;
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (stopMarker != null) stopMarker.gameObject.SetActive(false);
            InitAudio();
        }

        void OnEnable() => All.Add(this);
        void OnDisable()
        {
            All.Remove(this);
            if (Driving == this) Driving = null;
        }

        void Start()
        {
            var bike = FindFirstObjectByType<WheelieBike>();
            if (bike != null) bike.Respawned += OnBikeRespawned;
        }

        void OnDestroy()
        {
            var bike = FindFirstObjectByType<WheelieBike>();
            if (bike != null) bike.Respawned -= OnBikeRespawned;
        }

        /// <summary>Байк респавнули (R, вибір місця в меню) — водій «переноситься» до байка, тролейбус — у депо.</summary>
        void OnBikeRespawned()
        {
            if (Driving != this) return;
            EndShift(false);
            ReturnToDepot();
        }

        // ---------------------------------------------------------------- Посадка водія

        Vector3 DriverDoorWorld => transform.TransformPoint(driverDoor);

        bool PlayerNearDoor()
        {
            var foot = OnFoot.Instance;
            if (foot == null || !foot.Active) return false;
            Vector3 d = foot.transform.position - DriverDoorWorld;
            d.y *= 0.4f;
            return d.magnitude < 2.6f;
        }

        void Update()
        {
            if (MainMenu.IsOpen || MapHUD.BigOpen) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool f = (kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            bool e = (kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);

            if (Driving == null && f && PlayerNearDoor())
            {
                Enter();
                return;
            }
            if (Driving != this)
            {
                AutoReturn();
                return;
            }

            // Керування.
            throttleIn = brakeIn = steerIn = 0f;
            if (kb != null)
            {
                throttleIn = kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f;
                brakeIn = kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f;
                if (kb.spaceKey.isPressed) brakeIn = Mathf.Max(brakeIn, 2f); // ручне гальмо — без заднього ходу
                steerIn = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            }
            if (pad != null)
            {
                throttleIn = Mathf.Max(throttleIn, pad.rightTrigger.ReadValue());
                brakeIn = Mathf.Max(brakeIn, pad.leftTrigger.ReadValue());
                float sx = pad.leftStick.ReadValue().x;
                if (Mathf.Abs(sx) > Mathf.Abs(steerIn)) steerIn = sx;
            }

            if (e) ToggleDoors();
            if (f && Mathf.Abs(Speed) < 0.5f && !DoorsOpen) Exit();
            else if (f) Say(DoorsOpen ? "Спершу зачини двері (E)" : "Зупинись, щоб вийти", false);

            UpdateMarker();
        }

        void Enter()
        {
            var foot = OnFoot.Instance;
            foot.EnterVehicle();
            Driving = this;
            rb.isKinematic = false;
            Vector3 fw = transform.forward;
            yaw = Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg;
            Speed = 0f;
            steer = 0f;
            vy = 0f;
            ShiftEarned = 0;
            penaltyDebt = 0;
            servedLoop.Clear();
            servedThisLoop = 0;
            if (NextStop >= (stops?.Length ?? 0)) NextStop = 0;
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.vehicle = transform;
            string kind = trolley ? "тролейбус" : "автобус";
            Say($"Зміна почалась: {kind} №{routeNumber}\nЇдь до зеленої позначки, зупинись і відчини двері (E)", true);
        }

        void Exit()
        {
            EndShift(true);
            var foot = OnFoot.Instance;
            Vector3 p = DriverDoorWorld - transform.right * 0.4f;
            Vector3 fw = transform.forward;
            if (foot != null) foot.ExitVehicle(p, Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg);
        }

        void EndShift(bool showSummary)
        {
            if (Driving != this) return;
            if (DoorsOpen) CloseDoors(true);
            Driving = null;
            Speed = 0f;
            rb.linearVelocity = Vector3.zero;
            rb.isKinematic = true;
            awayTime = 0f;
            if (stopMarker != null) stopMarker.gameObject.SetActive(false);
            var cam = FindFirstObjectByType<FollowCamera>();
            if (cam != null) cam.vehicle = null;
            if (showSummary)
            {
                var hud = FindFirstObjectByType<StuntHUD>();
                if (hud != null) hud.ShowMessage($"Зміну закінчено. Зароблено {Progress.Money(ShiftEarned)}", true);
            }
        }

        /// <summary>Покинутий далеко від депо тролейбус повертається туди сам (щоб не стояв на дорозі).</summary>
        void AutoReturn()
        {
            if ((transform.position - depotPos).sqrMagnitude < 4f) return;
            var cam = Camera.main;
            float far = cam != null ? (cam.transform.position - transform.position).magnitude : 999f;
            awayTime = far > 70f ? awayTime + Time.deltaTime : 0f;
            if (awayTime > 3f) ReturnToDepot();
        }

        void ReturnToDepot()
        {
            if (doorStop != null) doorStop.Depart(this);
            doorStop = null;
            DoorsOpen = false;
            rb.isKinematic = true;
            transform.SetPositionAndRotation(depotPos, depotRot);
            rb.position = depotPos;
            rb.rotation = depotRot;
            Speed = 0f;
            awayTime = 0f;
        }

        // ---------------------------------------------------------------- Двері й зупинки

        BusStop StopHere()
        {
            if (stops == null) return null;
            BusStop best = null;
            float bestD = 9f;
            Vector3 c = transform.position;
            foreach (var st in stops)
            {
                if (st == null) continue;
                // Де стоїть транспорт біля цієї зупинки: на смузі перед павільйоном.
                Vector3 bay = st.transform.position + st.transform.forward * 7.15f;
                Vector3 d = bay - c;
                d.y = 0f;
                if (d.magnitude > bestD) continue;
                if (Vector3.Dot(transform.forward, st.transform.right) < 0.6f) continue; // не в той бік
                best = st;
                bestD = d.magnitude;
            }
            return best;
        }

        void ToggleDoors()
        {
            if (DoorsOpen) { CloseDoors(false); return; }
            if (Mathf.Abs(Speed) > 0.6f) { Say("Спершу зупинись", false); return; }
            DoorsOpen = true;
            PlayDoorSound();
            doorStop = StopHere();
            pendingAlight = pendingBoard = 0;
            if (doorStop != null)
            {
                doorStop.Arrive(this, out pendingAlight, out pendingBoard);
                if (pendingAlight + pendingBoard == 0) Say("На цій зупинці нікого", true);
            }
            else Say("Тут немає зупинки — пасажири не вийдуть", false);
        }

        void CloseDoors(bool force)
        {
            if (!force && doorStop != null && doorStop.Busy)
            {
                Say("Зачекай — люди ще заходять", false);
                return;
            }
            DoorsOpen = false;
            PlayDoorSound();
            if (doorStop == null) return;
            doorStop.Depart(this);
            var st = doorStop;
            doorStop = null;
            if (servedLoop.Contains(st)) { Say("Цю зупинку вже обслужено на цьому колі", false); return; }
            servedLoop.Add(st);

            int idx = System.Array.IndexOf(stops, st);
            bool onSchedule = idx == NextStop;
            int pay = payPerStop + payPerPassenger * (pendingAlight + pendingBoard);
            if (onSchedule) pay += 10;
            int debt = Mathf.Min(penaltyDebt, pay);
            penaltyDebt -= debt;
            pay -= debt;
            Progress.AddCredits(pay);
            ShiftEarned += pay;
            if (idx >= 0) NextStop = (idx + 1) % stops.Length;
            string extra = debt > 0 ? $"  (штраф −{debt})" : "";
            Say($"Зупинка: +{Progress.Money(pay)}{extra}\nвийшло {pendingAlight}, зайшло {pendingBoard}", true);

            if (servedLoop.Count >= stops.Length)
            {
                servedLoop.Clear();
                Progress.AddCredits(loopBonus);
                ShiftEarned += loopBonus;
                Say($"Коло маршруту пройдено! Премія +{Progress.Money(loopBonus)}", true);
            }
        }

        void UpdateMarker()
        {
            if (stopMarker == null || stops == null || stops.Length == 0) return;
            var st = stops[Mathf.Clamp(NextStop, 0, stops.Length - 1)];
            bool show = st != null && !DoorsOpen;
            stopMarker.gameObject.SetActive(show);
            if (!show) return;
            stopMarker.position = st.transform.position + st.transform.forward * 7.15f + Vector3.up * 0.05f;
            stopMarker.rotation = Quaternion.Euler(0f, Time.time * 60f, 0f);
        }

        // ---------------------------------------------------------------- Їзда

        void FixedUpdate()
        {
            if (Driving != this) return;
            float dt = Time.fixedDeltaTime;
            float maxV = maxSpeedKmh / 3.6f, revV = reverseKmh / 3.6f;

            // Якщо вперлися (будинок, машина) — швидкість падає до тієї, з якою реально рухаємось.
            Vector3 fwdFlat = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float actual = Vector3.Dot(rb.linearVelocity, fwdFlat);
            if (Mathf.Abs(actual) + 0.4f < Mathf.Abs(Speed)) Speed = Mathf.Lerp(Speed, actual, 0.6f);

            bool doorsBlock = DoorsOpen;
            float thr = doorsBlock ? 0f : throttleIn;
            if (brakeIn > 1.5f)
                Speed = Mathf.MoveTowards(Speed, 0f, brakeDecel * dt);
            else if (brakeIn > 0.05f)
            {
                if (Speed > 0.3f) Speed = Mathf.MoveTowards(Speed, 0f, brakeDecel * brakeIn * dt);
                else if (!doorsBlock) Speed = Mathf.MoveTowards(Speed, -revV, accel * 0.6f * brakeIn * dt);
                else Speed = Mathf.MoveTowards(Speed, 0f, brakeDecel * dt);
            }
            else if (thr > 0.05f)
            {
                if (Speed < -0.3f) Speed = Mathf.MoveTowards(Speed, 0f, brakeDecel * dt);
                else
                {
                    float a = accel * thr * (1f - 0.6f * Mathf.Clamp01(Speed / maxV));
                    Speed = Mathf.MoveTowards(Speed, maxV, a * dt);
                }
            }
            else Speed = Mathf.MoveTowards(Speed, 0f, coastDecel * dt);
            if (doorsBlock) Speed = Mathf.MoveTowards(Speed, 0f, brakeDecel * dt);

            // Кермо: на швидкості — менший кут.
            float lim = maxSteer * Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(Mathf.Abs(Speed) / 16f));
            steer = Mathf.MoveTowards(steer, steerIn * lim, steerRate * dt);
            yaw += Speed / wheelbase * Mathf.Tan(steer * Mathf.Deg2Rad) * Mathf.Rad2Deg * dt;
            fwdFlat = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 rightFlat = Vector3.Cross(Vector3.up, fwdFlat);

            // Підвіска: висота і нахил — за землею під колесами.
            float half = length * 0.5f - 1.6f, side = 1.0f;
            Vector3 p = rb.position;
            bool any = false;
            float hFL = Ground(p + fwdFlat * half - rightFlat * side, ref any), hFR = Ground(p + fwdFlat * half + rightFlat * side, ref any);
            float hRL = Ground(p - fwdFlat * half - rightFlat * side, ref any), hRR = Ground(p - fwdFlat * half + rightFlat * side, ref any);
            float targetY = p.y;
            float pitch = 0f, roll = 0f;
            if (any)
            {
                targetY = (hFL + hFR + hRL + hRR) * 0.25f;
                pitch = -Mathf.Atan2((hFL + hFR) * 0.5f - (hRL + hRR) * 0.5f, half * 2f) * Mathf.Rad2Deg;
                roll = Mathf.Atan2((hFL + hRL) * 0.5f - (hFR + hRR) * 0.5f, side * 2f) * Mathf.Rad2Deg * 0.5f;
                float err = targetY - p.y;
                vy = Mathf.Clamp(err / dt * 0.35f, -6f, 6f);
            }
            else vy -= 9.81f * dt;

            rb.linearVelocity = fwdFlat * Speed + Vector3.up * vy;
            rb.MoveRotation(Quaternion.Euler(pitch, yaw, roll));

            if (hitCooldown > 0f) hitCooldown -= dt;
            if (p.y < -40f) ReturnToDepot();
        }

        float Ground(Vector3 at, ref bool any)
        {
            Vector3 from = new Vector3(at.x, rb.position.y + 2.5f, at.z);
            var hits = Physics.RaycastAll(from, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.attachedRigidbody != null) continue; // машини, люди, байк, сам тролейбус
                if (h.point.y > best) best = h.point.y;
            }
            if (float.IsNegativeInfinity(best)) return rb.position.y;
            any = true;
            return best;
        }

        void OnCollisionEnter(Collision c)
        {
            if (Driving != this || hitCooldown > 0f) return;
            float v = c.relativeVelocity.magnitude;
            if (v < 2.2f) return;
            hitCooldown = 1.2f;
            Speed *= -0.15f;
            penaltyDebt += crashPenalty;
            Say($"Обережно! Штраф {Progress.Money(crashPenalty)}", false);
            PlayBump(Mathf.Clamp01(v / 10f));
        }

        void LateUpdate()
        {
            if (wheels == null) return;
            wheelSpin += Speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
            for (int k = 0; k < wheels.Length; k++)
                if (wheels[k] != null)
                    wheels[k].localRotation = Quaternion.Euler(0f, k < 2 ? steer : 0f, 0f) * Quaternion.Euler(wheelSpin, 0f, 0f);
            UpdateAudioParams();
        }

        void Say(string text, bool good)
        {
            message = text;
            messageGood = good;
            messageTime = Time.time;
        }

        // ---------------------------------------------------------------- Екран водія

        GUIStyle big, mid, small;

        void OnGUI()
        {
            if (MainMenu.IsOpen || MapHUD.BigOpen) return;
            float s = Screen.height / 1080f;
            if (Driving == null && PlayerNearDoor())
            {
                if (big == null) MakeStyles();
                string hint = $"F — сісти за кермо ({(trolley ? "тролейбус" : "автобус")} №{routeNumber}): зміна, плата за зупинки й пасажирів";
                var r = new Rect(Screen.width * 0.5f - 420 * s, Screen.height - 150 * s, 840 * s, 44 * s);
                UiKit.PillFill(r, UiKit.PillDark);
                GUI.Label(r, hint, new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter });
                return;
            }
            if (Driving != this) return;
            if (big == null) MakeStyles();

            // Ліворуч угорі: маршрут, заробіток, наступна зупинка.
            float x = 32 * s, y = 22 * s;
            UiKit.CardFill(new Rect(x - 16 * s, y - 10 * s, 460 * s, 168 * s), new Color(0.06f, 0.06f, 0.07f, 0.72f));
            GUI.Label(new Rect(x, y, 440 * s, 26 * s), $"{(trolley ? "ТРОЛЕЙБУС" : "АВТОБУС")} №{routeNumber}  ·  ЗМІНА", small);
            GUI.Label(new Rect(x, y + 22 * s, 440 * s, 56 * s), $"+{Progress.Money(ShiftEarned)}", big);
            string next = "";
            if (stops != null && stops.Length > 0)
            {
                var st = stops[Mathf.Clamp(NextStop, 0, stops.Length - 1)];
                float dist = st != null ? Vector3.Distance(transform.position, st.transform.position) : 0f;
                next = $"Наступна зупинка {NextStop + 1}/{stops.Length} · {dist:0} м · чекають {(st != null ? st.WaitingCount : 0)}";
            }
            GUI.Label(new Rect(x, y + 84 * s, 440 * s, 26 * s), next, mid);
            GUI.Label(new Rect(x, y + 112 * s, 440 * s, 26 * s),
                $"Пасажирів {PassengerCount}/{(seats != null ? seats.Length : 0)}   ·   разом {Progress.Money(Progress.Credits)}", small);

            // Швидкість і двері — внизу ліворуч.
            var sr = new Rect(x - 16 * s, Screen.height - 150 * s, 300 * s, 120 * s);
            UiKit.CardFill(sr, new Color(0.06f, 0.06f, 0.07f, 0.72f));
            GUI.Label(new Rect(x, sr.y + 8 * s, 280 * s, 64 * s), $"{Mathf.Abs(SpeedKmh):0}", big);
            GUI.Label(new Rect(x + 110 * s, sr.y + 30 * s, 160 * s, 26 * s), "км/год", small);
            var ds = new GUIStyle(mid);
            ds.normal.textColor = DoorsOpen ? UiKit.Gold : UiKit.Grey;
            GUI.Label(new Rect(x, sr.y + 78 * s, 280 * s, 26 * s), DoorsOpen ? "ДВЕРІ ВІДЧИНЕНІ" : (Speed < -0.2f ? "ЗАДНІЙ ХІД" : "двері зачинені"), ds);

            // Підказка керування внизу по центру.
            var hr = new Rect(Screen.width * 0.5f - 440 * s, Screen.height - 54 * s, 880 * s, 34 * s);
            UiKit.PillFill(hr, UiKit.PillDark);
            GUI.Label(hr, "W — хід · S — гальмо/назад · A/D — кермо · Space — гальмо · E — двері · F — вийти (на місці)",
                new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });

            // Повідомлення по центру.
            if (message != null && Time.time - messageTime < 4f)
            {
                var ms = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(30 * s) };
                ms.normal.textColor = messageGood ? UiKit.Green : UiKit.Red;
                UiKit.Shadowed(new Rect(Screen.width * 0.5f - 500 * s, Screen.height * 0.22f, 1000 * s, 90 * s), message, ms, s);
            }
        }

        void MakeStyles()
        {
            float s = Screen.height / 1080f;
            big = UiKit.Style(UiKit.Heavy, 52 * s, Color.white, UiKit.HeavyFS);
            mid = UiKit.Style(UiKit.Body, 22 * s, Color.white);
            small = UiKit.Style(UiKit.Body, 18 * s, UiKit.Grey);
        }

        // ---------------------------------------------------------------- Звук (синтез)
        //  • тролейбус — виття тягового двигуна, що росте зі швидкістю, і тихе дзижчання перетворювача;
        //  • автобус — низький рокіт дизеля;
        //  • шини, шипіння пневмодверей і гальм, глухий удар.

        AudioSource src;
        int sampleRate;
        volatile float aSpeed, aThrottle, aVol, aHiss, aBump;
        volatile bool aOn;
        float sSpeed, sThr, sVol, ph1, ph2, ph3, hissEnv, bumpEnv, lp1, lp2, outLp;
        uint seed = 9137u;
        float hissFlag, bumpFlag;

        void InitAudio()
        {
            sampleRate = AudioSettings.outputSampleRate;
            src = gameObject.AddComponent<AudioSource>();
            var clip = AudioClip.Create("BusCarrier", sampleRate, 1, sampleRate, false);
            var ones = new float[sampleRate];
            for (int k = 0; k < ones.Length; k++) ones[k] = 1f;
            clip.SetData(ones, 0);
            src.clip = clip;
            src.loop = true;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            src.Play();
        }

        void PlayDoorSound() => hissFlag = 1f;
        void PlayBump(float strength) => bumpFlag = Mathf.Max(0.4f, strength);

        void UpdateAudioParams()
        {
            bool on = Driving == this;
            aOn = on;
            aSpeed = Mathf.Abs(Speed);
            aThrottle = on ? throttleIn : 0f;
            aVol = on ? GameSettings.EngineVolume : 0f;
            if (hissFlag > 0f) { aHiss = hissFlag; hissFlag = 0f; }
            // Пневмогальма: шипіння, коли зупинились після гальмування.
            if (on && brakeIn > 0.05f && Mathf.Abs(Speed) < 0.3f && lastSpeedAudio > 1.2f) aHiss = 0.6f;
            lastSpeedAudio = Mathf.Abs(Speed);
            if (bumpFlag > 0f) { aBump = bumpFlag; bumpFlag = 0f; }
        }
        float lastSpeedAudio;

        void OnAudioFilterRead(float[] data, int channels)
        {
            float sr = sampleRate > 0 ? sampleRate : 48000f;
            int frames = data.Length / channels;
            float k = 1f - Mathf.Exp(-1f / (sr * 0.05f));
            float lpK1 = 1f - Mathf.Exp(-2f * Mathf.PI * 400f / sr);
            float lpK2 = 1f - Mathf.Exp(-2f * Mathf.PI * 120f / sr);
            float outK = 1f - Mathf.Exp(-2f * Mathf.PI * 6000f / sr);
            float hissDecay = Mathf.Exp(-1f / (sr * 0.35f));
            float bumpDecay = Mathf.Exp(-1f / (sr * 0.12f));
            if (aHiss > 0f) { hissEnv = Mathf.Max(hissEnv, aHiss); aHiss = 0f; }
            if (aBump > 0f) { bumpEnv = Mathf.Max(bumpEnv, aBump); aBump = 0f; }
            bool tro = trolley;
            float target = aOn ? aVol : 0f;

            for (int n = 0; n < frames; n++)
            {
                sSpeed += (aSpeed - sSpeed) * k;
                sThr += (aThrottle - sThr) * k;
                sVol += (target - sVol) * k;
                float noise = Rand() * 2f - 1f;
                float y;
                if (tro)
                {
                    // Тяговий двигун: тон росте зі швидкістю, гучніше під струмом.
                    float f = 70f + sSpeed * 38f;
                    ph1 += f / sr; if (ph1 > 1f) ph1 -= 1f;
                    ph2 += f * 2.01f / sr; if (ph2 > 1f) ph2 -= 1f;
                    ph3 += 2400f / sr; if (ph3 > 1f) ph3 -= 1f;
                    float load = 0.25f + 0.75f * sThr;
                    float moving = Mathf.Clamp01(sSpeed * 0.6f + sThr);
                    y = (Mathf.Sin(ph1 * 6.2832f) * 0.35f + Mathf.Sin(ph2 * 6.2832f) * 0.18f) * load * moving
                        + Mathf.Sin(ph3 * 6.2832f) * 0.025f * sThr;     // дзижчання перетворювача
                }
                else
                {
                    // Дизель: 6 циліндрів, низький рокіт.
                    float rpm = 650f + Mathf.Clamp01(sSpeed / 17f) * 1300f + sThr * 300f;
                    ph1 += rpm / 60f * 3f / sr; if (ph1 > 1f) ph1 -= 1f;
                    float pulse = Mathf.Exp(-ph1 * 9f);
                    lp2 += ((pulse + noise * 0.15f) - lp2) * lpK2 * 3f;
                    y = lp2 * (0.6f + 0.6f * sThr);
                }
                // Шини й вітер.
                lp1 += (noise - lp1) * lpK1;
                y += lp1 * Mathf.Clamp01(sSpeed / 14f) * 0.5f;
                // Пневматика (двері, гальма) і удар.
                y += noise * hissEnv * 0.35f;
                hissEnv *= hissDecay;
                y += Mathf.Sin(n * 0.02f) * bumpEnv * 0.8f + noise * bumpEnv * 0.3f;
                bumpEnv *= bumpDecay;

                outLp += (y - outLp) * outK;
                float s = outLp * sVol;
                s = s / (1f + Mathf.Abs(s));
                for (int c = 0; c < channels; c++) data[n * channels + c] = s;
            }
        }

        float Rand()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed & 0xFFFFFF) / 16777216f;
        }
    }
}
