using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Вершник пішки. Після падіння (F) встає там, де впав, і може ходити й бігати по карті.
    /// Біля байка F — підняти його й сісти. Також можна злізти з байка, коли стоїш (F).
    ///
    /// Керування пішки: W/S — вперед/назад, A/D — поворот, Shift — біг, Space — стрибок.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class OnFoot : MonoBehaviour
    {
        public static OnFoot Instance { get; private set; }

        public WheelieBike bike;
        public FollowCamera followCam;
        [Header("Тіло (задає генератор)")]
        public Transform model, legL, legR, armL, armR;

        public float walkSpeed = 2.2f;
        public float runSpeed = 6f;
        public float turnSpeed = 170f;
        public float jumpSpeed = 4.6f;
        [Tooltip("Як близько треба підійти до байка, щоб сісти.")]
        public float mountDistance = 2.4f;
        [Tooltip("Скільки секунд лежиш після падіння, перш ніж можна встати.")]
        public float getUpDelay = 1.2f;

        /// <summary>Зараз гравець ходить пішки (не на байку).</summary>
        public bool Active { get; private set; }
        /// <summary>Байк поруч — можна сісти.</summary>
        public bool NearBike => Active && BikeDistance() <= mountDistance;
        /// <summary>Після падіння вже можна встати.</summary>
        public bool CanGetUp => bike != null && bike.State == BikeState.Crashed && !Active && Time.time - crashTime >= getUpDelay;
        /// <summary>Можна злізти з байка: стоїть на місці.</summary>
        public bool CanDismount => bike != null && !Active && bike.State == BikeState.Riding && !bike.Parked && bike.SpeedKmh < 4f;
        public float Yaw => yaw;

        CharacterController cc;
        float yaw, vy, phase, moveSpeed;
        float crashTime = -99f;
        float busy;          // анімація підйому / посадки
        bool mounting;

        void Awake()
        {
            Instance = this;
            cc = GetComponent<CharacterController>();
            SetVisible(false);
        }

        void OnEnable()
        {
            if (bike == null) return;
            bike.Crashed += OnCrashed;
            bike.Respawned += OnRespawned;
        }

        void OnDisable()
        {
            if (bike == null) return;
            bike.Crashed -= OnCrashed;
            bike.Respawned -= OnRespawned;
        }

        void OnCrashed() => crashTime = Time.time;

        /// <summary>Респавн, перемикання транспорту чи посадка — пішохода більше немає.</summary>
        void OnRespawned()
        {
            if (!Active) return;
            Active = false;
            busy = 0f;
            mounting = false;
            SetVisible(false);
            if (followCam != null) followCam.walker = null;
        }

        void SetVisible(bool on)
        {
            if (model != null) model.gameObject.SetActive(on);
            cc.enabled = on;
        }

        float BikeDistance()
        {
            Vector3 d = bike.BikeCenter - transform.position;
            d.y *= 0.5f;
            return d.magnitude;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (bike == null || MainMenu.IsOpen || MapHUD.BigOpen || PlayerBus.Driving != null) return;
            bool f = (kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);

            if (!Active)
            {
                if (f && CanGetUp) GetUp();
                else if (f && CanDismount) Dismount();
                return;
            }

            float dt = Time.deltaTime;
            if (busy > 0f)
            {
                busy -= dt;
                Animate(dt, 0f, mounting ? 1f - Mathf.Clamp01(busy / 0.5f) : 0f);
                if (busy <= 0f && mounting) FinishMount();
                return;
            }

            if (f && NearBike)
            {
                StartMount();
                return;
            }

            // Хода: W/S — вперед/назад, A/D — поворот, Shift — біг.
            float fwdIn = 0f, turnIn = 0f;
            bool run = false, jump = false;
            if (kb != null)
            {
                fwdIn += (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                turnIn += (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                run |= kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jump |= kb.spaceKey.wasPressedThisFrame;
            }
            if (pad != null)
            {
                var st = pad.leftStick.ReadValue();
                if (Mathf.Abs(st.y) > Mathf.Abs(fwdIn)) fwdIn = st.y;
                if (Mathf.Abs(st.x) > Mathf.Abs(turnIn)) turnIn = st.x;
                run |= pad.rightTrigger.ReadValue() > 0.5f;
                jump |= pad.buttonSouth.wasPressedThisFrame;
            }
            fwdIn = Mathf.Clamp(fwdIn, -1f, 1f);
            turnIn = Mathf.Clamp(turnIn, -1f, 1f);

            yaw = Mathf.Repeat(yaw + turnIn * turnSpeed * dt * (run ? 0.8f : 1f), 360f);
            float target = fwdIn * (fwdIn > 0f ? (run ? runSpeed : walkSpeed) : walkSpeed * 0.7f);
            moveSpeed = Mathf.MoveTowards(moveSpeed, target, 14f * dt);

            if (cc.isGrounded)
            {
                vy = -2f;
                if (jump) vy = jumpSpeed;
            }
            else vy -= 9.81f * dt;

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 move = transform.forward * moveSpeed + Vector3.up * vy;
            cc.Move(move * dt);

            // Провалився під землю чи далеко впав — повертаємось до байка.
            if (transform.position.y < -30f) bike.Respawn();

            Animate(dt, Mathf.Abs(moveSpeed), 0f);
        }

        /// <summary>Сів за кермо тролейбуса: пішохода не видно, камера — за тролейбусом.</summary>
        public void EnterVehicle()
        {
            Active = false;
            busy = 0f;
            mounting = false;
            moveSpeed = 0f;
            SetVisible(false);
            if (followCam != null) followCam.walker = null;
        }

        /// <summary>Вийшов з тролейбуса: стоїть біля дверей водія.</summary>
        public void ExitVehicle(Vector3 p, float facing) => Place(p, facing);

        /// <summary>Встати після падіння там, де лежить вершник.</summary>
        void GetUp()
        {
            Vector3 p = bike.TakeRiderOff(true);
            Place(p, FacingTo(p, bike.BikeCenter));
        }

        /// <summary>Злізти з байка, що стоїть: стаємо поруч зліва.</summary>
        void Dismount()
        {
            bike.Park();
            Vector3 side = Quaternion.Euler(0f, bike.Heading, 0f) * Vector3.left;
            Vector3 p = bike.TakeRiderOff(false) + side * 0.9f;
            Place(p, bike.Heading);
        }

        void Place(Vector3 p, float facing)
        {
            // Ставимо на землю під точкою.
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.attachedRigidbody != bike.Body)
                p.y = hit.point.y;
            yaw = facing;
            transform.SetPositionAndRotation(p + Vector3.up * 0.02f, Quaternion.Euler(0f, yaw, 0f));
            Physics.SyncTransforms();
            Active = true;
            moveSpeed = 0f;
            vy = 0f;
            SetVisible(true);
            ApplyCosmetics();
            Animate(0f, 0f, 0f);
            if (followCam != null) followCam.walker = this;
        }

        Material jacketCopy, helmetCopy;

        /// <summary>Куртка й шолом того ж кольору, що вибрано в гаражі.</summary>
        void ApplyCosmetics()
        {
            if (model == null) return;
            if (jacketCopy == null)
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        if (mats[i].name == "RiderJacket") mats[i] = jacketCopy ??= new Material(mats[i]);
                        else if (mats[i].name == "Helmet") mats[i] = helmetCopy ??= new Material(mats[i]);
                    }
                    r.sharedMaterials = mats;
                }
            if (jacketCopy != null) jacketCopy.SetColor("_BaseColor", Progress.Jackets[Progress.Jacket].color);
            if (helmetCopy != null) helmetCopy.SetColor("_BaseColor", Progress.Helmets[Progress.Helmet].color);
        }

        static float FacingTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude < 0.01f ? 0f : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        void StartMount()
        {
            mounting = true;
            busy = 0.5f;
            moveSpeed = 0f;
            yaw = FacingTo(transform.position, bike.BikeCenter);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void FinishMount()
        {
            mounting = false;
            // Байк підводиться там, де лежить, і дивиться туди, куди дивився (або куди дивиться гравець).
            bike.Mount(yaw);
        }

        /// <summary>Анімація: ноги й руки гойдаються від швидкості; bend — нахил уперед (піднімає байк).</summary>
        void Animate(float dt, float speed, float bend)
        {
            phase += dt * (4f + speed * 1.6f);
            float amp = Mathf.Clamp01(speed / 2f) * (speed > walkSpeed + 0.5f ? 42f : 28f);
            float s = Mathf.Sin(phase) * amp;
            if (!cc.isGrounded && Active && busy <= 0f) s = 25f; // у стрибку — ноги підібрані
            if (legL != null) legL.localRotation = Quaternion.Euler(s, 0f, 0f);
            if (legR != null) legR.localRotation = Quaternion.Euler(cc.isGrounded || busy > 0f ? -s : -10f, 0f, 0f);
            if (armL != null) armL.localRotation = Quaternion.Euler(-s * 0.8f - bend * 70f, 0f, 0f);
            if (armR != null) armR.localRotation = Quaternion.Euler(s * 0.8f - bend * 70f, 0f, 0f);
            if (model != null) model.localRotation = Quaternion.Euler(bend * 35f, 0f, 0f);
        }
    }
}
