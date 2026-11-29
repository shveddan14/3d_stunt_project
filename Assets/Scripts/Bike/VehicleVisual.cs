using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Модель одного транспорту (самокат, пітбайк, електробайк) з посиланнями на частини,
    /// які анімує WheelieBike. Лежить під PitchPivot; активна лише модель вибраного транспорту.
    /// </summary>
    public class VehicleVisual : MonoBehaviour
    {
        public Transform rearWheel;
        public Transform frontWheel;
        public Transform rider;
        [Tooltip("Тулуб вершника: зсувається, коли він встає або робить ривок.")]
        public Transform riderBody;
        public ParticleSystem burnoutSmoke;
        [Tooltip("Масштаб моделі (пітбайк — зменшена рама електробайка). Для ходу коліс підвіски.")]
        public float modelScale = 1f;
    }
}
