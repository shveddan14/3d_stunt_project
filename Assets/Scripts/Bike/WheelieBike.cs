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
    /// Аркадна фізика байка з вілі.
    ///
    /// Корінь — Rigidbody без обертання, що ковзає по землі на коробці без тертя: швидкість і поворот
    /// задає скрипт. Кут вілі (pitch) — окрема 1D-симуляція навколо задньої осі:
    ///   газ і нахил назад піднімають переднє колесо, гравітація тягне його вниз до точки балансу,
    ///   а за нею — назад, у перекидання. Заднє гальмо опускає перед.
    /// Так фізика вілі повністю під контролем і її легко докручувати, на відміну від WheelCollider.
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
        [Tooltip("Зміна швидкості при ударі (м/с), після якої байк падає.")]
        public float crashImpactSpeed = 6f;

        // ---- Стан, який читають HUD і очки ----
        public BikeState State { get; private set; } = BikeState.Riding;
        /// <summary>Кут вілі в градусах. 0 = обидва колеса на землі.</summary>
        public float Pitch { get; private set; }
        public float PitchVelocity { get; private set; }
        /// <summary>Швидкість уздовж руху, м/с.</summary>
        public float Speed { get; private set; }
        public float SpeedKmh => Speed * 3.6f;
        public bool Standing { get; private set; }
        public bool Grounded { get; private set; }
        public bool InWheelie => State == BikeState.Riding && Pitch >= profile.minWheelieAngle;
        public bool AtTwelveOClock =>
            InWheelie && Mathf.Abs(Pitch - profile.balancePoint) <= profile.twelveOClockWindow;
        /// <summary>Стопі: заднє колесо в повітрі (кут від'ємний).</summary>
        public bool InStoppie => State == BikeState.Riding && Pitch <= -profile.minStoppieAngle;
        /// <summary>Бернаут: газ + переднє гальмо на місці, заднє колесо буксує.</summary>
        public bool InBurnout { get; private set; }

        /// <summary>Номер активного транспорту в vehicles.</summary>
        public int CurrentVehicle { get; private set; } = -1;
        /// <summary>Передача (лише для транспорту зі зчепленням), від 1.</summary>
        public int Gear { get; private set; } = 1;
        /// <summary>Оберти двигуна 0..1 (для транспорту зі зчепленням).</summary>
        public float Rpm01 { get; private set; }
        public bool ClutchIn { get; private set; }

        /// <summary>Колесо повернулось на землю після вілі або стопі. Аргумент — швидкість падіння, град/с.</summary>
        public event Action<TrickSide, float> Landed;
        public event Action Crashed;
        public event Action Respawned;
        public event Action VehicleChanged;

        Rigidbody rb;
        float yaw;
        float roll;
        float rearWheelAngle, frontWheelAngle;
        float popCooldownLeft;
        float popKick;
        Vector3 pivotVelocity;
        bool crashedForward;
        Vector3 pitchPivotRestPos;
        Vector3 spawnPosition;
        float spawnYaw;
        // Частини активної моделі.
        Transform rearWheel, frontWheel, rider, riderBody;
        ParticleSystem burnoutSmoke;
        Vector3 riderLocalPos;
        Quaternion riderLocalRot;
        Transform riderParent;
        Vector3 riderBodyRestPos;
        // Початкові пози вершників усіх моделей (щоб повертати після падіння).
        Transform[] riderParents;
        Vector3[] riderPositions, riderBodyRests;
        Quaternion[] riderRotations;
        BoxCollider body;
        float shiftCutLeft;
        bool clutchWasIn;
        const string KeyVehicle = "stunt.vehicle";
        readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (input == null) input = GetComponent<BikeInput>();

            yaw = transform.eulerAngles.y;
            spawnPosition = transform.position;
            spawnYaw = yaw;

            body = GetComponent<BoxCollider>();

            int n = vehicles?.Length ?? 0;
            riderParents = new Transform[n];
            riderPositions = new Vector3[n];
            riderRotations = new Quaternion[n];
            riderBodyRests = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var v = vehicles[i].visual;
                if (v == null) continue;
                if (v.rider != null)
                {
                    riderParents[i] = v.rider.parent;
                    riderPositions[i] = v.rider.localPosition;
                    riderRotations[i] = v.rider.localRotation;
                }
                if (v.riderBody != null) riderBodyRests[i] = v.riderBody.localPosition;
            }

            int start = PlayerPrefs.GetInt(KeyVehicle, startVehicle);
            if (n > 0) SelectVehicle(Mathf.Clamp(start, 0, n - 1));
        }

        /// <summary>Вмикає модель і налаштування транспорту i.</summary>
        void SelectVehicle(int i)
        {
            CurrentVehicle = i;
            for (int j = 0; j < vehicles.Length; j++)
                if (vehicles[j].visual != null) vehicles[j].visual.gameObject.SetActive(j == i);

            var slot = vehicles[i];
            profile = slot.profile;
            var v = slot.visual;
            rearWheel = v.rearWheel;
            frontWheel = v.frontWheel;
            rider = v.rider;
            riderBody = v.riderBody;
            burnoutSmoke = v.burnoutSmoke;
            riderParent = riderParents[i];
            riderLocalPos = riderPositions[i];
            riderLocalRot = riderRotations[i];
            riderBodyRestPos = riderBodyRests[i];

            // Опора кута стоїть на задній осі цього транспорту.
            pitchPivotRestPos = new Vector3(0f, profile.wheelRadius, -profile.wheelbase * 0.5f);
            if (pitchPivot != null) pitchPivot.localPosition = pitchPivotRestPos;
            if (body != null)
            {
                body.size = new Vector3(0.45f, 0.9f, profile.wheelbase + 2f * profile.wheelRadius);
                body.center = new Vector3(0f, 0.45f, 0f);
            }

            Standing = profile.alwaysStanding;
            Gear = 1;
            Rpm01 = 0.15f;
            ClutchIn = false;
            clutchWasIn = false;
            shiftCutLeft = 0f;
        }

        /// <summary>Пересісти на інший транспорт прямо на місці.</summary>
        public void SwitchVehicle(int i)
        {
            if (vehicles == null || i < 0 || i >= vehicles.Length || i == CurrentVehicle) return;
            ReattachRider();
            State = BikeState.Riding;
            Pitch = 0f;
            PitchVelocity = 0f;
            Speed = 0f;
            InBurnout = false;
            if (burnoutSmoke != null) burnoutSmoke.Clear();
            SelectVehicle(i);
            PlayerPrefs.SetInt(KeyVehicle, i);
            PlayerPrefs.Save();
            rb.linearVelocity = Vector3.zero;
            Respawned?.Invoke();
            VehicleChanged?.Invoke();
        }

        void Update()
        {
            if (input.ConsumeRespawn()) Respawn();
            int select = input.ConsumeVehicleSelect();
            if (select >= 0) SwitchVehicle(select);
            if (State == BikeState.Riding && input.ConsumeStand() && !profile.alwaysStanding) Standing = !Standing;
            UpdateVisuals(Time.deltaTime);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Grounded = CheckGrounded();

            if (State == BikeState.Riding) SimulateRiding(dt);
            else SimulateCrashed(dt);

            rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 v = rb.linearVelocity;
            rb.linearVelocity = fwd * Speed + Vector3.up * v.y + pivotVelocity;
            pivotVelocity = Vector3.zero;
        }

        void SimulateRiding(float dt)
        {
            var p = profile;
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            // Якщо байк уперся в перешкоду, справжня швидкість менша за нашу — підхоплюємо її.
            float actual = Vector3.Dot(rb.linearVelocity, fwd);
            if (actual < Speed - 0.5f) Speed = Mathf.Max(0f, actual);

            float speed01 = Mathf.Clamp01(Speed / p.MaxSpeed);
            bool flat = Mathf.Abs(Pitch) <= 0.01f;
            bool rearDown = Pitch >= -0.01f;   // заднє колесо на землі (рівно або вілі)
            bool frontOnGround = Pitch <= 0.01f; // переднє на землі (рівно або стопі)

            // --- Трансмісія: зчеплення і передачі (пітбайк). 0 = тяги немає. ---
            float drive = UpdateDrivetrain(dt, flat);
            flat = Mathf.Abs(Pitch) <= 0.01f; // кидок зчеплення міг підняти колесо

            // --- Поздовжній рух ---
            float accel = Grounded && rearDown ? input.Throttle * drive * p.maxAccel * (1f - speed01) : 0f;
            float decel = p.coastDecel + p.airDragK * Speed * Speed;
            if (rearDown) decel += input.RearBrake * p.rearBrakeDecel;
            if (frontOnGround)
                decel += input.FrontBrake * (InStoppie ? p.stoppieBrakeDecel : p.frontBrakeDecel);
            Speed = Mathf.Max(0f, Speed + (accel - decel) * dt);
            if (Speed < 0.05f && input.Throttle < 0.01f) Speed = 0f;

            // --- Поворот ---
            if (InStoppie)
            {
                // У стопі кермо розвертає зад навколо переднього колеса (для стопі з розворотом).
                float oldYaw = yaw;
                yaw += input.Steer * p.stoppiePivotRate * dt;
                Vector3 oldFwd = Quaternion.Euler(0f, oldYaw, 0f) * Vector3.forward;
                Vector3 newFwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                // Корінь байка посередині між колесами: зсуваємо його так, щоб переднє колесо стояло на місці.
                pivotVelocity = (oldFwd - newFwd) * (p.wheelbase * 0.5f) / dt;
            }
            else
            {
                float steerScale = Mathf.Lerp(1f, p.steerAtTopSpeed, speed01) * Mathf.Clamp01(Speed / 2f);
                if (InWheelie) steerScale *= p.wheelieSteerFactor;
                yaw += input.Steer * p.steerRate * steerScale * dt;
            }

            InBurnout = Grounded && flat && Speed < 1.5f && input.Throttle > 0.4f && input.FrontBrake > 0.4f;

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

            float torque;
            if (Pitch > 0f)
            {
                // ВІЛІ: газ піднімає, заднє гальмо опускає, гравітація тягне до точки балансу і далі назад.
                torque = Grounded
                    ? input.Throttle * drive * p.wheelieTorque * Mathf.Lerp(1f, p.wheelieTorqueAtTopSpeed, speed01)
                    : 0f;
                torque -= p.gravityTorque * Mathf.Cos((Pitch + 90f - p.balancePoint) * Mathf.Deg2Rad);
                torque -= input.RearBrake * p.brakePitchTorque;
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

            // Перетнули нуль — колесо стало на землю.
            if (before > 0f && Pitch <= 0f)
            {
                float impact = -PitchVelocity;
                Pitch = 0f;
                PitchVelocity = 0f;
                if (impact > 1f) Landed?.Invoke(TrickSide.Wheelie, impact);
            }
            else if (before < 0f && Pitch >= 0f)
            {
                float impact = PitchVelocity;
                Pitch = 0f;
                PitchVelocity = 0f;
                if (impact > 1f) Landed?.Invoke(TrickSide.Stoppie, impact);
            }

            if (Pitch >= p.CrashAngle) Crash();
            else if (Pitch <= -p.StoppieCrashAngle) Crash();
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

            ClutchIn = input.Clutch;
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

        void SimulateCrashed(float dt)
        {
            Speed = Mathf.MoveTowards(Speed, 0f, 9f * dt);
            // Байк перекидається назад і лягає на бік.
            if (crashedForward)
            {
                // Перекинувся через переднє колесо.
                if (Pitch > -100f)
                {
                    PitchVelocity = Mathf.Min(PitchVelocity, -60f) - 300f * dt;
                    Pitch = Mathf.Max(-100f, Pitch + PitchVelocity * dt);
                }
            }
            else if (Pitch < 100f)
            {
                PitchVelocity = Mathf.Max(PitchVelocity, 60f) + 300f * dt;
                Pitch = Mathf.Min(100f, Pitch + PitchVelocity * dt);
            }
        }

        bool CheckGrounded()
        {
            int n = Physics.RaycastNonAlloc(transform.position + Vector3.up * 0.3f, Vector3.down, hits, 0.45f,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].rigidbody != rb) return true;
            return false;
        }

        void OnCollisionEnter(Collision c)
        {
            if (State != BikeState.Riding) return;
            // Ігноруємо землю: удар має бути збоку.
            foreach (var contact in c.contacts)
            {
                if (Mathf.Abs(contact.normal.y) < 0.6f && c.relativeVelocity.magnitude > crashImpactSpeed)
                {
                    Crash();
                    return;
                }
            }
        }

        public void Crash()
        {
            if (State == BikeState.Crashed) return;
            State = BikeState.Crashed;
            InBurnout = false;
            crashedForward = Pitch < 0f;
            if (crashedForward ? PitchVelocity > 0f : PitchVelocity < 0f) PitchVelocity = 0f;
            EjectRider();
            Crashed?.Invoke();
        }

        void EjectRider()
        {
            if (rider == null) return;
            Vector3 vel = rb.linearVelocity;
            rider.SetParent(null, true);
            var rrb = rider.gameObject.AddComponent<Rigidbody>();
            rrb.mass = 70f;
            var col = rider.gameObject.AddComponent<CapsuleCollider>();
            col.height = 1.6f;
            col.radius = 0.25f;
            col.center = new Vector3(0f, 0.8f, 0f);
            // Назад через заднє колесо або вперед через кермо.
            Vector3 throwDir = crashedForward ? transform.forward * 3f : -transform.forward * 2f;
            rrb.linearVelocity = vel * 0.8f + Vector3.up * 2.5f + throwDir;
            rrb.angularVelocity = new Vector3(UnityEngine.Random.Range(-4f, 4f), 0f, UnityEngine.Random.Range(-4f, 4f));
        }

        public void Respawn()
        {
            State = BikeState.Riding;
            Pitch = 0f;
            PitchVelocity = 0f;
            Speed = 0f;
            Standing = profile.alwaysStanding;
            roll = 0f;
            yaw = spawnYaw;
            popCooldownLeft = 0f;
            Gear = 1;
            shiftCutLeft = 0f;
            input.ConsumePop();
            ReattachRider();

            rb.linearVelocity = Vector3.zero;
            rb.position = spawnPosition;
            rb.rotation = Quaternion.Euler(0f, spawnYaw, 0f);
            transform.SetPositionAndRotation(spawnPosition, Quaternion.Euler(0f, spawnYaw, 0f));
            Respawned?.Invoke();
        }

        /// <summary>Повертає вершника на байк після падіння.</summary>
        void ReattachRider()
        {
            if (rider == null || rider.parent == riderParent) return;
            var col = rider.GetComponent<CapsuleCollider>();
            if (col != null) Destroy(col);
            var rrb = rider.GetComponent<Rigidbody>();
            if (rrb != null) Destroy(rrb);
            rider.SetParent(riderParent, false);
            rider.localPosition = riderLocalPos;
            rider.localRotation = riderLocalRot;
        }

        public void SetSpawn(Vector3 position, float yawDegrees)
        {
            spawnPosition = position;
            spawnYaw = yawDegrees;
        }

        void UpdateVisuals(float dt)
        {
            if (pitchPivot != null)
            {
                // Вілі крутиться навколо задньої осі (там стоїть pitchPivot), стопі — навколо передньої:
                // зсуваємо опору так, щоб переднє колесо лишалося на місці.
                var rot = Quaternion.Euler(-Pitch, 0f, 0f);
                pitchPivot.localRotation = rot;
                Vector3 toFront = new Vector3(0f, 0f, profile.wheelbase);
                pitchPivot.localPosition = Pitch < 0f ? pitchPivotRestPos + toFront - rot * toFront : pitchPivotRestPos;
            }

            float targetRoll;
            if (State == BikeState.Crashed)
                targetRoll = 75f;
            else
            {
                // Крен у поворот: сильніший на швидкості, менший у вілі.
                float speed01 = Mathf.Clamp01(Speed / profile.MaxSpeed);
                targetRoll = -input.Steer * 30f * Mathf.Sqrt(speed01) * (InWheelie ? 0.5f : 1f);
            }
            roll = Mathf.Lerp(roll, targetRoll, 1f - Mathf.Exp(-6f * dt));
            if (rollPivot != null) rollPivot.localRotation = Quaternion.Euler(0f, 0f, roll);

            float spin = Speed / Mathf.Max(0.05f, profile.wheelRadius) * Mathf.Rad2Deg * dt;
            rearWheelAngle += InBurnout ? 1800f * dt : spin;
            if (burnoutSmoke != null)
            {
                var emission = burnoutSmoke.emission;
                emission.rateOverTime = InBurnout ? 70f * input.Throttle : 0f;
            }
            frontWheelAngle += Pitch > 1f ? spin * 0.97f : spin;
            if (rearWheel != null) rearWheel.localRotation = Quaternion.Euler(rearWheelAngle, 0f, 0f);
            if (frontWheel != null) frontWheel.localRotation = Quaternion.Euler(frontWheelAngle, 0f, 0f);

            if (riderBody != null && State == BikeState.Riding)
            {
                // Під час ривка вершник різко відкидається назад.
                popKick = Mathf.MoveTowards(popKick, 0f, 4f * dt);
                Vector3 target = riderBodyRestPos
                                 + new Vector3(0f, Standing && !profile.alwaysStanding ? 0.25f : 0f, -popKick * 0.25f);
                riderBody.localPosition = Vector3.Lerp(riderBody.localPosition, target, 1f - Mathf.Exp(-10f * dt));
            }
        }
    }
}
