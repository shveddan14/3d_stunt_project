using UnityEngine;

namespace Stunt
{
    /// <summary>Камера ззаду-збоку від байка. У вілі трохи віддаляється, щоб було видно кут.</summary>
    public class FollowCamera : MonoBehaviour
    {
        public WheelieBike bike;
        public Vector3 offset = new Vector3(1.4f, 1.9f, -5.2f);
        public Vector3 wheelieExtraOffset = new Vector3(0.8f, 0.4f, -1.6f);
        public float lookHeight = 1.0f;
        public float positionSharpness = 5f;
        public float yawSharpness = 3.5f;

        float yaw;
        float wheelieBlend;

        void Start()
        {
            if (bike != null) yaw = bike.transform.eulerAngles.y;
            Snap();
        }

        void LateUpdate()
        {
            if (bike == null) return;
            float dt = Time.deltaTime;

            float targetYaw = bike.transform.eulerAngles.y;
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-yawSharpness * dt));

            float target = bike.InWheelie ? Mathf.Clamp01(bike.Pitch / bike.profile.balancePoint) : 0f;
            wheelieBlend = Mathf.Lerp(wheelieBlend, target, 1f - Mathf.Exp(-2.5f * dt));

            Vector3 desired = DesiredPosition();
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-positionSharpness * dt));
            transform.rotation = Quaternion.LookRotation(LookPoint() - transform.position, Vector3.up);
        }

        Vector3 DesiredPosition()
        {
            Vector3 o = offset + wheelieExtraOffset * wheelieBlend;
            return bike.transform.position + Quaternion.Euler(0f, yaw, 0f) * o;
        }

        Vector3 LookPoint() =>
            bike.transform.position + Vector3.up * (lookHeight + 0.4f * wheelieBlend)
                                    + bike.transform.forward * 1.5f;

        public void Snap()
        {
            if (bike == null) return;
            transform.position = DesiredPosition();
            transform.rotation = Quaternion.LookRotation(LookPoint() - transform.position, Vector3.up);
        }
    }
}
