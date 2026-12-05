using System;
using UnityEngine;

namespace Stunt
{
    public enum BikeState { Riding, Crashed }

    /// <summary>На якому колесі був трюк: вілі (заднє) чи стопі (переднє).</summary>
    public enum TrickSide { Wheelie, Stoppie }

    /// <summary>Один транспорт: його налаштування і модель.</summary>
    [Serializable]
    public class VehicleSlot
    {
        public VehicleProfile profile;
        public VehicleVisual visual;
    }

    /// <summary>
    /// Фізика байка з вілі.
    ///
    /// Поки їдеш, корінь — Rigidbody без обертання. Його тримають над землею дві «пружини» коліс
    /// (промені вниз під задньою і передньою віссю), тож байк просідає, підстрибує на лежачих
    /// поліцейських і перекочується через бордюри. Курс і швидкість задає скрипт:
    ///   • поворот — через нахил: що більший нахил і менша швидкість, то крутіше;
    ///   • зчеплення з дорогою обмежене: різкий поворот, заблоковане заднє колесо чи вілі дають занос.
    /// Кут вілі (pitch) — окрема 1D-модель навколо задньої осі (стопі — навколо передньої):
    ///   газ піднімає переднє колесо, гравітація тягне до точки балансу і далі назад, заднє гальмо опускає.
    /// При падінні байк стає звичайним фізичним тілом і кувиркається сам, а вершник — регдолом.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class WheelieBike : MonoBehaviour
    {
        [Tooltip("Налаштування активного транспорту. Задається з vehicles при виборі.")]
        public VehicleProfile profile;
        public BikeInput input;

        [Header("Транспорт")]
        [Tooltip("Усі види транспорту. Перемикаються клавішами 1, 2, 3.")]
        public VehicleSlot[] vehicles;
        public int startVehicle;

        [Header("Візуал")]
        [Tooltip("Обертається навколо поздовжньої осі в поворотах (крен).")]
        public Transform rollPivot;
        [Tooltip("Стоїть на задній осі, обертається на кут вілі.")]
        public Transform pitchPivot;

        [Header("Удари")]
        [Tooltip("Швидкість удару (м/с) об стіну чи стовп, після якої байк падає.")]
        public float crashImpactSpeed = 6f;
        [Tooltip("Легші за це тіла (конуси) не валять байк, а відлітають.")]
        public float ignoreMassBelow = 20f;

        // ---- Стан, який читають HUD, очки і камера ----
        public BikeState State { get; private set; } = BikeState.Riding;
        /// <summary>Кут вілі в градусах. 0 = обидва колеса на землі, мінус — стопі.</summary>
        public float Pitch { get; private set; }
        public float PitchVelocity { get; private set; }
        /// <summary>Швидкість уздовж курсу, м/с.</summary>
        public float Speed { get; private set; }
        public float SpeedKmh => Speed * 3.6f;
        /// <summary>Бічне ковзання (занос), м/с. Плюс — вправо.</summary>
        public float Slip { get; private set; }
        /// <summary>Нахил у повороті, градуси. Плюс — вправо.</summary>
        public float Lean { get; private set; }
        /// <summary>Курс (градуси). Під час падіння завмирає, щоб камера не крутилась разом з байком.</summary>
        public float Heading => yaw;
        public bool Standing { get; private set; }
        /// <summary>Заднє колесо на землі (є тяга).</summary>
        public bool Grounded { get; private set; }
        public bool InWheelie => State == BikeState.Riding && Pitch >= profile.minWheelieAngle;
        public bool AtTwelveOClock =>
            InWheelie && Mathf.Abs(Pitch - profile.balancePoint) <= profile.twelveOClockWindow;
        /// <summary>Стопі: заднє колесо в повітрі (кут від'ємний).</summary>
        public bool InStoppie => State == BikeState.Riding && Pitch <= -profile.minStoppieAngle;
        /// <summary>Бернаут: газ + переднє гальмо на місці, заднє колесо буксує.</summary>
        public bool InBurnout { get; private set; }
        /// <summary>Заднє колесо ковзає (занос, заблоковане колесо).</summary>
        public bool Skidding => State == BikeState.Riding && Mathf.Abs(Slip) > 1.2f && Grounded;

        /// <summary>Номер активного транспорту в vehicles.</summary>
        public int CurrentVehicle { get; private set; } = -1;
        /// <summary>Передача (лише для транспорту зі зчепленням), від 1.</summary>
        public int Gear { get; private set; } = 1;
        /// <summary>Поза для вітрини меню: кут вілі в градусах (менше 0 — вимкнено).</summary>
        public float ShowcasePitch { get; set; } = -1f;
        /// <summary>Оберти двигуна 0..1 (для транспорту зі зчепленням).</summary>
        public float Rpm01 { get; private set; }
        public bool ClutchIn { get; private set; }
        /// <summary>Байк стоїть без вершника (гравець зліз і ходить пішки).</summary>
        public bool Parked { get; private set; }
        /// <summary>Вершник не на байку: ходить пішки (після падіння чи зліз).</summary>
        public bool RiderAway { get; private set; }
        /// <summary>Центр корпусу байка у світі (і коли лежить після падіння).</summary>
        public Vector3 BikeCenter => body != null ? body.bounds.center : transform.position + Vector3.up * 0.5f;
        public Rigidbody Body => rb;

        /// <summary>Колесо повернулось на землю після вілі або стопі. Аргумент — швидкість падіння, град/с.</summary>
        public event Action<TrickSide, float> Landed;
        /// <summary>Удар підвіски (приземлення, лежачий поліцейський). Аргумент — сила 0..1.</summary>
        public event Action<float> Bumped;
        public event Action Crashed;
        public event Action Respawned;
        public event Action VehicleChanged;

        const float G = 9.81f;
        const string KeyVehicle = "stunt.vehicle";

        Rigidbody rb;
        BoxCollider body;
        PhysicsMaterial slickMaterial, crashMaterial;
        float yaw;
        float roll;
        float rearWheelAngle, frontWheelAngle;
        float popCooldownLeft;
        float popKick;
        float wobblePhase;
        float squat;
        Vector3 pivotVelocity;
        Vector3 pitchPivotRestPos;
        Vector3 spawnPosition;
        float spawnYaw;

        // Підвіска: висота землі під кожним колесом і стиск.
        float groundRear, groundFront;
        float prevGroundRear, prevGroundFront;
        float compRear, compFront;
        float prevCompRear, prevCompFront;
        bool contactRear, contactFront;
        bool hasGroundSample;
        float terrainPitch;
        float terrainRoll;     // нахил убік на косогорі, градуси
        float groundSlope;     // кут схилу вздовж байка, градуси (+ — вгору)
        bool slopeValid;
        float surfaceGrip = 1f;

        // Частини активної моделі.
        Transform rearWheel, frontWheel, rider, riderBody;
        Vector3 rearWheelRest, frontWheelRest;
        float modelScale = 1f;
        ParticleSystem burnoutSmoke;
        RiderRagdoll ragdoll;
        Vector3 riderLocalPos;
        Quaternion riderLocalRot;
        Transform riderParent;
        Vector3 riderBodyRestPos;
        // Початкові пози всіх моделей (щоб повертати після падіння).
        Transform[] riderParents;
        Vector3[] riderPositions, riderBodyRests, rearRests, frontRests;
        Quaternion[] riderRotations;
        float shiftCutLeft;
        bool clutchWasIn;
        readonly RaycastHit[] hits = new RaycastHit[8];

        // ============================================================ Налаштування

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.freezeRotation = true;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (input == null) input = GetComponent<BikeInput>();

            yaw = transform.eulerAngles.y;
            spawnPosition = transform.position;
            spawnYaw = yaw;

            body = GetComponent<BoxCollider>();
            slickMaterial = body != null ? body.sharedMaterial : null;
            crashMaterial = new PhysicsMaterial("BikeCrash")
            {
                dynamicFriction = 0.5f,
                staticFriction = 0.6f,
                bounciness = 0.15f,
                frictionCombine = PhysicsMaterialCombine.Average,
            };

            int n = vehicles?.Length ?? 0;
            riderParents = new Transform[n];
            riderPositions = new Vector3[n];
            riderRotations = new Quaternion[n];
            riderBodyRests = new Vector3[n];
            rearRests = new Vector3[n];
            frontRests = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var v = vehicles[i].visual;
                if (v == null) continue;
                if (v.rider != null)
                {
                    riderParents[i] = v.rider.parent;
                    riderPositions[i] = v.rider.localPosition;
                    riderRotations[i] = v.rider.localRotation;
                    var rd = v.rider.GetComponent<RiderRagdoll>();
                    if (rd == null) rd = v.rider.gameObject.AddComponent<RiderRagdoll>();
                    rd.bodyRoot = v.riderBody != null ? v.riderBody : v.rider;
                }
                if (v.riderBody != null) riderBodyRests[i] = v.riderBody.localPosition;
                if (v.rearWheel != null) rearRests[i] = v.rearWheel.localPosition;
                if (v.frontWheel != null) frontRests[i] = v.frontWheel.localPosition;
            }

            int start = PlayerPrefs.GetInt(KeyVehicle, startVehicle);
            if (!Progress.VehicleUnlocked(start)) start = 0;
            if (n > 0) SelectVehicle(Mathf.Clamp(start, 0, n - 1));
        }

        VehicleProfile tunedProfile;

        /// <summary>Перечитати встановлені деталі тюнінгу для поточного транспорту (після покупки в гаражі).</summary>
        public void RefreshTuning()
        {
            if (vehicles == null || CurrentVehicle < 0 || CurrentVehicle >= vehicles.Length) return;
            if (tunedProfile != null) Destroy(tunedProfile);
            tunedProfile = Tuning.Build(vehicles[CurrentVehicle].profile, CurrentVehicle);
            profile = tunedProfile != null ? tunedProfile : vehicles[CurrentVehicle].profile;
            VehicleChanged?.Invoke();
        }

        /// <summary>Вмикає модель і налаштування транспорту i.</summary>
        void SelectVehicle(int i)
        {
            CurrentVehicle = i;
            for (int j = 0; j < vehicles.Length; j++)
                if (vehicles[j].visual != null) vehicles[j].visual.gameObject.SetActive(j == i);

            var slot = vehicles[i];
            if (tunedProfile != null) Destroy(tunedProfile);
            tunedProfile = Tuning.Build(slot.profile, i);
            profile = tunedProfile != null ? tunedProfile : slot.profile;
            var v = slot.visual;
            rearWheel = v.rearWheel;
            frontWheel = v.frontWheel;
            rearWheelRest = rearRests[i];
            frontWheelRest = frontRests[i];
            modelScale = Mathf.Max(0.01f, v.modelScale);
            rider = v.rider;
            riderBody = v.riderBody;
            ragdoll = rider != null ? rider.GetComponent<RiderRagdoll>() : null;
            burnoutSmoke = v.burnoutSmoke;
            riderParent = riderParents[i];
            riderLocalPos = riderPositions[i];
            riderLocalRot = riderRotations[i];
            riderBodyRestPos = riderBodyRests[i];

            pitchPivotRestPos = new Vector3(0f, profile.wheelRadius, -profile.wheelbase * 0.5f);
            ResetPivots();
            SetRidingCollider();

            Standing = profile.alwaysStanding;
            Gear = 1;
            Rpm01 = 0.15f;
            ClutchIn = false;
            clutchWasIn = false;
            shiftCutLeft = 0f;
            hasGroundSample = false;
        }

        /// <summary>
        /// Коробка байка, поки їдеш: піднята над землею (під нею проходять бордюри й лежачі поліцейські),
        /// без тертя, щоб не гальмувала об стіни. Землю тримають промені коліс.
        /// </summary>
        void SetRidingCollider()
        {
            if (body == null) return;
            float len = profile.wheelbase + 2f * profile.wheelRadius;
            body.size = new Vector3(0.45f, 0.65f, len);
            body.center = new Vector3(0f, profile.groundClearance + 0.325f, 0f);
            body.sharedMaterial = slickMaterial;
        }

        void ResetPivots()
        {
            if (pitchPivot != null)
            {
                pitchPivot.localPosition = pitchPivotRestPos;
                pitchPivot.localRotation = Quaternion.identity;
            }
            if (rollPivot != null) rollPivot.localRotation = Quaternion.identity;
        }

        // ============================================================ Перемикання і респавн

        /// <summary>Пересісти на інший транспорт прямо на місці.</summary>
        public void SwitchVehicle(int i)
        {
            if (vehicles == null || i < 0 || i >= vehicles.Length || i == CurrentVehicle) return;
            if (State == BikeState.Crashed) RecoverFromCrash(transform.position + Vector3.up * 0.3f, yaw);
            ClearOnFoot();
            ReattachRider();
            ResetRideState();
            if (burnoutSmoke != null) burnoutSmoke.Clear();
            SelectVehicle(i);
            PlayerPrefs.SetInt(KeyVehicle, i);
            PlayerPrefs.Save();
            rb.linearVelocity = Vector3.zero;
            Respawned?.Invoke();
            VehicleChanged?.Invoke();
        }

        public void Respawn()
        {
            RecoverFromCrash(spawnPosition, spawnYaw);
            ClearOnFoot();
            ReattachRider();
            ResetRideState();
            yaw = spawnYaw;
            Gear = 1;
            shiftCutLeft = 0f;
            input.ConsumePop();
            rb.linearVelocity = Vector3.zero;
            rb.position = spawnPosition;
            rb.rotation = Quaternion.Euler(0f, spawnYaw, 0f);
            transform.SetPositionAndRotation(spawnPosition, Quaternion.Euler(0f, spawnYaw, 0f));
            hasGroundSample = false;
            Respawned?.Invoke();
        }

        void ResetRideState()
        {
            State = BikeState.Riding;
            Pitch = 0f;
            PitchVelocity = 0f;
            Speed = 0f;
            Slip = 0f;
            Lean = 0f;
            roll = 0f;
            popCooldownLeft = 0f;
            InBurnout = false;
            Standing = profile.alwaysStanding;
        }

        /// <summary>Повертає фізику «їзди» після падіння: без обертання, піднятий колайдер, рівно.</summary>
        void RecoverFromCrash(Vector3 position, float heading)
        {
            if (State != BikeState.Crashed) return;
            rb.angularVelocity = Vector3.zero;
            rb.freezeRotation = true;
            var upright = Quaternion.Euler(0f, heading, 0f);
            rb.rotation = upright;
            rb.position = position;
            transform.SetPositionAndRotation(position, upright);
            yaw = heading;
            SetRidingCollider();
            ResetPivots();
        }

        // ============================================================ Пішки

        /// <summary>Повертає байку звичайний стан «з вершником».</summary>
        void ClearOnFoot()
        {
            if (Parked)
            {
                rb.isKinematic = false;
                Parked = false;
            }
            RiderAway = false;
            if (rider != null) rider.gameObject.SetActive(true);
        }

        /// <summary>Зупинити байк і залишити стояти (вершник зліз).</summary>
        public void Park()
        {
            if (State != BikeState.Riding) return;
            Speed = 0f;
            Slip = 0f;
            Pitch = 0f;
            PitchVelocity = 0f;
            Lean = 0f;
            InBurnout = false;
            rb.linearVelocity = Vector3.zero;
            rb.isKinematic = true;
            Parked = true;
        }

        /// <summary>
        /// Вершник іде з байка пішки. Після падіння — встає з того місця, де лежить регдол.
        /// Повертає точку, де він стоїть.
        /// </summary>
        public Vector3 TakeRiderOff(bool fromCrash)
        {
            Vector3 at = transform.position;
            if (fromCrash && ragdoll != null && ragdoll.Active && ragdoll.bodyRoot != null)
            {
                var torso = ragdoll.bodyRoot.Find("Torso");
                if (torso != null) at = torso.position;
            }
            ReattachRider();
            if (rider != null) rider.gameObject.SetActive(false);
            RiderAway = true;
            return at;
        }

        /// <summary>Сісти на байк: якщо лежить — підняти його на колеса там, де лежить.</summary>
        public void Mount(float fallbackHeading)
        {
            if (State == BikeState.Crashed)
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                float heading = f.magnitude > 0.3f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : fallbackHeading;
                Vector3 c = BikeCenter;
                Vector3 pos = new Vector3(c.x, c.y - 0.4f, c.z);
                if (CastGround(c + Vector3.up * 1.5f, out float h, out _)) pos.y = h + 0.05f;
                RecoverFromCrash(pos, heading);
                ResetRideState();
                rb.linearVelocity = Vector3.zero;
                hasGroundSample = false;
            }
            ClearOnFoot();
            ReattachRider();
            Gear = 1;
            input.ConsumePop();
            input.ConsumeStand();
            Respawned?.Invoke();
        }

        public void SetSpawn(Vector3 position, float yawDegrees)
        {
            spawnPosition = position;
            spawnYaw = yawDegrees;
        }

        // ============================================================ Цикл

        void Update()
        {
            if (input.ConsumeRespawn()) Respawn();
            int select = input.ConsumeVehicleSelect();
            if (RiderAway) select = -1;
            if (select >= 0)
            {
                if (Progress.VehicleUnlocked(select)) SwitchVehicle(select);
                else
                {
                    var hud = FindFirstObjectByType<StuntHUD>();
                    if (hud != null) hud.ShowMessage($"{Progress.Vehicles[select].name} закритий — відкрий у меню (Esc)", false);
                }
            }
            if (State == BikeState.Riding && input.ConsumeStand() && !profile.alwaysStanding && !RiderAway) Standing = !Standing;
            if (State == BikeState.Riding) UpdateVisuals(Time.deltaTime);
            else UpdateCrashVisuals(Time.deltaTime);
        }

        void FixedUpdate()
        {
            if (State == BikeState.Crashed) return; // байк і вершник — звичайна фізика
            if (Parked) return;                      // стоїть без вершника

            float dt = Time.fixedDeltaTime;
            SampleGround(dt);
            ApplySuspension(dt);
            SimulateRiding(dt);
            if (State == BikeState.Crashed) return;

            rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            // Рух уздовж схилу: на землі вертикальна швидкість іде за нахилом (плавно вгору/вниз гори,
            // а з гребеня чи трампліна байк злітає з цією швидкістю).
            float vy = rb.linearVelocity.y;
            if (Grounded && slopeValid)
                vy = Mathf.Lerp(vy, Speed * Mathf.Tan(groundSlope * Mathf.Deg2Rad), 1f - Mathf.Exp(-3.5f * dt));
            rb.linearVelocity = fwd * Speed + right * Slip + Vector3.up * vy + pivotVelocity;
            pivotVelocity = Vector3.zero;
        }

        // ============================================================ Підвіска і рельєф

        /// <summary>Висота землі під задньою і передньою віссю (промені вниз).</summary>
        void SampleGround(float dt)
        {
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float half = profile.wheelbase * 0.5f;
            float top = 0.8f;
            Vector3 pos = rb.position;

            prevGroundRear = groundRear;
            prevGroundFront = groundFront;
            bool hitR = CastGround(pos - fwd * half + Vector3.up * top, out groundRear, out float gripR);
            bool hitF = CastGround(pos + fwd * half + Vector3.up * top, out groundFront, out _);
            if (!hitR) groundRear = pos.y - 10f;
            if (!hitF) groundFront = pos.y - 10f;
            surfaceGrip = gripR;
            if (!hasGroundSample)
            {
                prevGroundRear = groundRear;
                prevGroundFront = groundFront;
                hasGroundSample = true;
            }

            // Схил уздовж байка: з висот землі під обома осями (працює і на горбах, і на лежачих поліцейських,
            // і у вілі — переднє колесо в повітрі, а земля під ним однаково відома).
            bool nearGround = hitR && pos.y - groundRear < 0.6f;
            slopeValid = hitR && hitF && nearGround;
            groundSlope = slopeValid ? Mathf.Clamp(Mathf.Atan2(groundFront - groundRear, profile.wheelbase) * Mathf.Rad2Deg, -40f, 40f) : groundSlope;
            if (slopeValid)
                terrainPitch = Mathf.Lerp(terrainPitch, groundSlope, 1f - Mathf.Exp(-4.3f * dt));
            else
                terrainPitch = Mathf.MoveTowards(terrainPitch, 0f, 25f * dt); // у польоті повільно вирівнюється

            // Косогір: земля ліворуч і праворуч від байка.
            Vector3 rightV = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            float side = 0f;
            if (nearGround && CastGround(pos + rightV * 0.35f + Vector3.up * top, out float hRight, out _)
                && CastGround(pos - rightV * 0.35f + Vector3.up * top, out float hLeft, out _))
                side = Mathf.Clamp(Mathf.Atan2(hRight - hLeft, 0.7f) * Mathf.Rad2Deg, -25f, 25f);
            terrainRoll = Mathf.Lerp(terrainRoll, side, 1f - Mathf.Exp(-3f * dt));
        }

        bool CastGround(Vector3 from, out float height, out float grip)
        {
            height = 0f;
            grip = 1f;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, 2f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.rigidbody != null) continue; // земля — лише нерухоме: не себе, не регдол, не машини й конуси
                if (h.distance < best)
                {
                    best = h.distance;
                    height = h.point.y;
                    // Трава слизька, ґрунт лісу — посередині, асфальт — найкраще.
                    grip = h.collider.name == "Grass" ? 0.6f : h.collider is TerrainCollider ? 0.72f : 1f;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// Пружина і амортизатор під кожним колесом, що зараз на землі. Колесо у вілі чи стопі в повітрі
        /// не тримає. Різкий підйом землі під переднім колесом (лежачий поліцейський) підкидає перед.
        /// </summary>
        void ApplySuspension(float dt)
        {
            var p = profile;
            float y = rb.position.y;
            bool rearDown = Pitch >= -0.01f;
            bool frontDown = Pitch <= 0.01f;

            prevCompRear = compRear;
            prevCompFront = compFront;
            // Стиск: скільки колесо «зайшло» в землю відносно вільного ходу. У спокої — springSag.
            // М'яка підвіска: пружина м'якша за профіль, хід довший, гасіння сильніше (без підскоків).
            float sag = p.springSag * SoftSag, travel = p.suspensionTravel * SoftTravel;
            compRear = groundRear - y + sag;
            compFront = groundFront - y + sag;
            contactRear = rearDown && compRear > 0f;
            contactFront = frontDown && compFront > 0f;
            Grounded = contactRear || (rearDown && compRear > -0.04f);

            float k = rb.mass * G / (2f * sag);
            float c = 2f * Mathf.Sqrt(k * rb.mass * 0.5f) * Mathf.Max(p.springDamping, SoftDamping);
            float force = 0f;
            float bump = 0f;
            if (contactRear)
            {
                float rate = (compRear - prevCompRear) / dt;
                force += k * compRear + c * rate;
                if (compRear > travel) force += k * 4f * (compRear - travel); // упор
                bump = Mathf.Max(bump, rate);
            }
            if (contactFront)
            {
                float rate = (compFront - prevCompFront) / dt;
                force += k * compFront + c * rate;
                if (compFront > travel) force += k * 4f * (compFront - travel);
                bump = Mathf.Max(bump, rate);
            }
            if (force > 0f) rb.AddForce(Vector3.up * force, ForceMode.Force);
            if (bump > 2f) Bumped?.Invoke(Mathf.Clamp01((bump - 1.2f) / 4f));

            // Перешкода під колесом на швидкості підкидає це колесо.
            float riseF = (groundFront - prevGroundFront) / dt;
            float riseR = (groundRear - prevGroundRear) / dt;
            if (State == BikeState.Riding && Speed > 2f)
            {
                // Лише РІЗКА різниця між колесами (перешкода), а не рівний підйом гори.
                float relF = riseF - riseR, relR = riseR - riseF;
                if (frontDown && Pitch >= -0.01f && relF > 0.7f && riseF < 20f)
                {
                    Pitch = Mathf.Max(Pitch, 0.05f);
                    PitchVelocity += relF * p.bumpKick * SoftBump;
                }
                else if (rearDown && Pitch <= 0.01f && relR > 0.7f && riseR < 20f)
                {
                    Pitch = Mathf.Min(Pitch, -0.05f);
                    PitchVelocity -= relR * p.bumpKick * 0.6f * SoftBump;
                }
            }
        }

        // ============================================================ Їзда

        void SimulateRiding(float dt)
        {
            var p = profile;
            Quaternion headingRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fwd = headingRot * Vector3.forward;
            Vector3 right = headingRot * Vector3.right;

            // Якщо байк уперся в перешкоду, справжня швидкість менша за нашу — підхоплюємо її.
            Vector3 v = rb.linearVelocity;
            float actual = Vector3.Dot(v, fwd);
            if (actual < Speed - 0.5f) Speed = Mathf.Max(0f, actual);
            float actualSide = Vector3.Dot(v, right);
            if (Mathf.Abs(actualSide) < Mathf.Abs(Slip) - 0.5f) Slip = actualSide;

            float speed01 = Mathf.Clamp01(Speed / p.MaxSpeed);
            bool flat = Mathf.Abs(Pitch) <= 0.01f;
            bool rearDown = Pitch >= -0.01f;
            bool frontOnGround = Pitch <= 0.01f;

            // --- Трансмісія: зчеплення і передачі (пітбайк). 0 = тяги немає. ---
            float drive = UpdateDrivetrain(dt, flat);
            flat = Mathf.Abs(Pitch) <= 0.01f; // кидок зчеплення міг підняти колесо

            // --- Поздовжній рух ---
            float accel = Grounded && rearDown ? input.Throttle * drive * p.maxAccel * (1f - speed01) : 0f;
            float decel = p.coastDecel + p.airDragK * Speed * Speed;
            if (rearDown) decel += input.RearBrake * p.rearBrakeDecel;
            if (frontOnGround)
                decel += input.FrontBrake * (InStoppie ? p.stoppieBrakeDecel : p.frontBrakeDecel);
            // Гора: вгору гравітація гальмує, вниз — розганяє.
            float slopeAccel = Grounded && slopeValid ? -G * Mathf.Sin(groundSlope * Mathf.Deg2Rad) : 0f;
            float oldSpeed = Speed;
            Speed = Mathf.Max(0f, Speed + (accel - decel + slopeAccel) * dt);
            if (Speed < 0.05f && input.Throttle < 0.01f) Speed = 0f;
            // Присідання задньої підвіски від розгону (лише візуально).
            squat = Mathf.Lerp(squat, Mathf.Clamp((Speed - oldSpeed) / dt / p.maxAccel, -1f, 1f), 1f - Mathf.Exp(-6f * dt));

            InBurnout = Grounded && flat && Speed < 1.5f && input.Throttle > 0.4f && input.FrontBrake > 0.4f;

            // --- Поворот ---
            float oldYaw = yaw;
            if (InStoppie || InBurnout)
            {
                // У стопі кермо розвертає зад навколо переднього колеса; у бернауті — «пончики».
                float rate = InStoppie ? p.stoppiePivotRate : p.burnoutPivotRate * input.Throttle;
                yaw += input.Steer * rate * dt;
                Lean = Mathf.MoveTowards(Lean, 0f, p.leanRate * dt);
                Vector3 newFwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                // Корінь посередині між колесами: зсуваємо його так, щоб переднє колесо стояло на місці.
                pivotVelocity = (fwd - newFwd) * (p.wheelbase * 0.5f) / dt;
            }
            else
            {
                // Нахил: на швидкості кермо нахиляє байк, і нахил повертає (g·tan(нахилу)/швидкість).
                // На малій швидкості повертає саме кермо.
                float maxLean = InWheelie ? p.wheelieMaxLean : p.maxLean;
                float leanAuthority = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 6f, Speed));
                Lean = Mathf.MoveTowards(Lean, input.Steer * maxLean * leanAuthority, p.leanRate * dt);

                float yawFromLean = Speed > 0.5f ? Mathf.Tan(Lean * Mathf.Deg2Rad) * G / Speed * Mathf.Rad2Deg : 0f;
                float yawFromBar = input.Steer * p.steerRate * Mathf.Clamp01(Speed / 2f);
                float yawRate = Mathf.Lerp(yawFromBar, yawFromLean, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 6f, Speed)));
                yawRate = Mathf.Clamp(yawRate, -p.steerRate * 1.3f, p.steerRate * 1.3f);
                yaw += yawRate * dt;
            }

            // --- Зчеплення з дорогою і занос ---
            // Швидкість лишається там, куди їхав; курс повернувся. Різницю «з'їдає» шина, скільки може.
            Vector3 vel = fwd * Speed + right * Slip;
            Quaternion newRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 nFwd = newRot * Vector3.forward, nRight = newRot * Vector3.right;
            Speed = Mathf.Max(0f, Vector3.Dot(vel, nFwd));
            Slip = Vector3.Dot(vel, nRight);

            float gripFactor = 1f;
            if (!flat) gripFactor *= p.oneWheelGrip;                      // вілі / стопі — одне колесо
            if (rearDown && input.RearBrake > 0.7f && Speed > 3f) gripFactor *= p.lockedRearGrip; // заблоковане колесо
            if (!Grounded && !InStoppie) gripFactor *= 0.2f;
            float grip = p.tireGrip * surfaceGrip * gripFactor * DayNight.Grip * G;
            Slip = Mathf.MoveTowards(Slip, 0f, grip * dt);

            // Занадто сильний занос на швидкості — байк лягає на бік.
            if (Mathf.Abs(Slip) > p.lowsideSlip && Speed > 5f)
            {
                Crash(CrashKind.Lowside);
                return;
            }

            // --- Ривок (Ctrl): вириває переднє колесо. Сам газ з землі колесо не піднімає. ---
            popCooldownLeft -= dt;
            if (input.ConsumePop() && flat && Grounded && popCooldownLeft <= 0f)
            {
                PitchVelocity = p.popImpulse * Mathf.Lerp(p.popWithoutThrottle, 1f, input.Throttle);
                Pitch = 0.05f;
                flat = false;
                popCooldownLeft = p.popCooldown;
                popKick = 1f;
            }

            SimulatePitch(dt, drive, speed01, flat);
        }

        void SimulatePitch(float dt, float drive, float speed01, bool flat)
        {
            var p = profile;
            float torque;
            if (Pitch > 0f)
            {
                // ВІЛІ: газ піднімає, заднє гальмо опускає, гравітація тягне до точки балансу і далі назад.
                // Передача впливає на розгін, але не на те, як газ тримає колесо: інакше на 3-й і 4-й
                // вілі неможливо втримати. Під час перемикання тяга на мить зникає.
                float wheelieDrive = drive > 0f ? Mathf.Max(1f, drive) : 0f;
                torque = Grounded
                    ? input.Throttle * wheelieDrive * p.wheelieTorque * Mathf.Lerp(1f, p.wheelieTorqueAtTopSpeed, speed01)
                    : 0f;
                torque -= p.gravityTorque * Mathf.Cos((Pitch + 90f - p.balancePoint) * Mathf.Deg2Rad);
                // Заднє гальмо рятує від перекидання біля точки балансу, але ближче до землі слабшає до нуля:
                // ним не можна «кинути» байк на переднє колесо.
                float brakeFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                    p.balancePoint - p.brakeFadeStart, p.balancePoint - p.brakeFullAt, Pitch));
                torque -= input.RearBrake * p.brakePitchTorque * brakeFade;
            }
            else
            {
                // СТОПІ (кут від'ємний): переднє гальмо на швидкості задирає зад,
                // гравітація повертає зад на землю, а за точкою балансу — перекидає вперед.
                float brakeLift = input.FrontBrake * p.stoppieTorque * Mathf.Clamp01(Speed / p.stoppieFullSpeed);
                torque = -brakeLift
                         + p.stoppieGravityTorque * Mathf.Cos((-Pitch + 90f - p.stoppieBalancePoint) * Mathf.Deg2Rad);

                // На рівному: якщо гальмо не переважує вагу, нічого не відбувається.
                if (flat && torque >= 0f)
                {
                    Pitch = 0f;
                    PitchVelocity = 0f;
                    return;
                }
            }
            torque -= p.pitchDamping * PitchVelocity;

            float before = Pitch;
            PitchVelocity += torque * dt;
            Pitch += PitchVelocity * dt;

            // Перетнули нуль — колесо стало на землю. Підвіска приймає удар.
            if (before > 0f && Pitch <= 0f)
            {
                float impact = -PitchVelocity;
                Pitch = 0f;
                PitchVelocity = 0f;
                LandingHit(impact);
                if (impact > 1f) Landed?.Invoke(TrickSide.Wheelie, impact);
            }
            else if (before < 0f && Pitch >= 0f)
            {
                float impact = PitchVelocity;
                Pitch = 0f;
                PitchVelocity = 0f;
                LandingHit(impact);
                if (impact > 1f) Landed?.Invoke(TrickSide.Stoppie, impact);
            }

            if (Pitch >= p.CrashAngle) Crash(CrashKind.LoopOut);
            else if (Pitch <= -p.StoppieCrashAngle) Crash(CrashKind.OverTheBars);
        }

        /// <summary>Колесо гупнуло об землю: байк просідає на підвісці і відскакує.</summary>
        void LandingHit(float impactDegPerSec)
        {
            if (impactDegPerSec < 5f) return;
            float push = impactDegPerSec * profile.landingCompression * SoftLanding;
            rb.AddForce(Vector3.down * push, ForceMode.VelocityChange);
            Bumped?.Invoke(Mathf.Clamp01(impactDegPerSec / 200f));
        }

        /// <summary>
        /// Зчеплення і передачі. Повертає множник тяги: 0, поки зчеплення вижате або йде перемикання,
        /// більше 1 на низьких передачах, менше — на високих.
        /// Кинув зчеплення на високих обертах — переднє колесо злітає (класичне вілі на пітбайку).
        /// </summary>
        float UpdateDrivetrain(float dt, bool flat)
        {
            var p = profile;
            if (!p.hasClutch)
            {
                ClutchIn = false;
                Rpm01 = input.Throttle;
                return 1f;
            }

            // Автомат: зчеплення гравцеві не потрібне, коробка все робить сама.
            ClutchIn = p.clutchControl && input.Clutch;
            float gearTop = p.MaxSpeed * Gear / p.gears;

            if (ClutchIn)
            {
                // Двигун вільно крутиться від газу.
                Rpm01 = Mathf.MoveTowards(Rpm01, Mathf.Max(0.15f, input.Throttle), 2.5f * dt);
                clutchWasIn = true;
                return 0f;
            }

            if (clutchWasIn)
            {
                clutchWasIn = false;
                if (Rpm01 > 0.35f && Grounded && Pitch >= 0f)
                {
                    float kick = p.clutchPopImpulse * Rpm01;
                    if (flat)
                    {
                        PitchVelocity = kick;
                        Pitch = 0.05f;
                    }
                    else PitchVelocity += kick * 0.5f; // підкинути вже підняте вілі
                    popKick = 1f;
                }
            }

            Rpm01 = Mathf.Clamp(Speed / gearTop, 0.15f, 1f);

            // Автоматичне перемикання: вгору на відсічці, з короткою паузою тяги; вниз — без паузи.
            if (Rpm01 > 0.97f && Gear < p.gears && input.Throttle > 0.1f)
            {
                Gear++;
                shiftCutLeft = p.shiftCutTime;
            }
            else if (Gear > 1 && Speed < p.MaxSpeed * (Gear - 1) / p.gears * 0.55f)
                Gear--;

            if (shiftCutLeft > 0f)
            {
                shiftCutLeft -= dt;
                return 0f;
            }
            return p.gears > 1 ? Mathf.Lerp(1.25f, 0.8f, (Gear - 1f) / (p.gears - 1f)) : 1f;
        }

        // ============================================================ Удари і падіння

        public enum CrashKind { LoopOut, OverTheBars, Lowside, Impact }

        void OnCollisionEnter(Collision c)
        {
            if (State != BikeState.Riding) return;
            // Конуси й інша легка дрібниця відлітають, байк не падає.
            if (c.rigidbody != null && c.rigidbody.mass < ignoreMassBelow) return;
            foreach (var contact in c.contacts)
            {
                // Удар має бути збоку або спереду, а не знизу.
                if (Mathf.Abs(contact.normal.y) < 0.6f && c.relativeVelocity.magnitude > crashImpactSpeed)
                {
                    Crash(CrashKind.Impact);
                    return;
                }
            }
        }

        public CrashKind LastCrash { get; private set; }

        // М'якість фізики (множники до профілю транспорту).
        const float SoftSag = 2.8f, SoftTravel = 2.1f, SoftDamping = 0.85f, SoftBump = 0.28f, SoftLanding = 0.24f;

        public void Crash() => Crash(CrashKind.Impact);

        /// <summary>
        /// Байк стає звичайним фізичним тілом у тій позі, в якій його видно (з кутом вілі й нахилом),
        /// і далі кувиркається сам. Вершник розсипається регдолом.
        /// </summary>
        public void Crash(CrashKind kind)
        {
            if (State == BikeState.Crashed) return;
            State = BikeState.Crashed;
            LastCrash = kind;
            InBurnout = false;
            if (burnoutSmoke != null)
            {
                var em = burnoutSmoke.emission;
                em.rateOverTime = 0f;
            }

            Quaternion headingRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fwd = headingRot * Vector3.forward, right = headingRot * Vector3.right;
            Vector3 vel = fwd * Speed + right * Slip + Vector3.up * Mathf.Max(0f, rb.linearVelocity.y);

            // Поза моделі у світі зараз.
            var visual = vehicles != null && CurrentVehicle >= 0 ? vehicles[CurrentVehicle].visual.transform : transform;
            Vector3 visPos = visual.position;
            Quaternion visRot = visual.rotation;

            EjectRider(kind, vel);

            // Переносимо позу моделі на корінь: модель стає рівно відносно кореня, а корінь — як була модель.
            ResetPivots();
            Vector3 localOffset = transform.InverseTransformPoint(visual.position); // зсув моделі в «рівному» стані
            Quaternion newRot = visRot;
            Vector3 newPos = visPos - newRot * localOffset;
            rb.freezeRotation = false;
            rb.rotation = newRot;
            rb.position = newPos;
            transform.SetPositionAndRotation(newPos, newRot);

            if (body != null)
            {
                float len = profile.wheelbase + 2f * profile.wheelRadius;
                body.size = new Vector3(0.4f, 0.9f, len);
                body.center = new Vector3(0f, 0.45f, 0f);
                body.sharedMaterial = crashMaterial;
            }

            rb.linearVelocity = vel;
            Vector3 spin = kind switch
            {
                // Кут вілі продовжує крутитись: назад через заднє колесо або вперед через переднє.
                CrashKind.LoopOut => -right * Mathf.Max(2.5f, PitchVelocity * Mathf.Deg2Rad),
                CrashKind.OverTheBars => right * Mathf.Max(2.5f, -PitchVelocity * Mathf.Deg2Rad),
                // Лягає на бік у бік заносу.
                CrashKind.Lowside => -fwd * Mathf.Sign(Slip == 0f ? Lean : Slip) * 4f,
                _ => right * UnityEngine.Random.Range(-2f, 2f) + fwd * UnityEngine.Random.Range(-3f, 3f),
            };
            rb.angularVelocity = spin;
            Crashed?.Invoke();
        }

        void EjectRider(CrashKind kind, Vector3 bikeVel)
        {
            if (rider == null) return;
            Quaternion headingRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fwd = headingRot * Vector3.forward, right = headingRot * Vector3.right;
            rider.SetParent(null, true);
            Vector3 throwDir = kind switch
            {
                CrashKind.LoopOut => -fwd * 2f + Vector3.up * 2.5f,
                CrashKind.OverTheBars => fwd * 3f + Vector3.up * 3f,
                CrashKind.Lowside => right * Mathf.Sign(Slip == 0f ? Lean : Slip) * 1.5f + Vector3.up * 1f,
                _ => fwd * 2.5f + Vector3.up * 3f,
            };
            Vector3 spin = right * UnityEngine.Random.Range(-5f, 5f) + fwd * UnityEngine.Random.Range(-3f, 3f);
            if (ragdoll != null) ragdoll.Activate(bikeVel * 0.9f + throwDir, spin, body);
        }

        /// <summary>Повертає вершника на байк після падіння.</summary>
        void ReattachRider()
        {
            if (ragdoll != null) ragdoll.Deactivate();
            if (rider == null || rider.parent == riderParent) return;
            rider.SetParent(riderParent, false);
            rider.localPosition = riderLocalPos;
            rider.localRotation = riderLocalRot;
        }

        // ============================================================ Візуал

        void UpdateVisuals(float dt)
        {
            var p = profile;
            float rearOffset = 0f;
            if (pitchPivot != null)
            {
                // Кут вілі + нахил дороги + присідання від газу.
                float visualPitch = ShowcasePitch >= 0f ? ShowcasePitch : Pitch + terrainPitch + (Pitch >= 0f ? squat * 1.2f : 0f);
                var rot = Quaternion.Euler(-visualPitch, 0f, 0f);
                pitchPivot.localRotation = rot;

                // Вілі крутиться навколо задньої осі; стопі — навколо передньої.
                Vector3 toFront = new Vector3(0f, 0f, p.wheelbase);
                Vector3 pos = Pitch < 0f ? pitchPivotRestPos + toFront - rot * toFront : pitchPivotRestPos;
                pitchPivot.localPosition = pos;
            }

            // Колеса тримаються землі, а рама з вершником гойдається на підвісці.
            float y = transform.position.y;
            rearOffset = Mathf.Clamp(groundRear - y, -0.06f, p.suspensionTravel * SoftTravel);
            float frontOffset = rearOffset; // нахил дороги вже враховано кутом рами
            if (Pitch < 0f) frontOffset = Mathf.Clamp(groundFront - y, -0.06f, p.suspensionTravel * SoftTravel);
            if (Pitch > 0.01f || ShowcasePitch > 0f) frontOffset = -0.06f;  // переднє в повітрі — вилка розтиснута
            if (Pitch < -0.01f) rearOffset = -0.06f;  // заднє в повітрі
            if (rearWheel != null) rearWheel.localPosition = rearWheelRest + Vector3.up * (rearOffset / modelScale);
            if (frontWheel != null) frontWheel.localPosition = frontWheelRest + Vector3.up * (frontOffset / modelScale);

            // Крен = нахил у повороті. У вілі байк ще трохи погойдується — вершник ловить баланс.
            float wobble = 0f;
            if (InWheelie)
            {
                wobblePhase += dt * (6f + Speed * 0.3f);
                float nervous = Mathf.Clamp01(Mathf.Abs(Pitch - p.balancePoint) / 30f) + 0.3f;
                wobble = (Mathf.Sin(wobblePhase) * 2.5f + Mathf.Sin(wobblePhase * 2.7f) * 1.2f) * nervous;
            }
            float slide = Mathf.Clamp(Slip * 4f, -15f, 15f);
            float targetRoll = -(Lean + wobble) + slide + terrainRoll;
            roll = Mathf.Lerp(roll, targetRoll, 1f - Mathf.Exp(-6f * dt));
            if (rollPivot != null) rollPivot.localRotation = Quaternion.Euler(0f, 0f, roll);

            float spin = Speed / Mathf.Max(0.05f, p.wheelRadius) * Mathf.Rad2Deg * dt;
            rearWheelAngle += InBurnout ? 1800f * dt : spin;
            frontWheelAngle += Pitch > 1f ? spin * 0.97f : spin;
            if (rearWheel != null) rearWheel.localRotation = Quaternion.Euler(rearWheelAngle, 0f, 0f);
            if (frontWheel != null) frontWheel.localRotation = Quaternion.Euler(frontWheelAngle, 0f, 0f);

            if (burnoutSmoke != null)
            {
                var emission = burnoutSmoke.emission;
                float smoke = InBurnout ? 70f * input.Throttle : Skidding ? 25f * Mathf.Clamp01(Mathf.Abs(Slip) / 4f) : 0f;
                emission.rateOverTime = smoke;
            }

            if (riderBody != null)
            {
                // Під час ривка вершник різко відкидається назад; на підвісці — трохи пружинить.
                popKick = Mathf.MoveTowards(popKick, 0f, 4f * dt);
                Vector3 target = riderBodyRestPos
                                 + new Vector3(0f, Standing && !p.alwaysStanding ? 0.25f : 0f, -popKick * 0.25f);
                riderBody.localPosition = Vector3.Lerp(riderBody.localPosition, target, 1f - Mathf.Exp(-10f * dt));
            }
        }

        void UpdateCrashVisuals(float dt)
        {
            float spin = Speed / Mathf.Max(0.05f, profile.wheelRadius) * Mathf.Rad2Deg * dt;
            Speed = Mathf.MoveTowards(Speed, 0f, 6f * dt);
            rearWheelAngle += spin;
            frontWheelAngle += spin;
            if (rearWheel != null) rearWheel.localRotation = Quaternion.Euler(rearWheelAngle, 0f, 0f);
            if (frontWheel != null) frontWheel.localRotation = Quaternion.Euler(frontWheelAngle, 0f, 0f);
        }
    }
}
