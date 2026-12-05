using UnityEngine;

namespace Stunt
{
    /// <summary>Камера ззаду-збоку від байка. У вілі трохи віддаляється, щоб було видно кут.</summary>
    public class FollowCamera : MonoBehaviour
    {
        public WheelieBike bike;
        [Tooltip("Коли гравець ходить пішки — камера слідкує за ним (задає OnFoot).")]
        public OnFoot walker;
        public Vector3 walkerOffset = new Vector3(0.5f, 1.9f, -4.2f);
        [Tooltip("Коли гравець за кермом тролейбуса — камера за ним (задає PlayerBus).")]
        public Transform vehicle;
        public Vector3 vehicleOffset = new Vector3(0f, 5.2f, -15.5f);
        public Vector3 offset = new Vector3(1.4f, 1.9f, -5.2f);
        public Vector3 wheelieExtraOffset = new Vector3(0.8f, 0.4f, -1.6f);
        public float lookHeight = 1.0f;
        public float positionSharpness = 5f;
        public float yawSharpness = 3.5f;
        [Tooltip("Сила трусу камери від ударів підвіски і приземлень.")]
        public float shakeStrength = 0.12f;

        float yaw;
        float wheelieBlend;
        float shake;

        void OnEnable()
        {
            if (bike != null) bike.Bumped += OnBumped;
        }

        void OnDisable()
        {
            if (bike != null) bike.Bumped -= OnBumped;
        }

        void OnBumped(float strength) => shake = Mathf.Max(shake, strength);

        void Start()
        {
            if (bike != null) yaw = bike.Heading;
            Snap();
        }

        void LateUpdate()
        {
            if (bike == null) return;
            float dt = Time.deltaTime;

            // Курс, а не поворот тіла: під час падіння байк кувиркається, а камера — ні.
            float targetYaw = InVehicle ? VehicleYaw : OnFootNow ? walker.Yaw : bike.Heading;
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-yawSharpness * dt));

            float target = !OnFootNow && !InVehicle && bike.InWheelie ? Mathf.Clamp01(bike.Pitch / bike.profile.balancePoint) : 0f;
            wheelieBlend = Mathf.Lerp(wheelieBlend, target, 1f - Mathf.Exp(-2.5f * dt));

            Vector3 desired = DesiredPosition();
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-positionSharpness * dt));
            transform.rotation = Quaternion.LookRotation(LookPoint() - transform.position, Vector3.up);

            // Трус: швидко згасає.
            if (shake > 0.001f)
            {
                float t = Time.time * 40f;
                transform.position += transform.up * (Mathf.PerlinNoise(t, 0f) - 0.5f) * shake * shakeStrength * 2f
                                      + transform.right * (Mathf.PerlinNoise(0f, t) - 0.5f) * shake * shakeStrength;
                shake = Mathf.MoveTowards(shake, 0f, 3f * dt);
            }
        }

        bool OnFootNow => walker != null && walker.Active;
        bool InVehicle => vehicle != null;
        float VehicleYaw
        {
            get
            {
                Vector3 f = vehicle.forward;
                return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            }
        }

        Vector3 DesiredPosition()
        {
            if (InVehicle) return vehicle.position + Quaternion.Euler(0f, yaw, 0f) * vehicleOffset;
            if (OnFootNow) return walker.transform.position + Quaternion.Euler(0f, yaw, 0f) * walkerOffset;
            Vector3 o = offset + wheelieExtraOffset * wheelieBlend;
            return bike.transform.position + Quaternion.Euler(0f, yaw, 0f) * o;
        }

        Vector3 LookPoint()
        {
            if (InVehicle)
                return vehicle.position + Vector3.up * 2.2f + Quaternion.Euler(0f, VehicleYaw, 0f) * Vector3.forward * 6f;
            if (OnFootNow)
                return walker.transform.position + Vector3.up * 1.4f + Quaternion.Euler(0f, walker.Yaw, 0f) * Vector3.forward * 1.5f;
            return bike.transform.position + Vector3.up * (lookHeight + 0.4f * wheelieBlend)
                                           + Quaternion.Euler(0f, bike.Heading, 0f) * Vector3.forward * 1.5f;
        }

        public void Snap()
        {
            if (bike == null) return;
            transform.position = DesiredPosition();
            transform.rotation = Quaternion.LookRotation(LookPoint() - transform.position, Vector3.up);
        }
    }
}
