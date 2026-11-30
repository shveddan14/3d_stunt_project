using UnityEngine;
using UnityEngine.InputSystem;

namespace Stunt
{
    /// <summary>
    /// Збирає керування з клавіатури та геймпада. Клавіатурні газ і обидва гальма наростають плавно,
    /// бо від різкого 0→1 вілі неможливо контролювати.
    /// </summary>
    public class BikeInput : MonoBehaviour
    {
        public float keyboardThrottleRise = 2.2f;
        public float keyboardThrottleFall = 5f;
        [Tooltip("Як швидко наростає переднє гальмо на Space (повне — за 1/значення секунд).")]
        public float keyboardFrontBrakeRise = 2.5f;
        public float keyboardFrontBrakeFall = 6f;
        [Tooltip("Як швидко наростає заднє гальмо на S: повне — за 1/значення секунд.")]
        public float keyboardRearBrakeRise = 3f;
        public float keyboardRearBrakeFall = 8f;

        /// <summary>0..1</summary>
        public float Throttle { get; private set; }
        /// <summary>0..1</summary>
        public float RearBrake { get; private set; }
        /// <summary>0..1</summary>
        public float FrontBrake { get; private set; }
        /// <summary>-1 вліво .. 1 вправо</summary>
        public float Steer { get; private set; }
        /// <summary>Ривок, щоб вирвати переднє колесо (Ctrl / X на геймпаді).</summary>
        public bool PopPressed { get; private set; }
        /// <summary>Зчеплення вижате (Shift / RB) — для пітбайка.</summary>
        public bool Clutch { get; private set; }
        /// <summary>Вибір транспорту клавішами 1/2/3 (-1 — нічого не натиснуто).</summary>
        public int VehicleSelectPressed { get; private set; } = -1;
        public bool StandPressed { get; private set; }
        public bool RespawnPressed { get; private set; }
        /// <summary>T — перейти до наступної точки старту (парковка / місто).</summary>
        public bool TeleportPressed { get; private set; }

        float kbThrottle;
        float kbFrontBrake;
        float kbRearBrake;

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            float dt = Time.deltaTime;

            float throttle = 0f, rear = 0f, front = 0f, steer = 0f;
            bool stand = false, respawn = false, pop = false, clutch = false;
            int select = -1;

            if (kb != null)
            {
                bool w = kb.wKey.isPressed;
                kbThrottle = Mathf.MoveTowards(kbThrottle, w ? 1f : 0f,
                    (w ? keyboardThrottleRise : keyboardThrottleFall) * dt);
                throttle = kbThrottle;

                bool s = kb.sKey.isPressed;
                kbRearBrake = Mathf.MoveTowards(kbRearBrake, s ? 1f : 0f,
                    (s ? keyboardRearBrakeRise : keyboardRearBrakeFall) * dt);
                rear = kbRearBrake;
                bool space = kb.spaceKey.isPressed;
                kbFrontBrake = Mathf.MoveTowards(kbFrontBrake, space ? 1f : 0f,
                    (space ? keyboardFrontBrakeRise : keyboardFrontBrakeFall) * dt);
                front = kbFrontBrake;
                steer += (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);

                pop |= kb.leftCtrlKey.wasPressedThisFrame || kb.rightCtrlKey.wasPressedThisFrame;
                clutch |= kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                // 1–7 — транспорт у порядку гаража (самокати → пітбайки → електробайки).
                var digits = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key };
                for (int d = 0; d < digits.Length && d < Progress.VehicleOrder.Length; d++)
                    if (digits[d].wasPressedThisFrame) select = Progress.VehicleOrder[d];
                stand |= kb.eKey.wasPressedThisFrame;
                respawn |= kb.rKey.wasPressedThisFrame;
                if (kb.tKey.wasPressedThisFrame) TeleportPressed = true;
            }

            if (pad != null)
            {
                throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
                rear = Mathf.Max(rear, pad.leftTrigger.ReadValue());
                front = Mathf.Max(front, pad.buttonSouth.ReadValue());
                float sx = pad.leftStick.ReadValue().x;
                if (Mathf.Abs(sx) > Mathf.Abs(steer)) steer = sx;
                pop |= pad.buttonWest.wasPressedThisFrame;
                clutch |= pad.rightShoulder.isPressed;
                stand |= pad.buttonNorth.wasPressedThisFrame;
                respawn |= pad.selectButton.wasPressedThisFrame;
            }

            Throttle = throttle;
            RearBrake = rear;
            FrontBrake = front;
            Steer = Mathf.Clamp(steer, -1f, 1f);
            // Кнопки «натиснуто в цьому кадрі» накопичуємо, поки їх не забере FixedUpdate.
            PopPressed |= pop;
            Clutch = clutch;
            if (select >= 0) VehicleSelectPressed = select;
            StandPressed |= stand;
            RespawnPressed |= respawn;
        }

        public bool ConsumeTeleport()
        {
            bool v = TeleportPressed;
            TeleportPressed = false;
            return v;
        }

        public int ConsumeVehicleSelect()
        {
            int v = VehicleSelectPressed;
            VehicleSelectPressed = -1;
            return v;
        }

        public bool ConsumePop()
        {
            bool v = PopPressed;
            PopPressed = false;
            return v;
        }

        public bool ConsumeStand()
        {
            bool v = StandPressed;
            StandPressed = false;
            return v;
        }

        public bool ConsumeRespawn()
        {
            bool v = RespawnPressed;
            RespawnPressed = false;
            return v;
        }
    }
}
