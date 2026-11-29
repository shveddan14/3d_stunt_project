using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Збирає сцену першого прототипу: порожня парковка, байк із простих форм, камера і HUD.
    /// Меню: Stunt → Build Parking Prototype. Можна запускати повторно — сцена перезбирається.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/Parking.unity";
        const string MaterialsDir = "Assets/Materials";
        const string VehiclesDir = "Assets/Vehicles";
        static Material asphalt, lineWhite, lineYellow, curb, grass, metal, bikeBody, bikeDark, tire, jacket, pants, helmet,
            pitBody, scooterBody, cone;

        [MenuItem("Stunt/Build Parking Prototype")]
        public static void Build()
        {
            EnsureFolder("Assets/Scenes");
            EnsureFolder(MaterialsDir);
            EnsureFolder(VehiclesDir);
            CreateMaterials();
            // Реалістичні ассети Poly Haven (CC0): матеріали моделей і префаби — один раз.
            if (PolyHavenSetup.Prefab("Bench") == null)
            {
                PolyHavenSetup.SetupModels();
                PolyHavenSetup.BuildPrefabs();
            }
            asphalt = PolyHavenSetup.Surface("asphalt_02", 0.9f);
            var scooter = LoadOrCreateProfile("Scooter", SetupScooter);
            var pitBike = LoadOrCreateProfile("PitBike", SetupPitBike);
            var electro = LoadOrCreateProfile("ElectroBike", p => p.displayName = "Електробайк");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            SetupRenderQuality();
            SetupSkyAndSun();
            BuildParkingLot();
            var traffic = BuildCity();
            var bike = BuildBike(scooter, pitBike, electro, new Vector3(-50f, 0f, 0f), 90f);
            traffic.bike = bike;
            var spawns = bike.gameObject.AddComponent<SpawnSelector>();
            spawns.bike = bike;
            spawns.points = new[]
            {
                new SpawnSelector.SpawnPoint { name = "Парковка", position = new Vector3(-50f, 0f, 0f), yaw = 90f },
                // Права смуга вулиці, що веде на північ між перехрестями (1,0) і (1,1).
                new SpawnSelector.SpawnPoint
                {
                    name = "Місто",
                    position = traffic.Node(1, 0) + new Vector3(traffic.laneOffset, 0f, traffic.roadWidth * 0.5f + 12f),
                    yaw = 0f,
                },
            };
            var cam = SetupCamera(bike);
            BuildHud(bike);
            var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
            menu.bike = bike;
            menu.spawns = spawns;
            menu.followCam = cam;

            SetupPostProcessing(cam.GetComponent<Camera>());

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Stunt] Сцену парковки зібрано: " + ScenePath);
        }

        /// <summary>Для запуску з командного рядка (-executeMethod).</summary>
        public static void BuildFromCommandLine() => Build();

        // ---------------------------------------------------------------- Матеріали

        static void CreateMaterials()
        {
            asphalt = Mat("Asphalt", new Color(0.17f, 0.17f, 0.18f), 0.25f);
            lineWhite = Mat("LineWhite", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            lineYellow = Mat("LineYellow", new Color(0.95f, 0.75f, 0.1f), 0.3f);
            curb = Mat("Curb", new Color(0.62f, 0.62f, 0.6f), 0.1f);
            grass = Mat("Grass", new Color(0.24f, 0.4f, 0.18f), 0.05f);
            metal = Mat("Metal", new Color(0.45f, 0.47f, 0.5f), 0.6f, 0.8f);
            bikeBody = Mat("BikeBody", new Color(0.95f, 0.45f, 0.08f), 0.65f);
            bikeDark = Mat("BikeDark", new Color(0.08f, 0.08f, 0.09f), 0.4f, 0.3f);
            tire = Mat("Tire", new Color(0.04f, 0.04f, 0.04f), 0.15f);
            jacket = Mat("RiderJacket", new Color(0.12f, 0.3f, 0.75f), 0.3f);
            pants = Mat("RiderPants", new Color(0.15f, 0.15f, 0.17f), 0.2f);
            helmet = Mat("Helmet", new Color(0.95f, 0.95f, 0.95f), 0.85f);
            pitBody = Mat("PitBikeBody", new Color(0.85f, 0.1f, 0.12f), 0.7f);
            scooterBody = Mat("ScooterBody", new Color(0.1f, 0.65f, 0.62f), 0.6f);
            cone = Mat("Cone", new Color(1f, 0.38f, 0.05f), 0.4f);
        }

        static Material Mat(string name, Color color, float smoothness, float metallic = 0f)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.color = color;
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Бере існуючий профіль (щоб не затерти ручні налаштування) або створює новий.</summary>
        static VehicleProfile LoadOrCreateProfile(string name, System.Action<VehicleProfile> setup)
        {
            string path = $"{VehiclesDir}/{name}.asset";
            var p = AssetDatabase.LoadAssetAtPath<VehicleProfile>(path);
            if (p != null) return p;
            p = ScriptableObject.CreateInstance<VehicleProfile>();
            setup(p);
            AssetDatabase.CreateAsset(p, path);
            return p;
        }

        /// <summary>Самокат: легко вирвати колесо ривком тіла, але вузька капризна зона балансу. Їдуть стоячи.</summary>
        static void SetupScooter(VehicleProfile p)
        {
            p.displayName = "Електросамокат";
            p.alwaysStanding = true;
            p.motorPitch = 1.6f;
            p.engineVolume = 0.45f;
            p.maxSpeedKmh = 45f;
            p.maxAccel = 4.5f;
            p.rearBrakeDecel = 5f;
            p.frontBrakeDecel = 7f;
            p.steerRate = 120f;
            p.maxLean = 32f;
            p.wheelieMaxLean = 25f;
            p.leanRate = 140f;
            p.springSag = 0.03f;
            p.suspensionTravel = 0.06f;
            p.groundClearance = 0.12f;
            p.bumpKick = 14f;
            p.balancePoint = 70f;
            p.gravityTorque = 290f;
            p.wheelieTorque = 285f;
            p.wheelieTorqueAtTopSpeed = 0.75f;
            p.popImpulse = 150f;
            p.popWithoutThrottle = 0.8f;
            p.popCooldown = 0.4f;
            p.brakePitchTorque = 420f;
            p.pitchDamping = 4.5f;
            p.crashMargin = 20f;
            p.hardLandingSpeed = 160f;
            p.twelveOClockWindow = 4f;
            p.stoppieBalancePoint = 45f;
            p.stoppieGravityTorque = 300f;
            p.stoppieTorque = 350f;
            p.stoppieFullSpeed = 4f;
            p.stoppieBrakeDecel = 5f;
            p.stoppiePivotRate = 220f;
            p.stoppieCrashMargin = 15f;
            p.minStoppieAngle = 4f;
            p.wheelRadius = 0.12f;
            p.wheelbase = 0.9f;
        }

        /// <summary>Пітбайк: автоматична коробка на 4 передачі, вілі ривком на Ctrl, середня зона балансу.</summary>
        static void SetupPitBike(VehicleProfile p)
        {
            p.displayName = "Пітбайк";
            p.engineKind = EngineKind.Petrol;
            p.engineVolume = 0.75f;
            p.hasClutch = true;
            p.clutchControl = false; // автоматична коробка: колесо — ривком на Ctrl
            p.gears = 4;
            p.shiftCutTime = 0.12f;
            p.clutchPopImpulse = 110f;
            p.maxSpeedKmh = 70f;
            p.maxAccel = 6.5f;
            p.rearBrakeDecel = 6f;
            p.frontBrakeDecel = 9f;
            p.steerRate = 100f;
            p.balancePoint = 75f;
            p.gravityTorque = 215f;
            p.wheelieTorque = 255f;
            p.wheelieTorqueAtTopSpeed = 0.9f;
            p.popImpulse = 100f;
            p.brakePitchTorque = 380f;
            p.pitchDamping = 5f;
            p.crashMargin = 26f;
            p.wheelRadius = 0.322f;
            p.wheelbase = 1.15f;
        }

        // ---------------------------------------------------------------- Оточення

        static void SetupLight()
        {
            var light = Object.FindFirstObjectByType<Light>();
            if (light == null) return;
            light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            light.shadows = LightShadows.Soft;
            light.intensity = 1.6f;
            light.color = new Color(1f, 0.96f, 0.9f);
        }

        static void BuildParkingLot()
        {
            var root = new GameObject("ParkingLot").transform;

            const float sizeX = 140f, sizeZ = 100f;

            var ground = Cube("Asphalt", root, new Vector3(0f, -0.5f, 0f), new Vector3(sizeX, 1f, sizeZ), asphalt, true);
            ground.isStatic = true;
            Tile(ground, 3.5f);
            var lawn = Cube("Grass", root, new Vector3(0f, -0.52f, 150f), new Vector3(1000f, 1f, 1000f), grass, true);
            lawn.isStatic = true;
            Tile(lawn, 5f);

            // Бетонні блоки біля східного краю — перешкоди для трюків.
            var barrier = PolyHavenSetup.Prefab("RoadBarrier");
            if (barrier != null)
                for (int k = 0; k < 5; k++)
                    PlaceProp(barrier, root, new Vector3(66.5f, 0f, -6.4f + k * 1.6f), 90f);

            // Бордюри по периметру.
            float h = 0.16f, t = 0.35f;
            Cube("Curb_N", root, new Vector3(0f, h / 2, sizeZ / 2 + t / 2), new Vector3(sizeX + 2 * t, h, t), curb, true);
            Cube("Curb_S", root, new Vector3(0f, h / 2, -sizeZ / 2 - t / 2), new Vector3(sizeX + 2 * t, h, t), curb, true);
            Cube("Curb_E", root, new Vector3(sizeX / 2 + t / 2, h / 2, 0f), new Vector3(t, h, sizeZ), curb, true);
            Cube("Curb_W", root, new Vector3(-sizeX / 2 - t / 2, h / 2, 0f), new Vector3(t, h, sizeZ), curb, true);

            // Два ряди паркомісць уздовж північного і південного країв.
            var lines = new GameObject("Markings").transform;
            lines.SetParent(root, false);
            for (int side = -1; side <= 1; side += 2)
            {
                float zEdge = side * (sizeZ / 2 - 2.5f - 1f);
                for (float x = -60f; x <= 60.01f; x += 2.7f)
                    Line(lines, new Vector3(x, 0f, zEdge), new Vector3(0.12f, 5f), lineWhite);
                Line(lines, new Vector3(0f, 0f, zEdge - side * 2.5f), new Vector3(120f, 0.12f), lineWhite);
                // Острівець з бордюром між рядами й проїздом.
                Cube($"Island_{side}", root, new Vector3(0f, h / 2, side * (sizeZ / 2 - 12f)),
                    new Vector3(80f, h, 1.2f), curb, true);
            }

            // Пунктир по центру проїзду — зручна лінія для прямого вілі.
            for (float x = -64f; x <= 64f; x += 6f)
                Line(lines, new Vector3(x, 0f, 0f), new Vector3(3f, 0.15f), lineYellow);

            // Коло для «кола у вілі».
            const float r = 12f;
            Vector3 c = new Vector3(42f, 0f, 22f);
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f;
                var pos = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                var line = Line(lines, pos, new Vector3(0.15f, 0.9f), lineWhite);
                line.transform.rotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)));
            }

            // Стартовий квадрат.
            Line(lines, new Vector3(-50f, 0f, -1.5f), new Vector3(3f, 0.15f), lineWhite);
            Line(lines, new Vector3(-50f, 0f, 1.5f), new Vector3(3f, 0.15f), lineWhite);
            Line(lines, new Vector3(-51.5f, 0f, 0f), new Vector3(0.15f, 3f), lineWhite);

            // Лежачі поліцейські поперек центрального проїзду: колеса підстрибують, на швидкості підкидає перед.
            var bumps = new GameObject("SpeedBumps").transform;
            bumps.SetParent(root, false);
            foreach (float x in new[] { -32f, -14f, 4f, 20f })
            {
                // Циліндр, що лежить поперек і майже весь утоплений в асфальт: над землею 8 см.
                var bump = Primitive(PrimitiveType.Cylinder, "SpeedBump", bumps, new Vector3(x, -0.17f, 0f),
                    new Vector3(0.5f, 3.5f, 0.5f), lineYellow, true, Quaternion.Euler(90f, 0f, 0f));
                bump.isStatic = true;
            }

            // Слалом із конусів: їх можна збити, байк від цього не падає.
            var cones = new GameObject("Cones").transform;
            cones.SetParent(root, false);
            for (float x = -30f; x <= 30.01f; x += 5f)
                BuildCone(cones, new Vector3(x, 0f, -22f));

            // Ліхтарі для масштабу.
            var lamps = new GameObject("Lamps").transform;
            lamps.SetParent(root, false);
            for (float x = -60f; x <= 60.01f; x += 30f)
            {
                foreach (float z in new[] { -sizeZ / 2 + 1.2f, sizeZ / 2 - 1.2f })
                {
                    var pole = Primitive(PrimitiveType.Cylinder, "LampPole", lamps,
                        new Vector3(x, 3f, z), new Vector3(0.18f, 3f, 0.18f), metal, true);
                    pole.isStatic = true;
                    Cube("LampHead", pole.transform.parent, new Vector3(x, 6.05f, z - Mathf.Sign(z) * 0.6f),
                        new Vector3(0.35f, 0.15f, 1.4f), metal, false);
                }
            }
        }

        /// <summary>Дорожній конус: легке фізичне тіло (3 кг).</summary>
        static void BuildCone(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Cone");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            Cube("Base", go.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.4f, 0.04f, 0.4f), cone, false);
            Primitive(PrimitiveType.Cylinder, "Body", go.transform, new Vector3(0f, 0.36f, 0f),
                new Vector3(0.2f, 0.32f, 0.2f), cone, false);
            Primitive(PrimitiveType.Cylinder, "Stripe", go.transform, new Vector3(0f, 0.42f, 0f),
                new Vector3(0.205f, 0.06f, 0.205f), lineWhite, false);
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = 0.13f;
            capsule.height = 0.72f;
            capsule.center = new Vector3(0f, 0.36f, 0f);
            var baseBox = go.AddComponent<BoxCollider>();
            baseBox.size = new Vector3(0.4f, 0.04f, 0.4f);
            baseBox.center = new Vector3(0f, 0.02f, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        static GameObject Line(Transform parent, Vector3 pos, Vector2 sizeXZ, Material m) =>
            Cube("Line", parent, new Vector3(pos.x, 0.005f, pos.z), new Vector3(sizeXZ.x, 0.01f, sizeXZ.y), m, false);

        // ---------------------------------------------------------------- Байк

        static WheelieBike BuildBike(VehicleProfile scooter, VehicleProfile pitBike, VehicleProfile electro,
            Vector3 position, float yaw)
        {
            var root = new GameObject("Bike");
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 110f;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;

            // Розмір коробки WheelieBike підлаштує під вибраний транспорт.
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(0.45f, 0.9f, electro.wheelbase + 2f * electro.wheelRadius);
            col.center = new Vector3(0f, 0.45f, 0f);
            var slick = new PhysicsMaterial("BikeSlick")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            string slickPath = MaterialsDir + "/BikeSlick.physicMaterial";
            AssetDatabase.DeleteAsset(slickPath);
            AssetDatabase.CreateAsset(slick, slickPath);
            col.sharedMaterial = slick;

            var input = root.AddComponent<BikeInput>();
            var bike = root.AddComponent<WheelieBike>();
            bike.input = input;

            var rollPivot = Empty("RollPivot", root.transform, Vector3.zero);
            var pitchPivot = Empty("PitchPivot", rollPivot,
                new Vector3(0f, electro.wheelRadius, -electro.wheelbase * 0.5f));

            bike.rollPivot = rollPivot;
            bike.pitchPivot = pitchPivot;
            bike.vehicles = new[]
            {
                new VehicleSlot { profile = scooter, visual = BuildScooterModel(pitchPivot, scooter) },
                new VehicleSlot { profile = pitBike, visual = BuildMotoModel("PitBikeModel", pitchPivot, pitBike, pitBody, true) },
                new VehicleSlot { profile = electro, visual = BuildMotoModel("ElectroBikeModel", pitchPivot, electro, bikeBody, false) },
            };
            bike.startVehicle = 2;
            bike.profile = electro;

            var scoring = root.AddComponent<WheelieScoring>();
            scoring.bike = bike;
            root.AddComponent<EngineAudio>();
            root.AddComponent<BikeCosmetics>();
            return bike;
        }

        /// <summary>Корінь моделі: стоїть так, щоб задня вісь збігалась з PitchPivot.</summary>
        static VehicleVisual ModelRoot(string name, Transform pitchPivot, VehicleProfile p)
        {
            var t = Empty(name, pitchPivot, new Vector3(0f, -p.wheelRadius, p.wheelbase * 0.5f));
            return t.gameObject.AddComponent<VehicleVisual>();
        }

        /// <summary>
        /// Мотоцикл (електробайк або пітбайк). Деталі задані в розмірах електробайка, а пітбайк —
        /// та сама рама, зменшена до своїх коліс і бази.
        /// </summary>
        static VehicleVisual BuildMotoModel(string name, Transform pitchPivot, VehicleProfile p, Material bodyMat, bool petrol)
        {
            var visual = ModelRoot(name, pitchPivot, p);
            const float R = 0.35f, half = 0.625f; // розміри електробайка
            float k = p.wheelbase / (2f * half);
            var model = Empty("Scaled", visual.transform, Vector3.zero);
            model.localScale = Vector3.one * k;
            visual.modelScale = k;

            var rearWheel = Wheel("RearWheel", model, new Vector3(0f, R, -half), R);
            var frontWheel = Wheel("FrontWheel", model, new Vector3(0f, R, half), R);

            if (petrol)
            {
                // Двигун, вихлопна труба і бак.
                Cube("Engine", model, new Vector3(0f, 0.6f, 0.02f), new Vector3(0.26f, 0.3f, 0.4f), metal, false);
                Cube("Cylinder", model, new Vector3(0f, 0.8f, 0.18f), new Vector3(0.2f, 0.18f, 0.2f), metal, false,
                    Quaternion.Euler(-25f, 0f, 0f));
                Bar("Exhaust", model, new Vector3(0.12f, 0.62f, 0.15f), new Vector3(0.16f, 0.78f, -0.62f), 0.07f, metal);
                Cube("Tank", model, new Vector3(0f, 0.95f, 0.12f), new Vector3(0.32f, 0.2f, 0.5f), bodyMat, false,
                    Quaternion.Euler(-8f, 0f, 0f));
            }
            else
            {
                Cube("Battery", model, new Vector3(0f, 0.68f, 0.02f), new Vector3(0.26f, 0.34f, 0.62f), bikeDark, false);
                Cube("Tank", model, new Vector3(0f, 0.9f, 0.12f), new Vector3(0.3f, 0.16f, 0.62f), bodyMat, false,
                    Quaternion.Euler(-8f, 0f, 0f));
            }
            Cube("Seat", model, new Vector3(0f, 0.95f, -0.32f), new Vector3(0.24f, 0.08f, 0.68f), bikeDark, false);
            Cube("RearFender", model, new Vector3(0f, 0.86f, -0.72f), new Vector3(0.2f, 0.05f, 0.45f), bodyMat, false,
                Quaternion.Euler(12f, 0f, 0f));
            Cube("SideCover_L", model, new Vector3(-0.14f, 0.78f, -0.28f), new Vector3(0.03f, 0.2f, 0.4f), bodyMat, false);
            Cube("SideCover_R", model, new Vector3(0.14f, 0.78f, -0.28f), new Vector3(0.03f, 0.2f, 0.4f), bodyMat, false);
            Bar("Swingarm_L", model, new Vector3(-0.09f, R, -half), new Vector3(-0.09f, 0.55f, -0.05f), 0.06f, metal);
            Bar("Swingarm_R", model, new Vector3(0.09f, R, -half), new Vector3(0.09f, 0.55f, -0.05f), 0.06f, metal);
            Bar("Shock", model, new Vector3(0f, 0.5f, -0.3f), new Vector3(0f, 0.88f, -0.12f), 0.05f, lineYellow);

            Vector3 forkTop = new Vector3(0f, 1.08f, half - 0.2f);
            Bar("Fork_L", model, new Vector3(-0.09f, R, half), forkTop + new Vector3(-0.09f, 0f, 0f), 0.05f, metal);
            Bar("Fork_R", model, new Vector3(0.09f, R, half), forkTop + new Vector3(0.09f, 0f, 0f), 0.05f, metal);
            Cube("Handlebar", model, forkTop + new Vector3(0f, 0.04f, -0.02f), new Vector3(0.72f, 0.035f, 0.035f), bikeDark, false);
            Cube("FrontFender", model, new Vector3(0f, R + 0.42f, half + 0.02f), new Vector3(0.16f, 0.04f, 0.42f), bodyMat, false,
                Quaternion.Euler(-10f, 0f, 0f));
            Cube("Headlight", model, forkTop + new Vector3(0f, -0.14f, 0.07f), new Vector3(0.2f, 0.16f, 0.06f), lineWhite, false);

            // Вершник сидить.
            var rider = Empty("Rider", model, Vector3.zero);
            var body = Empty("RiderBody", rider, Vector3.zero);
            Limb("Thigh_L", body, new Vector3(-0.15f, 1.0f, -0.25f), new Vector3(-0.17f, 0.85f, 0.15f), 0.15f, pants);
            Limb("Thigh_R", body, new Vector3(0.15f, 1.0f, -0.25f), new Vector3(0.17f, 0.85f, 0.15f), 0.15f, pants);
            Limb("Shin_L", body, new Vector3(-0.17f, 0.85f, 0.15f), new Vector3(-0.18f, 0.42f, -0.02f), 0.13f, pants);
            Limb("Shin_R", body, new Vector3(0.17f, 0.85f, 0.15f), new Vector3(0.18f, 0.42f, -0.02f), 0.13f, pants);
            Primitive(PrimitiveType.Capsule, "Torso", body, new Vector3(0f, 1.3f, -0.17f), new Vector3(0.42f, 0.32f, 0.26f), jacket, false,
                Quaternion.Euler(22f, 0f, 0f));
            Vector3 shoulder = new Vector3(0.21f, 1.52f, -0.06f);
            Vector3 grip = forkTop + new Vector3(0.3f, 0.04f, -0.02f);
            Limb("Arm_L", body, Mirror(shoulder), Mirror(grip), 0.1f, jacket);
            Limb("Arm_R", body, shoulder, grip, 0.1f, jacket);
            Primitive(PrimitiveType.Sphere, "Helmet", body, new Vector3(0f, 1.78f, -0.02f), Vector3.one * 0.3f, helmet, false);
            Cube("Visor", body, new Vector3(0f, 1.77f, 0.12f), new Vector3(0.22f, 0.09f, 0.04f), bikeDark, false);

            visual.rearWheel = rearWheel;
            visual.frontWheel = frontWheel;
            visual.rider = rider;
            visual.riderBody = body;
            visual.burnoutSmoke = BuildSmoke(model, new Vector3(0f, 0.15f, -half - 0.15f));
            return visual;
        }

        /// <summary>Електросамокат: дека, кермова стійка, маленькі колеса, вершник стоїть.</summary>
        static VehicleVisual BuildScooterModel(Transform pitchPivot, VehicleProfile p)
        {
            var visual = ModelRoot("ScooterModel", pitchPivot, p);
            var model = visual.transform;
            float R = p.wheelRadius, half = p.wheelbase * 0.5f;

            var rearWheel = Wheel("RearWheel", model, new Vector3(0f, R, -half), R);
            var frontWheel = Wheel("FrontWheel", model, new Vector3(0f, R, half), R);

            Cube("Deck", model, new Vector3(0f, R + 0.05f, -0.02f), new Vector3(0.17f, 0.05f, 0.66f), scooterBody, false);
            Cube("DeckGrip", model, new Vector3(0f, R + 0.08f, -0.04f), new Vector3(0.15f, 0.01f, 0.52f), bikeDark, false);
            Cube("RearFender", model, new Vector3(0f, 2f * R + 0.02f, -half), new Vector3(0.1f, 0.03f, 0.26f), scooterBody, false);
            Bar("Neck", model, new Vector3(0f, R + 0.05f, 0.3f), new Vector3(0f, R, half), 0.06f, metal);
            Vector3 barTop = new Vector3(0f, 1.05f, half - 0.08f);
            Bar("Stem", model, new Vector3(0f, R, half), barTop, 0.05f, scooterBody);
            Cube("Handlebar", model, barTop, new Vector3(0.55f, 0.035f, 0.035f), bikeDark, false);
            Cube("Display", model, barTop + new Vector3(0f, 0.02f, -0.03f), new Vector3(0.08f, 0.02f, 0.06f), lineWhite, false);

            // Вершник стоїть на деці.
            var rider = Empty("Rider", model, Vector3.zero);
            var body = Empty("RiderBody", rider, Vector3.zero);
            float deck = R + 0.08f;
            Limb("Leg_L", body, new Vector3(-0.09f, deck, -0.15f), new Vector3(-0.11f, 0.98f, -0.12f), 0.14f, pants);
            Limb("Leg_R", body, new Vector3(0.09f, deck, 0.05f), new Vector3(0.11f, 0.98f, -0.08f), 0.14f, pants);
            Primitive(PrimitiveType.Capsule, "Torso", body, new Vector3(0f, 1.27f, -0.06f), new Vector3(0.42f, 0.32f, 0.26f), jacket, false,
                Quaternion.Euler(12f, 0f, 0f));
            Vector3 shoulder = new Vector3(0.21f, 1.5f, 0.0f);
            Vector3 grip = barTop + new Vector3(0.24f, 0f, 0f);
            Limb("Arm_L", body, Mirror(shoulder), Mirror(grip), 0.1f, jacket);
            Limb("Arm_R", body, shoulder, grip, 0.1f, jacket);
            Primitive(PrimitiveType.Sphere, "Helmet", body, new Vector3(0f, 1.75f, 0.04f), Vector3.one * 0.3f, helmet, false);
            Cube("Visor", body, new Vector3(0f, 1.74f, 0.18f), new Vector3(0.22f, 0.09f, 0.04f), bikeDark, false);

            visual.rearWheel = rearWheel;
            visual.frontWheel = frontWheel;
            visual.rider = rider;
            visual.riderBody = body;
            visual.burnoutSmoke = BuildSmoke(model, new Vector3(0f, 0.06f, -half - 0.1f));
            return visual;
        }

        /// <summary>Дим з-під заднього колеса. Емісію вмикає WheelieBike під час бернауту.</summary>
        static ParticleSystem BuildSmoke(Transform parent, Vector3 localPos)
        {
            var go = new GameObject("BurnoutSmoke");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-60f, 180f, 0f); // вгору і назад

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.85f, 0.85f, 0.85f, 0.55f);
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 25f;
            shape.radius = 0.12f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.75f, 0.75f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.1f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SmokeMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Play();
            return ps;
        }

        static Material SmokeMaterial()
        {
            string path = $"{MaterialsDir}/Smoke.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            var tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (tex != null) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
            m.SetColor("_BaseColor", Color.white);
            // Прозорий режим URP: альфа-змішування без запису глибини.
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        static Transform Wheel(string name, Transform parent, Vector3 axle, float radius)
        {
            var w = Empty(name, parent, axle);
            Primitive(PrimitiveType.Cylinder, "Tire", w, Vector3.zero,
                new Vector3(radius * 2f, 0.06f, radius * 2f), tire, false, Quaternion.Euler(0f, 0f, 90f));
            Primitive(PrimitiveType.Cylinder, "Rim", w, Vector3.zero,
                new Vector3(radius * 1.35f, 0.065f, radius * 1.35f), metal, false, Quaternion.Euler(0f, 0f, 90f));
            Cube("Spoke", w, Vector3.zero, new Vector3(0.14f, radius * 1.3f, 0.05f), bikeDark, false);
            Cube("Spoke2", w, Vector3.zero, new Vector3(0.14f, 0.05f, radius * 1.3f), bikeDark, false);
            return w;
        }

        // ---------------------------------------------------------------- Камера і HUD

        static FollowCamera SetupCamera(WheelieBike bike)
        {
            var camGo = GameObject.Find("Main Camera");
            if (camGo == null)
            {
                camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            var cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.farClipPlane = 1200f;
            var follow = camGo.GetComponent<FollowCamera>();
            if (follow == null) follow = camGo.AddComponent<FollowCamera>();
            follow.bike = bike;
            follow.Snap();
            return follow;
        }

        static void BuildHud(WheelieBike bike)
        {
            var go = new GameObject("HUD");
            var hud = go.AddComponent<StuntHUD>();
            hud.bike = bike;
            hud.scoring = bike.GetComponent<WheelieScoring>();
        }

        // ---------------------------------------------------------------- Хелпери

        static Transform Empty(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static GameObject Cube(string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool collider,
            Quaternion? rot = null) =>
            Primitive(PrimitiveType.Cube, name, parent, localPos, scale, m, collider, rot);

        static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale,
            Material m, bool collider, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Брусок між двома точками (у локальних координатах батька).</summary>
        static GameObject Bar(string name, Transform parent, Vector3 from, Vector3 to, float thickness, Material m)
        {
            Vector3 d = to - from;
            return Cube(name, parent, (from + to) * 0.5f, new Vector3(thickness, thickness, d.magnitude), m, false,
                Quaternion.LookRotation(d.normalized, Vector3.up));
        }

        /// <summary>Округла кінцівка (капсула) між двома точками — для вершника.</summary>
        static GameObject Limb(string name, Transform parent, Vector3 from, Vector3 to, float thickness, Material m)
        {
            Vector3 d = to - from;
            return Primitive(PrimitiveType.Capsule, name, parent, (from + to) * 0.5f,
                new Vector3(thickness, (d.magnitude + thickness * 0.7f) * 0.5f, thickness), m, false,
                Quaternion.FromToRotation(Vector3.up, d.normalized));
        }

        /// <summary>Поставити префаб (зберігаючи зв'язок з ним) у світову точку з поворотом.</summary>
        static GameObject PlaceProp(GameObject prefab, Transform parent, Vector3 pos, float yaw, float scale = 1f)
        {
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
