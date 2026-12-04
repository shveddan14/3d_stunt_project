using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>Вершник пішки: людина в мотоекіпіровці (джерсі, штани, рукавиці, чоботи, шолом з окулярами).</summary>
    public static partial class PrototypeSceneBuilder
    {
        static OnFoot BuildWalker(WheelieBike bike, FollowCamera cam)
        {
            if (jacket == null) CreateMaterials();
            EnsureRealMaterials();

            var go = new GameObject("OnFoot");
            go.transform.position = bike.transform.position + Vector3.left * 2f;
            var model = new GameObject("Model").transform;
            model.SetParent(go.transform, false);

            var (legL, legR, armL, armR) = BuildPerson(model, jacket, pants, gloveMat, bikeDark, sneakerMat, false, false, Outfit.Hoodie, print: true);

            // Шолом мотокрос: оболонка, захист підборіддя, козирок, окуляри.
            Vector3 head = new Vector3(0f, 1.66f, 0.02f);
            var helmetGo = Part("Helmet", model, head);
            var kit = new MeshKit();
            var hr = Quaternion.identity;
            kit.Add(Geo.Ellipsoid(Vector3.zero, new Vector3(0.135f, 0.145f, 0.16f), 18, hr), helmet);
            kit.Add(Geo.Tube(new[] { new Vector3(-0.115f, -0.06f, 0.05f), new Vector3(-0.07f, -0.1f, 0.15f),
                new Vector3(0f, -0.11f, 0.19f), new Vector3(0.07f, -0.1f, 0.15f), new Vector3(0.115f, -0.06f, 0.05f) },
                new[] { 0.035f, 0.04f, 0.04f, 0.04f, 0.035f }, 10), helmet);
            var peak = new List<Vector2> { new Vector2(0.06f, 0.12f), new Vector2(0.26f, 0.1f), new Vector2(0.27f, 0.085f), new Vector2(0.07f, 0.095f) };
            kit.Add(Geo.Extrude(peak, 0.1f, 0.006f), Matrix4x4.identity, helmet);
            kit.Add(Geo.Ellipsoid(new Vector3(0f, 0.015f, 0.135f), new Vector3(0.085f, 0.035f, 0.025f), 12), goggleMat);
            kit.Attach(helmetGo, "WalkerHelmet");

            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.28f;
            cc.center = new Vector3(0f, 0.92f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            var foot = go.AddComponent<OnFoot>();
            foot.bike = bike;
            foot.followCam = cam;
            foot.model = model;
            foot.legL = legL;
            foot.legR = legR;
            foot.armL = armL;
            foot.armR = armR;
            model.gameObject.SetActive(false);
            return foot;
        }

        /// <summary>Додає пішого вершника у вже зібрану сцену (без повної перебудови світу).</summary>
        public static string AddWalkerToScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var old = GameObject.Find("OnFoot");
            if (old != null) Object.DestroyImmediate(old);
            var bike = Object.FindFirstObjectByType<WheelieBike>();
            var cam = Object.FindFirstObjectByType<FollowCamera>();
            if (bike == null || cam == null) return "no bike/camera";
            BuildWalker(bike, cam);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "walker added";
        }
    }
}
