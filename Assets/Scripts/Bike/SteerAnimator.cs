using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Поворот керма разом з вилкою і переднім колесом. Кут залежить від керування і швидкості:
    /// на місці й повільно кермо крутиться сильно, на швидкості — ледь-ледь (байк повертає нахилом).
    /// Руки вершника тягнуться за ручками керма.
    /// </summary>
    public class SteerAnimator : MonoBehaviour
    {
        [Tooltip("Деталь, що повертається: вилка, кермо, переднє колесо.")]
        public Transform steer;
        [Tooltip("Вісь рульової колонки в просторі батька steer.")]
        public Vector3 axis = Vector3.up;
        [Tooltip("Найбільший кут повороту керма на місці, градусів.")]
        public float maxAngle = 34f;
        [Tooltip("Кут на високій швидкості, градусів.")]
        public float highSpeedAngle = 5f;
        [Tooltip("Швидкість (м/с), з якої кермо вже майже не крутиться.")]
        public float fastSpeed = 12f;

        /// <summary>Поточний кут керма, градусів (плюс — праворуч).</summary>
        public float Angle { get; private set; }

        WheelieBike bike;
        Quaternion steerRest;
        Transform armL, armR, body;
        Quaternion armLRest, armRRest;
        Vector3 gripL, gripR; // точки рук на ручках, у просторі steer
        Vector3 wristL, wristR; // кисті в просторі тулуба (у спокої)

        void Awake()
        {
            bike = GetComponentInParent<WheelieBike>();
            if (steer != null) steerRest = steer.localRotation;
            var v = GetComponent<VehicleVisual>();
            body = v != null ? v.riderBody : null;
            if (body != null)
            {
                armL = body.Find("Arm_L");
                armR = body.Find("Arm_R");
            }
            SetupArms();
        }

        void SetupArms()
        {
            if (steer == null || body == null || armL == null || armR == null) { armL = armR = null; return; }
            var cur = steer.localRotation;
            steer.localRotation = steerRest;
            armLRest = armL.localRotation;
            armRRest = armR.localRotation;
            wristL = WristInBody(armL);
            wristR = WristInBody(armR);
            gripL = steer.InverseTransformPoint(body.TransformPoint(wristL));
            gripR = steer.InverseTransformPoint(body.TransformPoint(wristR));
            steer.localRotation = cur;
        }

        /// <summary>Найдальша від плеча точка сітки руки — кисть.</summary>
        Vector3 WristInBody(Transform arm)
        {
            var mf = arm.GetComponent<MeshFilter>();
            Vector3 best = Vector3.zero;
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
            {
                float bd = -1f;
                foreach (var p in mf.sharedMesh.vertices)
                    if (p.sqrMagnitude > bd) { bd = p.sqrMagnitude; best = p; }
            }
            else best = new Vector3(0f, -0.3f, 0.55f);
            return body.InverseTransformPoint(arm.TransformPoint(best));
        }

        void LateUpdate()
        {
            if (steer == null) return;
            float target = 0f;
            bool riding = bike != null && bike.State == BikeState.Riding && !bike.RiderAway;
            if (riding && bike.input != null)
            {
                float k = Mathf.Clamp01(Mathf.Abs(bike.Speed) / fastSpeed);
                target = bike.input.Steer * Mathf.Lerp(maxAngle, highSpeedAngle, k * (2f - k));
            }
            Angle = Mathf.Lerp(Angle, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
            steer.localRotation = Quaternion.AngleAxis(Angle, axis) * steerRest;

            if (!riding) return;
            Reach(armL, armLRest, wristL, gripL);
            Reach(armR, armRRest, wristR, gripR);
        }

        /// <summary>Повернути руку в плечі так, щоб кисть дістала ручку керма.</summary>
        void Reach(Transform arm, Quaternion rest, Vector3 wristRest, Vector3 grip)
        {
            if (arm == null || arm.parent != body) return; // рука в регдолі
            Vector3 sh = arm.localPosition;
            Vector3 from = wristRest - sh;
            Vector3 to = body.InverseTransformPoint(steer.TransformPoint(grip)) - sh;
            if (from.sqrMagnitude < 1e-4f || to.sqrMagnitude < 1e-4f) return;
            arm.localRotation = Quaternion.FromToRotation(from, to) * rest;
        }
    }
}
