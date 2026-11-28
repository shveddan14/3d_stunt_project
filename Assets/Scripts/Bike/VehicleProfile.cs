using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Налаштування одного транспорту. Самокат і пітбайк пізніше — просто інші ассети цього типу.
    /// Кути в градусах, моменти в град/с².
    /// </summary>
    [CreateAssetMenu(menuName = "Stunt/Vehicle Profile", fileName = "VehicleProfile")]
    public class VehicleProfile : ScriptableObject
    {
        [Header("Назва")]
        public string displayName = "Електробайк";

        [Tooltip("Вершник завжди стоїть (самокат).")]
        public bool alwaysStanding;

        [Header("Трансмісія (пітбайк)")]
        [Tooltip("Є зчеплення і передачі. Кидок зчеплення на обертах вириває переднє колесо.")]
        public bool hasClutch;
        public int gears = 1;
        [Tooltip("Пауза тяги під час перемикання вгору, с.")]
        public float shiftCutTime = 0.25f;
        [Tooltip("Ривок від кидка зчеплення на повних обертах, град/с.")]
        public float clutchPopImpulse = 110f;

        [Header("Рух")]
        public float maxSpeedKmh = 80f;
        [Tooltip("Прискорення на повному газу з місця, м/с².")]
        public float maxAccel = 7.5f;
        public float rearBrakeDecel = 6f;
        public float frontBrakeDecel = 9f;
        [Tooltip("Сповільнення накатом (опір кочення + повітря), м/с².")]
        public float coastDecel = 0.6f;
        public float airDragK = 0.0025f;
        [Tooltip("Швидкість повороту на низькій швидкості, град/с.")]
        public float steerRate = 95f;
        [Tooltip("Наскільки поворот слабшає на максимальній швидкості (0..1).")]
        public float steerAtTopSpeed = 0.35f;
        [Tooltip("Множник повороту у вілі.")]
        public float wheelieSteerFactor = 0.7f;

        [Header("Вілі")]
        [Tooltip("Кут, на якому гравітація не тягне ні вперед, ні назад.")]
        public float balancePoint = 78f;
        [Tooltip("Наскільки сильно гравітація повертає переднє колесо вниз.")]
        public float gravityTorque = 260f;
        [Tooltip("Підйом від газу на малій швидкості. Працює лише коли переднє колесо вже в повітрі.")]
        public float wheelieTorque = 270f;
        [Tooltip("Частка підйому від газу, що лишається на максимальній швидкості.")]
        public float wheelieTorqueAtTopSpeed = 0.8f;
        [Tooltip("Ривок на Ctrl: швидкість, з якою вилітає переднє колесо, град/с (на повному газу).")]
        public float popImpulse = 90f;
        [Tooltip("Частка ривка без газу.")]
        public float popWithoutThrottle = 0.4f;
        [Tooltip("Пауза між ривками, с.")]
        public float popCooldown = 0.5f;
        [Tooltip("Як сильно заднє гальмо опускає переднє колесо.")]
        public float brakePitchTorque = 380f;
        public float pitchDamping = 3f;
        [Tooltip("На скільки градусів за точку балансу можна зайти до перекидання.")]
        public float crashMargin = 22f;
        [Tooltip("Швидкість падіння переднього колеса (град/с), вище якої приземлення жорстке.")]
        public float hardLandingSpeed = 140f;
        [Tooltip("З якого кута рахується вілі.")]
        public float minWheelieAngle = 6f;
        [Tooltip("Ширина зони «12 годин» навколо точки балансу (±).")]
        public float twelveOClockWindow = 6f;

        [Header("Стопі")]
        [Tooltip("Кут, на якому байк балансує на передньому колесі.")]
        public float stoppieBalancePoint = 55f;
        [Tooltip("Наскільки сильно вага повертає заднє колесо на землю.")]
        public float stoppieGravityTorque = 220f;
        [Tooltip("Наскільки сильно переднє гальмо задирає зад.")]
        public float stoppieTorque = 320f;
        [Tooltip("З якої швидкості (м/с) гальмо дає повну силу стопі.")]
        public float stoppieFullSpeed = 6f;
        [Tooltip("Сповільнення переднім гальмом, поки зад у повітрі, м/с².")]
        public float stoppieBrakeDecel = 6f;
        [Tooltip("Як швидко кермо розвертає зад навколо переднього колеса в стопі, град/с.")]
        public float stoppiePivotRate = 180f;
        [Tooltip("На скільки градусів за точку балансу стопі можна зайти до перекидання вперед.")]
        public float stoppieCrashMargin = 20f;
        [Tooltip("З якого кута рахується стопі.")]
        public float minStoppieAngle = 5f;

        [Header("Геометрія")]
        public float wheelRadius = 0.35f;
        public float wheelbase = 1.25f;

        public float MaxSpeed => maxSpeedKmh / 3.6f;
        public float CrashAngle => balancePoint + crashMargin;
        public float StoppieCrashAngle => stoppieBalancePoint + stoppieCrashMargin;
        /// <summary>Зелена зона на індикаторі.</summary>
        public float GreenZoneMin => balancePoint - 15f;
        public float GreenZoneMax => balancePoint + 4f;
    }
}
