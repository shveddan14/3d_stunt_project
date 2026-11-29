using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Повторює текстуру поверхні (асфальт, плитка, трава) відповідно до розміру об'єкта:
    /// один повтор = tileSize метрів. Без цього текстура розтяглась би на всю площу.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public class SurfaceTiling : MonoBehaviour
    {
        public float tileSize = 6f;

        static MaterialPropertyBlock block;
        static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        void Apply()
        {
            var r = GetComponent<Renderer>();
            if (r == null || tileSize <= 0f) return;
            block ??= new MaterialPropertyBlock();
            Vector3 s = transform.lossyScale;
            // Зсув від світових координат — сусідні плити продовжують малюнок без шва.
            Vector3 p = transform.position;
            float ox = (p.x - s.x * 0.5f) / tileSize, oz = (p.z - s.z * 0.5f) / tileSize;
            r.GetPropertyBlock(block);
            block.SetVector(BaseMapSt, new Vector4(s.x / tileSize, s.z / tileSize, ox, oz));
            r.SetPropertyBlock(block);
        }
    }
}
