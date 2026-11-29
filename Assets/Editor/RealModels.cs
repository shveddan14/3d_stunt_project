using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Детальні моделі, побудовані кодом із гладких форм (Geo): вершник в мотоекіпіровці, електробайк,
    /// пітбайк, електросамокат, пішоходи й дерева. Частини тіла вершника мають ті самі імена, що й раніше
    /// (Torso, Helmet, Visor, Arm_*, Thigh_*, Shin_*, Leg_*), — регдол працює з ними так само.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        static Material frameMetal, chrome, rubber, seatMat, lensMat, batteryMat, engineMat, springMat, gloveMat, bootMat,
            guardMat, goggleMat, leafMat, barkMat;

        static void EnsureRealMaterials()
        {
            frameMetal = Mat("FrameAlu", new Color(0.62f, 0.64f, 0.66f), 0.7f, 0.9f);
            chrome = Mat("Chrome", new Color(0.85f, 0.86f, 0.88f), 0.92f, 1f);
            rubber = Mat("Rubber", new Color(0.035f, 0.035f, 0.035f), 0.22f);
            seatMat = Mat("SeatLeather", new Color(0.05f, 0.05f, 0.055f), 0.35f);
            lensMat = Mat("HeadlightLens", new Color(1f, 0.98f, 0.92f), 0.95f);
            lensMat.EnableKeyword("_EMISSION");
            lensMat.SetColor("_EmissionColor", new Color(1f, 0.95f, 0.85f) * 1.5f);
            batteryMat = Mat("BatteryCase", new Color(0.12f, 0.12f, 0.13f), 0.45f, 0.3f);
            engineMat = Mat("EngineAlu", new Color(0.55f, 0.56f, 0.58f), 0.55f, 0.85f);
            springMat = Mat("ShockSpring", new Color(0.85f, 0.15f, 0.08f), 0.6f, 0.3f);
            gloveMat = Mat("Gloves", new Color(0.08f, 0.08f, 0.09f), 0.3f);
            bootMat = Mat("Boots", new Color(0.1f, 0.1f, 0.11f), 0.45f);
            guardMat = Mat("KneeGuard", new Color(0.15f, 0.15f, 0.16f), 0.55f);
            goggleMat = Mat("GoggleLens", new Color(0.05f, 0.08f, 0.12f), 0.95f, 0.6f);
            barkMat = Mat("Bark", new Color(0.3f, 0.23f, 0.17f), 0.1f);
            leafMat = LeafMaterial();
            foreach (var m in new[] { frameMetal, chrome, rubber, seatMat, lensMat, batteryMat, engineMat, springMat, gloveMat, bootMat, guardMat, goggleMat })
                EditorUtility.SetDirty(m);
        }

        static GameObject Part(string name, Transform parent, Vector3 origin)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = origin;
            return go;
        }

        static Vector3 MX(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        // ================================================================ Вершник

        /// <summary>Поза вершника: ключові точки тіла в координатах моделі.</summary>
        struct RiderPose
        {
            public Vector3 pelvis, waist, chest, neck, head;
            public Vector3 hip, knee, ankle, toe;     // ліва сторона (права — дзеркально, якщо не задано)
            public Vector3 hipR, kneeR, ankleR, toeR;
            public Vector3 shoulder, elbow, wrist;    // ліва
            public bool standingLegs;                 // Leg_* цілою ногою (самокат), інакше Thigh_* + Shin_*
        }

        static void BuildRider(Transform body, RiderPose p)
        {
            // Тулуб: джерсі, таз у штанах.
            var torso = Part("Torso", body, p.pelvis);
            var kit = new MeshKit();
            var o = Geo.Offset(p.pelvis);
            kit.Add(Geo.Tube(new[] { p.pelvis + Vector3.up * 0.02f, p.waist, p.chest, p.neck - (p.neck - p.chest).normalized * 0.06f },
                new[] { 0.15f, 0.13f, 0.155f, 0.13f }, 16, true, 1.3f, 0.78f, Vector3.forward), o, jacket);
            kit.Add(Geo.Tube(new[] { p.neck - (p.neck - p.chest).normalized * 0.08f, p.neck + (p.head - p.neck) * 0.4f },
                new[] { 0.06f, 0.055f }, 10, true), o, jacket);
            kit.Add(Geo.Ellipsoid(p.pelvis, new Vector3(0.17f, 0.11f, 0.14f), 14), o, pants);
            kit.Attach(torso, "RiderTorso");

            // Шолом (мотокрос): оболонка, захист підборіддя, козирок.
            var helmetGo = Part("Helmet", body, p.head);
            kit = new MeshKit();
            Vector3 f = (p.head - p.neck).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(Vector3.forward, f).normalized;
            var hr = Quaternion.LookRotation(fwd, f);
            kit.Add(Geo.Ellipsoid(Vector3.zero, new Vector3(0.135f, 0.145f, 0.16f), 18, hr), helmet);
            kit.Add(Geo.Tube(new[] { hr * new Vector3(-0.115f, -0.06f, 0.05f), hr * new Vector3(-0.07f, -0.1f, 0.15f),
                hr * new Vector3(0f, -0.11f, 0.19f), hr * new Vector3(0.07f, -0.1f, 0.15f), hr * new Vector3(0.115f, -0.06f, 0.05f) },
                new[] { 0.035f, 0.04f, 0.04f, 0.04f, 0.035f }, 10), helmet);
            var peak = new List<Vector2> { new Vector2(0.06f, 0.12f), new Vector2(0.26f, 0.1f), new Vector2(0.27f, 0.085f), new Vector2(0.07f, 0.095f) };
            kit.Add(Geo.Extrude(peak, 0.1f, 0.006f), Matrix4x4.Rotate(hr), helmet);
            kit.Add(Geo.Ellipsoid(hr * new Vector3(0f, -0.035f, 0.07f), new Vector3(0.1f, 0.06f, 0.1f), 12), Matrix4x4.identity, bikeDark); // підшолом'я
            kit.Attach(helmetGo, "Helmet");

            // Окуляри (Visor): лінза і ремінець.
            Vector3 gogglePos = p.head + hr * new Vector3(0f, 0.015f, 0.135f);
            var visor = Part("Visor", body, gogglePos);
            kit = new MeshKit();
            kit.Add(Geo.Ellipsoid(Vector3.zero, new Vector3(0.085f, 0.035f, 0.025f), 12, hr), goggleMat);
            kit.Add(Geo.Tube(new[] { hr * new Vector3(-0.085f, 0f, -0.005f), hr * new Vector3(-0.13f, 0f, -0.12f) }, new[] { 0.012f, 0.012f }, 6), bikeDark);
            kit.Add(Geo.Tube(new[] { hr * new Vector3(0.085f, 0f, -0.005f), hr * new Vector3(0.13f, 0f, -0.12f) }, new[] { 0.012f, 0.012f }, 6), bikeDark);
            kit.Attach(visor, "Goggles");

            // Руки: рукав джерсі, рукавиця.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 sh = side < 0 ? p.shoulder : MX(p.shoulder), el = side < 0 ? p.elbow : MX(p.elbow), wr = side < 0 ? p.wrist : MX(p.wrist);
                var arm = Part(side < 0 ? "Arm_L" : "Arm_R", body, sh);
                kit = new MeshKit();
                o = Geo.Offset(sh);
                kit.Add(Geo.Tube(new[] { sh, el, wr }, new[] { 0.056f, 0.046f, 0.037f }, 12, true, 1f, 1f, Vector3.up), o, jacket);
                Vector3 hd = (wr - el).normalized;
                kit.Add(Geo.Ellipsoid(wr + hd * 0.045f, new Vector3(0.042f, 0.036f, 0.065f), 10, Quaternion.LookRotation(hd)), o, gloveMat);
                kit.Attach(arm, "Arm");
            }

            // Ноги.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 Hp(Vector3 l, Vector3 r) => side < 0 ? l : (r != Vector3.zero ? r : MX(l));
                Vector3 hip = Hp(p.hip, p.hipR), knee = Hp(p.knee, p.kneeR), ankle = Hp(p.ankle, p.ankleR), toe = Hp(p.toe, p.toeR);
                string s = side < 0 ? "_L" : "_R";
                if (p.standingLegs)
                {
                    var leg = Part("Leg" + s, body, hip);
                    kit = new MeshKit();
                    o = Geo.Offset(hip);
                    AddThigh(kit, o, hip, knee);
                    AddShin(kit, o, knee, ankle, toe);
                    kit.Attach(leg, "Leg");
                }
                else
                {
                    var thigh = Part("Thigh" + s, body, hip);
                    kit = new MeshKit();
                    AddThigh(kit, Geo.Offset(hip), hip, knee);
                    kit.Attach(thigh, "Thigh");
                    var shin = Part("Shin" + s, body, knee);
                    kit = new MeshKit();
                    AddShin(kit, Geo.Offset(knee), knee, ankle, toe);
                    kit.Attach(shin, "Shin");
                }
            }
        }

        static void AddThigh(MeshKit kit, Matrix4x4 o, Vector3 hip, Vector3 knee)
        {
            kit.Add(Geo.Tube(new[] { hip, Vector3.Lerp(hip, knee, 0.5f), knee }, new[] { 0.088f, 0.075f, 0.06f }, 12), o, pants);
            Vector3 d = (knee - hip).normalized;
            Vector3 front = Vector3.ProjectOnPlane(Vector3.forward + Vector3.up * 0.3f, d).normalized;
            kit.Add(Geo.Ellipsoid(knee + front * 0.045f, new Vector3(0.055f, 0.07f, 0.035f), 10, Quaternion.LookRotation(front, -d)), o, guardMat);
        }

        static void AddShin(MeshKit kit, Matrix4x4 o, Vector3 knee, Vector3 ankle, Vector3 toe)
        {
            kit.Add(Geo.Tube(new[] { knee, Vector3.Lerp(knee, ankle, 0.5f) }, new[] { 0.058f, 0.052f }, 12), o, pants);
            // Високий мотоботинок і ступня.
            kit.Add(Geo.Tube(new[] { Vector3.Lerp(knee, ankle, 0.35f), ankle }, new[] { 0.064f, 0.058f }, 12), o, bootMat);
            Vector3 fd = (toe - ankle);
            kit.Add(Geo.Ellipsoid(ankle + fd * 0.45f + Vector3.down * 0.015f, new Vector3(0.055f, 0.045f, fd.magnitude * 0.75f + 0.04f), 12,
                Quaternion.LookRotation(fd.normalized)), o, bootMat);
            kit.Add(Geo.Ellipsoid(ankle + fd * 0.45f + Vector3.down * 0.055f, new Vector3(0.056f, 0.012f, fd.magnitude * 0.8f + 0.045f), 10,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(fd, Vector3.up).normalized)), o, rubber);
        }

        // ================================================================ Колеса

        /// <summary>Мотоколесо: шина з протектором, обід, спиці, маточина, гальмівний диск.</summary>
        static Transform MotoWheel(string name, Transform parent, Vector3 axle, float R, int spokes = 28)
        {
            var w = Part(name, parent, axle);
            var kit = new MeshKit();
            float tireMinor = R * 0.17f;
            kit.Add(Geo.Torus(Vector3.zero, R - tireMinor, tireMinor, 36, 12, 0.85f), rubber);
            // Шашки протектора.
            for (int k = 0; k < 40; k++)
            {
                float a = k / 40f * Mathf.PI * 2f;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                kit.Add(Geo.Ellipsoid(d * (R - 0.012f) + Vector3.right * ((k % 2) * 0.03f - 0.015f), new Vector3(0.018f, 0.01f, 0.014f), 6,
                    Quaternion.LookRotation(Vector3.Cross(Vector3.right, d), d)), rubber);
            }
            float rimR = R - tireMinor * 2f + 0.005f;
            kit.Add(Geo.Torus(Vector3.zero, rimR, 0.012f, 36, 6, 1.6f), bikeDark);
            kit.Add(Geo.Cylinder(new Vector3(-0.065f, 0f, 0f), new Vector3(0.065f, 0f, 0f), 0.035f, 14), engineMat);
            for (int k = 0; k < spokes; k++)
            {
                float a = k / (float)spokes * Mathf.PI * 2f, side = k % 2 == 0 ? -1f : 1f;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                Vector3 d2 = new Vector3(0f, Mathf.Cos(a + 0.35f * side), Mathf.Sin(a + 0.35f * side));
                kit.Add(Geo.Cylinder(new Vector3(side * 0.045f, 0f, 0f) + d2 * 0.03f, d * (rimR - 0.008f) + Vector3.right * side * 0.006f, 0.0028f, 4), chrome);
            }
            // Гальмівний диск з лівого боку.
            kit.Add(Geo.Cylinder(new Vector3(-0.072f, 0f, 0f), new Vector3(-0.076f, 0f, 0f), R * 0.33f, 24), chrome);
            kit.Attach(w, name);
            return w.transform;
        }

        static Transform ScooterWheel(string name, Transform parent, Vector3 axle, float R)
        {
            var w = Part(name, parent, axle);
            var kit = new MeshKit();
            float tm = R * 0.3f;
            kit.Add(Geo.Torus(Vector3.zero, R - tm, tm, 28, 10, 0.9f), rubber);
            kit.Add(Geo.Cylinder(new Vector3(-0.025f, 0f, 0f), new Vector3(0.025f, 0f, 0f), R - tm * 1.4f, 20), batteryMat);
            kit.Add(Geo.Cylinder(new Vector3(-0.035f, 0f, 0f), new Vector3(0.035f, 0f, 0f), 0.02f, 10), chrome);
            kit.Attach(w, name);
            return w.transform;
        }

        // ================================================================ Мотоцикли

        /// <summary>Електробайк або пітбайк. Розміри — для електробайка; пітбайк — та сама модель у масштабі.</summary>
        static VehicleVisual BuildMotoModel(string name, Transform pitchPivot, VehicleProfile p, Material bodyMat, bool petrol)
        {
            var visual = ModelRoot(name, pitchPivot, p);
            const float R = 0.35f, half = 0.625f;
            float k = p.wheelbase / (2f * half);
            var model = Empty("Scaled", visual.transform, Vector3.zero);
            model.localScale = Vector3.one * k;
            visual.modelScale = k;

            var rearWheel = MotoWheel("RearWheel", model, new Vector3(0f, R, -half), R);
            var frontWheel = MotoWheel("FrontWheel", model, new Vector3(0f, R, half), R);

            var kit = new MeshKit();
            Vector3 headTop = new Vector3(0f, 1.06f, 0.27f), headBot = new Vector3(0f, 0.88f, 0.33f);
            // Рама: рульова колонка, дві балки, підрамник, нижня труба.
            kit.Add(Geo.Cylinder(headBot, headTop, 0.036f, 14), frameMetal);
            foreach (int s in new[] { -1, 1 })
            {
                kit.Add(Geo.Tube(new[] { new Vector3(s * 0.05f, 0.97f, 0.29f), new Vector3(s * 0.1f, 0.88f, 0.08f), new Vector3(s * 0.085f, 0.63f, -0.07f) },
                    new[] { 0.026f, 0.028f, 0.026f }, 10, true, 0.55f, 1.6f), frameMetal);
                kit.Add(Geo.Tube(new[] { new Vector3(s * 0.07f, 0.86f, -0.04f), new Vector3(s * 0.065f, 0.93f, -0.62f) }, new[] { 0.014f, 0.012f }, 8), frameMetal);
                kit.Add(Geo.Tube(new[] { new Vector3(s * 0.08f, 0.64f, -0.08f), new Vector3(s * 0.07f, 0.9f, -0.45f) }, new[] { 0.012f, 0.011f }, 8), frameMetal);
                // Маятник.
                kit.Add(Geo.Tube(new[] { new Vector3(s * 0.085f, 0.56f, -0.06f), new Vector3(s * 0.085f, 0.46f, -0.35f), new Vector3(s * 0.085f, R, -half) },
                    new[] { 0.028f, 0.024f, 0.02f }, 10, true, 0.6f, 1.5f), frameMetal);
                // Підніжки.
                kit.Add(Geo.Cylinder(new Vector3(s * 0.1f, 0.46f, -0.03f), new Vector3(s * 0.2f, 0.46f, -0.03f), 0.016f, 8), bikeDark);
            }

            if (petrol)
            {
                // Двигун: картер, циліндр з ребрами, вихлоп з глушником, бак.
                var crank = new List<Vector2> { new Vector2(0.2f, 0.62f), new Vector2(0.18f, 0.44f), new Vector2(-0.1f, 0.42f), new Vector2(-0.16f, 0.52f), new Vector2(-0.12f, 0.66f), new Vector2(0.05f, 0.7f) };
                kit.Add(Geo.Extrude(crank, 0.1f, 0.02f), engineMat);
                Vector3 c0 = new Vector3(0f, 0.66f, 0.1f), c1 = new Vector3(0f, 0.88f, 0.2f);
                kit.Add(Geo.Cylinder(c0, c1, 0.05f, 12), engineMat);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 cc = Vector3.Lerp(c0, c1, (i + 0.5f) / 6f), dd = (c1 - c0).normalized * 0.005f;
                    kit.Add(Geo.Cylinder(cc - dd, cc + dd, 0.085f, 16), engineMat);
                }
                kit.Add(Geo.Tube(new[] { new Vector3(0.03f, 0.82f, 0.24f), new Vector3(0.1f, 0.66f, 0.33f), new Vector3(0.14f, 0.5f, 0.18f),
                    new Vector3(0.15f, 0.55f, -0.15f), new Vector3(0.16f, 0.76f, -0.42f) }, new[] { 0.022f, 0.022f, 0.022f, 0.022f, 0.024f }, 10), chrome);
                kit.Add(Geo.Tube(new[] { new Vector3(0.16f, 0.75f, -0.4f), new Vector3(0.17f, 0.86f, -0.8f) }, new[] { 0.048f, 0.044f }, 14), engineMat);
                var tank = new List<Vector2> { new Vector2(0.3f, 0.97f), new Vector2(0.14f, 1.07f), new Vector2(-0.1f, 1.06f), new Vector2(-0.16f, 0.98f), new Vector2(0f, 0.88f), new Vector2(0.26f, 0.9f) };
                kit.Add(Geo.Extrude(tank, 0.14f, 0.035f, y => Mathf.Clamp01((y - 0.95f) * 2.5f) * 0.04f), bodyMat);
                // Бокові щитки радіатора.
                foreach (int s in new[] { -1, 1 })
                    kit.Add(Geo.Extrude(new List<Vector2> { new Vector2(0.34f, 0.98f), new Vector2(0.12f, 0.98f), new Vector2(0.08f, 0.76f), new Vector2(0.3f, 0.78f) },
                        0.006f, 0.004f, null, s * 0.15f), bodyMat);
            }
            else
            {
                // Акумулятор між балками, мотор, ремінь, кришка зверху.
                kit.Add(Geo.Extrude(Geo.RoundRect(-0.13f, 0.5f, 0.25f, 0.86f, 0.05f), 0.1f, 0.015f), batteryMat);
                kit.Add(Geo.Cylinder(new Vector3(-0.09f, 0.52f, -0.04f), new Vector3(0.09f, 0.52f, -0.04f), 0.11f, 22), batteryMat);
                kit.Add(Geo.Cylinder(new Vector3(0.09f, 0.52f, -0.04f), new Vector3(0.1f, 0.52f, -0.04f), 0.09f, 20), engineMat);
                kit.Add(Geo.Cylinder(new Vector3(0.1f, R, -half), new Vector3(0.11f, R, -half), 0.1f, 22), engineMat);
                kit.Add(Geo.Tube(new[] { new Vector3(0.105f, 0.6f, -0.04f), new Vector3(0.105f, 0.44f, -half) }, new[] { 0.008f, 0.008f }, 6), bikeDark);
                kit.Add(Geo.Tube(new[] { new Vector3(0.105f, 0.44f, -0.04f), new Vector3(0.105f, 0.26f, -half) }, new[] { 0.008f, 0.008f }, 6), bikeDark);
                var cover = new List<Vector2> { new Vector2(0.31f, 0.99f), new Vector2(0.18f, 1.02f), new Vector2(-0.12f, 1.0f), new Vector2(-0.16f, 0.93f), new Vector2(0f, 0.86f), new Vector2(0.27f, 0.88f) };
                kit.Add(Geo.Extrude(cover, 0.115f, 0.025f), bodyMat);
            }

            // Бічні пластикові панелі, сидіння, крила.
            foreach (int s in new[] { -1, 1 })
                kit.Add(Geo.Extrude(new List<Vector2> { new Vector2(-0.14f, 0.95f), new Vector2(-0.64f, 0.98f), new Vector2(-0.6f, 0.86f), new Vector2(-0.2f, 0.78f) },
                    0.007f, 0.005f, null, s * 0.1f), bodyMat);
            var seat = new List<Vector2> { new Vector2(-0.08f, 0.99f), new Vector2(-0.2f, 1.035f), new Vector2(-0.62f, 1.045f), new Vector2(-0.8f, 1.02f), new Vector2(-0.8f, 0.975f), new Vector2(-0.12f, 0.95f) };
            kit.Add(Geo.Extrude(seat, 0.105f, 0.03f, y => Mathf.Clamp01((y - 1.0f) * 10f) * 0.015f), seatMat);
            kit.Add(Geo.Extrude(new List<Vector2> { new Vector2(-0.62f, 0.985f), new Vector2(-0.98f, 1.04f), new Vector2(-1.02f, 1.02f), new Vector2(-0.64f, 0.94f) }, 0.07f, 0.01f), bodyMat);
            kit.Add(Geo.Extrude(Geo.RoundRect(-0.98f, 0.82f, -0.9f, 1.0f, 0.02f), 0.09f, 0.008f), bikeDark); // номерна рамка
            var fender = new List<Vector2>();
            for (int i = 0; i <= 10; i++)
            {
                float a = Mathf.Lerp(40f, 135f, i / 10f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(half + Mathf.Cos(a) * (R + 0.07f), R + Mathf.Sin(a) * (R + 0.07f)));
            }
            for (int i = 10; i >= 0; i--)
            {
                float a = Mathf.Lerp(40f, 135f, i / 10f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(half + Mathf.Cos(a) * (R + 0.04f), R + Mathf.Sin(a) * (R + 0.04f)));
            }
            kit.Add(Geo.Extrude(fender, 0.065f, 0.008f), bodyMat);

            // Вилка: верхні хромовані труби, нижні чорні, траверси, кермо, ручки, важелі, фара.
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 top = new Vector3(s * 0.085f, 1.04f, 0.29f), axle = new Vector3(s * 0.085f, R, half);
                Vector3 mid = Vector3.Lerp(top, axle, 0.55f);
                kit.Add(Geo.Cylinder(top, mid, 0.03f, 12), chrome);
                kit.Add(Geo.Cylinder(Vector3.Lerp(top, axle, 0.45f), axle + Vector3.up * 0.03f, 0.024f, 12), bikeDark);
                kit.Add(Geo.Ellipsoid(axle, new Vector3(0.02f, 0.045f, 0.035f), 8), bikeDark);
                kit.Add(Geo.Cylinder(new Vector3(s * 0.22f, 1.13f, 0.34f), new Vector3(s * 0.3f, 1.12f, 0.42f), 0.005f, 5), engineMat); // важіль
                kit.Add(Geo.Cylinder(new Vector3(s * 0.27f, 1.14f, 0.355f), new Vector3(s * 0.375f, 1.145f, 0.365f), 0.018f, 10), rubber);
            }
            kit.Add(Geo.Ellipsoid(new Vector3(0f, 1.045f, 0.29f), new Vector3(0.12f, 0.018f, 0.05f), 12), bikeDark);
            kit.Add(Geo.Ellipsoid(new Vector3(0f, 0.9f, 0.34f), new Vector3(0.11f, 0.016f, 0.045f), 12), bikeDark);
            kit.Add(Geo.Tube(new[] { new Vector3(-0.37f, 1.145f, 0.365f), new Vector3(-0.2f, 1.12f, 0.33f), new Vector3(0f, 1.11f, 0.315f),
                new Vector3(0.2f, 1.12f, 0.33f), new Vector3(0.37f, 1.145f, 0.365f) }, new[] { 0.011f, 0.012f, 0.014f, 0.012f, 0.011f }, 8), bikeDark);
            var plate = new List<Vector2> { new Vector2(0.4f, 1.08f), new Vector2(0.47f, 0.98f), new Vector2(0.45f, 0.84f), new Vector2(0.38f, 0.86f) };
            kit.Add(Geo.Extrude(plate, 0.1f, 0.01f), bodyMat);
            kit.Add(Geo.Ellipsoid(new Vector3(0f, 0.96f, 0.465f), new Vector3(0.05f, 0.035f, 0.02f), 12), lensMat);

            // Задній амортизатор з пружиною.
            Vector3 shA = new Vector3(0f, 0.58f, -0.28f), shB = new Vector3(0f, 0.88f, -0.1f);
            kit.Add(Geo.Cylinder(shA, shB, 0.014f, 10), chrome);
            kit.Add(Geo.Spring(Vector3.Lerp(shA, shB, 0.15f), Vector3.Lerp(shA, shB, 0.8f), 0.03f, 0.006f), springMat);

            kit.Attach(Part("Body", model, Vector3.zero), name + "_Body");

            // Вершник сидить.
            var rider = Empty("Rider", model, Vector3.zero);
            var body = Empty("RiderBody", rider, Vector3.zero);
            BuildRider(body, new RiderPose
            {
                pelvis = new Vector3(0f, 1.06f, -0.32f), waist = new Vector3(0f, 1.2f, -0.27f), chest = new Vector3(0f, 1.38f, -0.18f),
                neck = new Vector3(0f, 1.56f, -0.07f), head = new Vector3(0f, 1.72f, 0.0f),
                hip = new Vector3(-0.11f, 1.05f, -0.29f), knee = new Vector3(-0.17f, 0.95f, 0.13f),
                ankle = new Vector3(-0.16f, 0.56f, -0.07f), toe = new Vector3(-0.16f, 0.48f, 0.07f),
                shoulder = new Vector3(-0.2f, 1.5f, -0.11f), elbow = new Vector3(-0.34f, 1.33f, 0.06f), wrist = new Vector3(-0.33f, 1.16f, 0.31f),
            });

            visual.rearWheel = rearWheel;
            visual.frontWheel = frontWheel;
            visual.rider = rider;
            visual.riderBody = body;
            visual.burnoutSmoke = BuildSmoke(model, new Vector3(0f, 0.15f, -half - 0.15f));
            return visual;
        }

        /// <summary>Електросамокат: дека, складана кермова стійка, маленькі колеса; вершник стоїть.</summary>
        static VehicleVisual BuildScooterModel(Transform pitchPivot, VehicleProfile p)
        {
            var visual = ModelRoot("ScooterModel", pitchPivot, p);
            var model = visual.transform;
            float R = p.wheelRadius, half = p.wheelbase * 0.5f;

            var rearWheel = ScooterWheel("RearWheel", model, new Vector3(0f, R, -half), R);
            var frontWheel = ScooterWheel("FrontWheel", model, new Vector3(0f, R, half), R);

            var kit = new MeshKit();
            kit.Add(Geo.Extrude(Geo.RoundRect(-half + 0.08f, R + 0.01f, half - 0.12f, R + 0.07f, 0.03f), 0.085f, 0.015f), scooterBody);
            kit.Add(Geo.Extrude(Geo.RoundRect(-half + 0.12f, R + 0.07f, half - 0.16f, R + 0.078f, 0.004f), 0.075f, 0.003f), rubber);
            var fender = new List<Vector2>();
            for (int i = 0; i <= 8; i++)
            {
                float a = Mathf.Lerp(20f, 170f, i / 8f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(-half + Mathf.Cos(a) * (R + 0.03f), R + Mathf.Sin(a) * (R + 0.03f)));
            }
            for (int i = 8; i >= 0; i--)
            {
                float a = Mathf.Lerp(20f, 170f, i / 8f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(-half + Mathf.Cos(a) * (R + 0.012f), R + Mathf.Sin(a) * (R + 0.012f)));
            }
            kit.Add(Geo.Extrude(fender, 0.04f, 0.004f), scooterBody);
            // Стійка: від передньої вилки до керма, шарнир складання, кермо, ручки, дисплей, фара.
            Vector3 barTop = new Vector3(0f, 1.05f, half - 0.08f);
            Vector3 neck = new Vector3(0f, R + 0.12f, half - 0.03f);
            kit.Add(Geo.Tube(new[] { new Vector3(0f, R + 0.06f, half - 0.16f), neck }, new[] { 0.025f, 0.025f }, 10), batteryMat);
            kit.Add(Geo.Cylinder(neck, barTop, 0.021f, 14), scooterBody);
            kit.Add(Geo.Ellipsoid(Vector3.Lerp(neck, barTop, 0.12f), new Vector3(0.035f, 0.04f, 0.035f), 10), batteryMat);
            foreach (int s in new[] { -1, 1 })
            {
                kit.Add(Geo.Cylinder(new Vector3(s * 0.03f, R, half), neck + new Vector3(s * 0.03f, 0f, 0f), 0.012f, 8), batteryMat);
                kit.Add(Geo.Cylinder(barTop + new Vector3(s * 0.19f, 0f, 0f), barTop + new Vector3(s * 0.28f, 0f, 0f), 0.017f, 10), rubber);
            }
            kit.Add(Geo.Cylinder(barTop + new Vector3(-0.27f, 0f, 0f), barTop + new Vector3(0.27f, 0f, 0f), 0.012f, 8), batteryMat);
            kit.Add(Geo.Extrude(Geo.RoundRect(barTop.z - 0.04f, barTop.y + 0.01f, barTop.z + 0.04f, barTop.y + 0.03f, 0.008f), 0.045f, 0.004f), bikeDark);
            kit.Add(Geo.Ellipsoid(Vector3.Lerp(neck, barTop, 0.75f) + new Vector3(0f, 0f, 0.028f), new Vector3(0.025f, 0.018f, 0.012f), 10), lensMat);
            kit.Attach(Part("Body", model, Vector3.zero), "Scooter_Body");

            // Вершник стоїть на деці.
            var rider = Empty("Rider", model, Vector3.zero);
            var body = Empty("RiderBody", rider, Vector3.zero);
            float deck = R + 0.08f;
            BuildRider(body, new RiderPose
            {
                standingLegs = true,
                pelvis = new Vector3(0f, 1.0f, -0.1f), waist = new Vector3(0f, 1.14f, -0.08f), chest = new Vector3(0f, 1.32f, -0.04f),
                neck = new Vector3(0f, 1.52f, 0.02f), head = new Vector3(0f, 1.69f, 0.07f),
                hip = new Vector3(-0.1f, 0.99f, -0.14f), knee = new Vector3(-0.11f, 0.6f, -0.1f), ankle = new Vector3(-0.09f, deck + 0.07f, -0.18f), toe = new Vector3(-0.09f, deck + 0.01f, -0.06f),
                hipR = new Vector3(0.1f, 0.99f, -0.08f), kneeR = new Vector3(0.11f, 0.6f, 0.02f), ankleR = new Vector3(0.09f, deck + 0.07f, 0.02f), toeR = new Vector3(0.09f, deck + 0.01f, 0.14f),
                shoulder = new Vector3(-0.19f, 1.47f, -0.03f), elbow = new Vector3(-0.29f, 1.26f, 0.14f), wrist = new Vector3(-0.24f, barTop.y + 0.02f, barTop.z - 0.02f),
            });

            visual.rearWheel = rearWheel;
            visual.frontWheel = frontWheel;
            visual.rider = rider;
            visual.riderBody = body;
            visual.burnoutSmoke = BuildSmoke(model, new Vector3(0f, 0.06f, -half - 0.1f));
            return visual;
        }

        // ================================================================ Пішоходи

        /// <summary>
        /// Людина у звичайному одязі. Корінь — на рівні ступень; Leg_*/Arm_* — шарніри в стегнах і плечах
        /// (їх гойдає анімація ходьби). Повертає шарніри ніг і рук.
        /// </summary>
        static (Transform legL, Transform legR, Transform armL, Transform armR) BuildPerson(Transform body, Material shirt, Material pantsMat,
            Material skin, Material hair, Material shoes, bool longHair, bool skirt)
        {
            var kit = new MeshKit();
            Vector3 pelvis = new Vector3(0f, 0.96f, 0f), chest = new Vector3(0f, 1.3f, 0.01f), neck = new Vector3(0f, 1.5f, 0f), head = new Vector3(0f, 1.66f, 0.02f);
            kit.Add(Geo.Tube(new[] { pelvis + Vector3.up * 0.04f, new Vector3(0f, 1.12f, 0f), chest, neck - Vector3.up * 0.05f },
                new[] { 0.14f, 0.125f, 0.15f, 0.13f }, 16, true, 1.3f, 0.75f, Vector3.forward), shirt);
            kit.Add(Geo.Ellipsoid(pelvis, new Vector3(0.16f, 0.11f, 0.12f), 14), pantsMat);
            if (skirt) kit.Add(Geo.Tube(new[] { pelvis + Vector3.up * 0.04f, pelvis + Vector3.down * 0.35f }, new[] { 0.16f, 0.22f }, 16, false, 1f, 0.8f, Vector3.forward), pantsMat);
            kit.Add(Geo.Tube(new[] { neck - Vector3.up * 0.06f, neck + Vector3.up * 0.08f }, new[] { 0.055f, 0.05f }, 10), skin);
            kit.Add(Geo.Ellipsoid(head, new Vector3(0.09f, 0.115f, 0.105f), 16), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0f, -0.005f, 0.105f), new Vector3(0.016f, 0.022f, 0.02f), 8), skin); // ніс
            kit.Add(Geo.Ellipsoid(head + new Vector3(-0.09f, 0f, 0f), new Vector3(0.012f, 0.03f, 0.02f), 6), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0.09f, 0f, 0f), new Vector3(0.012f, 0.03f, 0.02f), 6), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0f, 0.035f, -0.012f), new Vector3(0.097f, 0.095f, 0.108f), 14), hair);
            if (longHair) kit.Add(Geo.Ellipsoid(head + new Vector3(0f, -0.08f, -0.06f), new Vector3(0.09f, 0.14f, 0.06f), 12), hair);
            kit.Attach(body.gameObject, "PersonBody");

            Transform Arm(int s)
            {
                Vector3 sh = new Vector3(s * 0.2f, 1.45f, 0f), el = new Vector3(s * 0.23f, 1.17f, -0.01f), wr = new Vector3(s * 0.24f, 0.93f, 0.03f);
                var go = Part(s < 0 ? "Arm_L" : "Arm_R", body, sh);
                var k = new MeshKit();
                var o = Geo.Offset(sh);
                k.Add(Geo.Tube(new[] { sh, el, wr }, new[] { 0.05f, 0.042f, 0.034f }, 10, true, 1f, 1f, Vector3.forward), o, shirt);
                k.Add(Geo.Ellipsoid(wr + Vector3.down * 0.06f, new Vector3(0.028f, 0.06f, 0.04f), 8), o, skin);
                k.Attach(go, "Arm");
                return go.transform;
            }

            Transform Leg(int s)
            {
                Vector3 hip = new Vector3(s * 0.095f, 0.93f, 0f), knee = new Vector3(s * 0.1f, 0.5f, 0.015f), ankle = new Vector3(s * 0.1f, 0.09f, -0.01f);
                var go = Part(s < 0 ? "Leg_L" : "Leg_R", body, hip);
                var k = new MeshKit();
                var o = Geo.Offset(hip);
                k.Add(Geo.Tube(new[] { hip, knee, ankle + Vector3.up * 0.04f }, new[] { 0.08f, 0.055f, 0.045f }, 10), o, skirt ? skin : pantsMat);
                k.Add(Geo.Ellipsoid(ankle + new Vector3(0f, -0.03f, 0.05f), new Vector3(0.048f, 0.045f, 0.12f), 10), o, shoes);
                k.Attach(go, "Leg");
                return go.transform;
            }

            return (Leg(-1), Leg(1), Arm(-1), Arm(1));
        }

        // ================================================================ Дерева

        static Mesh[] treeMeshes;
        static Material[] treeMats;

        /// <summary>Дерево: вигнутий стовбур, гілки, крона з листяних «пучків» (картки з текстурою листя).</summary>
        static void EnsureTrees()
        {
            if (treeMeshes != null && treeMeshes[0] != null) return;
            treeMeshes = new Mesh[3];
            for (int v = 0; v < 3; v++)
            {
                var rng = new System.Random(500 + v);
                float Rf() => (float)rng.NextDouble();
                var kit = new MeshKit();
                float h = 3.6f + v * 0.6f;
                Vector3 lean = new Vector3(Rf() - 0.5f, 0f, Rf() - 0.5f) * 0.4f;
                var trunk = new[] { Vector3.zero, new Vector3(0f, h * 0.35f, 0f) + lean * 0.3f, new Vector3(0f, h * 0.7f, 0f) + lean, new Vector3(0f, h, 0f) + lean * 1.2f };
                kit.Add(Geo.Tube(trunk, new[] { 0.2f, 0.15f, 0.11f, 0.06f }, 10, false), barkMat);
                var clusters = new List<Vector3> { trunk[3] + Vector3.up * 0.6f };
                int branches = 5 + v;
                for (int b = 0; b < branches; b++)
                {
                    float a = b / (float)branches * Mathf.PI * 2f + Rf();
                    float t = 0.3f + Rf() * 0.6f;
                    Vector3 start = Vector3.Lerp(trunk[1], trunk[3], t);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0.6f + Rf() * 0.5f, Mathf.Sin(a)).normalized;
                    float len = 1.6f + Rf() * 1.1f;
                    Vector3 end = start + dir * len;
                    kit.Add(Geo.Tube(new[] { start, start + dir * len * 0.5f + Vector3.up * 0.15f, end }, new[] { 0.07f, 0.045f, 0.02f }, 6), barkMat);
                    clusters.Add(end);
                    clusters.Add(Vector3.Lerp(start, end, 0.6f) + Vector3.up * 0.35f);
                }
                Vector3 crownCenter = trunk[3] - Vector3.up * 0.3f;
                kit.Add(LeafCards(clusters, crownCenter, rng), leafMat);
                treeMeshes[v] = SaveMesh(kit.Build("Tree" + v, out treeMats), "Tree" + v);
            }
        }

        /// <summary>Пучки листя: схрещені картки; нормалі — від центру крони (м'яке «об'ємне» освітлення).</summary>
        static Mesh LeafCards(List<Vector3> clusters, Vector3 crownCenter, System.Random rng)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            foreach (var c in clusters)
                for (int k = 0; k < 10; k++)
                {
                    var rot = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f);
                    float size = 1.7f + (float)rng.NextDouble() * 0.9f;
                    Vector3 center = c + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 1.2f;
                    int s = v.Count;
                    Vector3 ax = rot * Vector3.right * size * 0.5f, ay = rot * Vector3.up * size * 0.5f;
                    v.Add(center - ax - ay); v.Add(center + ax - ay); v.Add(center + ax + ay); v.Add(center - ax + ay);
                    uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                    for (int q = 0; q < 4; q++) n.Add(((v[s + q] - crownCenter).normalized + Vector3.up * 0.4f).normalized);
                    tri.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
                }
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        static GameObject PlaceTree(Transform parent, Vector3 pos, System.Random rng)
        {
            EnsureTrees();
            var go = new GameObject("Tree");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            go.transform.localScale = Vector3.one * (0.85f + (float)rng.NextDouble() * 0.35f);
            go.AddComponent<MeshFilter>().sharedMesh = treeMeshes[rng.Next(treeMeshes.Length)];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = treeMats;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.2f;
            col.height = 3f;
            col.center = new Vector3(0f, 1.5f, 0f);
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.015f, new Renderer[] { mr }) });
            go.isStatic = true;
            return go;
        }

        /// <summary>Матеріал листя: згенерована текстура з листочками, прозорі краї (alpha clip), двобічний.</summary>
        static Material LeafMaterial()
        {
            string path = TexturesDir + "/Leaves.png";
            if (!File.Exists(path))
            {
                EnsureFolder(TexturesDir);
                const int n = 256;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color[n * n];
                for (int i = 0; i < px.Length; i++) px[i] = new Color(0.2f, 0.32f, 0.12f, 0f);
                var rng = new System.Random(7);
                for (int l = 0; l < 140; l++)
                {
                    float cx = 20 + (float)rng.NextDouble() * (n - 40), cy = 20 + (float)rng.NextDouble() * (n - 40);
                    // Щільніше в середині картки — краї рідшають.
                    float dc = new Vector2(cx - n / 2f, cy - n / 2f).magnitude / (n / 2f);
                    if (dc > 0.95f || rng.NextDouble() < dc * 0.6) continue;
                    float ang = (float)rng.NextDouble() * Mathf.PI, len = 9f + (float)rng.NextDouble() * 7f, wid = len * 0.45f;
                    float shade = 0.75f + (float)rng.NextDouble() * 0.45f;
                    var col = new Color(0.18f * shade, (0.36f + (float)rng.NextDouble() * 0.12f) * shade, 0.1f * shade, 1f);
                    for (int y = (int)(cy - len); y <= cy + len; y++)
                        for (int x = (int)(cx - len); x <= cx + len; x++)
                        {
                            if (x < 0 || y < 0 || x >= n || y >= n) continue;
                            float dx = x - cx, dy = y - cy;
                            float u = dx * Mathf.Cos(ang) + dy * Mathf.Sin(ang), w = -dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang);
                            if ((u * u) / (len * len) + (w * w) / (wid * wid) > 1f) continue;
                            float vein = Mathf.Abs(w) < 0.7f ? 0.85f : 1f;
                            px[y * n + x] = new Color(col.r * vein, col.g * vein, col.b * vein, 1f);
                        }
                }
                tex.SetPixels(px);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            var m = Mat("Leaves", Color.white, 0.15f);
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            m.SetTexture("_BaseMap", t);
            m.mainTexture = t;
            m.SetColor("_BaseColor", new Color(0.9f, 1f, 0.9f));
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.45f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);
            m.doubleSidedGI = true;
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
