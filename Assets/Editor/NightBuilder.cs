using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>Час доби й погода: небо, світні лампи ліхтарів, матеріал дощу, об'єкт DayNight.</summary>
    public static partial class PrototypeSceneBuilder
    {
        /// <summary>Де в ліхтарях лампи (для справжнього нічного світла біля гравця).</summary>
        static readonly List<Vector3> nightLampPoints = new List<Vector3>();
        static Material lampGlowMat;

        /// <summary>Лампа ліхтаря: вдень біла, вночі світиться (емісію задає DayNight).</summary>
        static Material LampGlow()
        {
            if (lampGlowMat != null) return lampGlowMat;
            lampGlowMat = Mat("LampGlow", new Color(0.95f, 0.93f, 0.88f), 0.6f);
            lampGlowMat.EnableKeyword("_EMISSION");
            lampGlowMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            lampGlowMat.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.55f) * 0.05f);
            EditorUtility.SetDirty(lampGlowMat);
            return lampGlowMat;
        }

        static Material DynamicSkyMaterial()
        {
            string path = $"{MaterialsDir}/DynamicSky.mat";
            var shader = Shader.Find("Stunt/DynamicSky");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            var cur = RenderSettings.skybox;
            if (cur != null && cur != m && cur.HasProperty("_MainTex")) m.SetTexture("_MainTex", cur.GetTexture("_MainTex"));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Краплі дощу: напівпрозорі риски (частинки URP без текстури).</summary>
        static Material RainMaterial()
        {
            string path = $"{MaterialsDir}/RainDrop.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.8f, 0.85f, 0.9f, 0.55f));
            EditorUtility.SetDirty(m);
            return m;
        }

        static DayNight BuildDayNight(WheelieBike bike)
        {
            var go = new GameObject("DayNight");
            var dn = go.AddComponent<DayNight>();
            dn.sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindFirstObjectByType<Light>();
            dn.skyMaterial = DynamicSkyMaterial();
            dn.lampGlow = LampGlow();
            dn.rainMaterial = RainMaterial();
            dn.bike = bike;
            dn.lampPositions = nightLampPoints.ToArray();
            return dn;
        }
    }
}
