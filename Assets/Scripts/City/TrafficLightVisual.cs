using UnityEngine;

namespace Stunt
{
    /// <summary>Один світлофор: для машин, що під'їжджають до перехрестя (i, j) з напрямком dir.</summary>
    public class TrafficLightVisual : MonoBehaviour
    {
        public int i, j, dir;
        public Renderer red, yellow, green;

        /// <summary>Що зараз показано (щоб не міняти матеріали щокадру).</summary>
        public Signal Shown { get; set; } = (Signal)(-1);
    }
}
