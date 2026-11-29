using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Розтягує текстуру вікон по фасаду відповідно до розміру будинку: одне вікно ≈ 3.5 × 3.5 м.
    /// Без цього на кубі будь-якого розміру було б одне величезне вікно.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public class BuildingFacade : MonoBehaviour
    {
        public float bayWidth = 3.5f;
        public float floorHeight = 3.5f;

        static MaterialPropertyBlock block;
        static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        void Apply()
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            block ??= new MaterialPropertyBlock();
            Vector3 s = transform.lossyScale;
            float across = Mathf.Max(1f, Mathf.Round(Mathf.Max(s.x, s.z) / bayWidth));
            float floors = Mathf.Max(1f, Mathf.Round(s.y / floorHeight));
            r.GetPropertyBlock(block);
            block.SetVector(BaseMapSt, new Vector4(across, floors, 0f, 0f));
            r.SetPropertyBlock(block);
        }
    }
}
