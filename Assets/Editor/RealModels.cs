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
            guardMat, goggleMat, leafMat, barkMat, forkGold, rimAccent, sneakerMat, soleMat, webPrintMat, drawstringMat,
            phoneMat, phoneScreenMat, beanieMat, backpackMat, rimPaint, springBlack;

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
            forkGold = Mat("ForkGold", new Color(0.86f, 0.62f, 0.22f), 0.8f, 0.95f);
            rimAccent = Mat("RimAccent", new Color(0.8f, 0.08f, 0.08f), 0.5f);
            sneakerMat = Mat("Sneaker", new Color(0.93f, 0.93f, 0.91f), 0.35f);
            soleMat = Mat("SneakerSole", new Color(0.86f, 0.85f, 0.82f), 0.2f);
            drawstringMat = Mat("Drawstring", new Color(0.9f, 0.9f, 0.88f), 0.2f);
            phoneMat = Mat("Phone", new Color(0.04f, 0.04f, 0.045f), 0.85f, 0.3f);
            phoneScreenMat = Mat("PhoneScreen", new Color(0.2f, 0.25f, 0.3f), 0.95f);
            phoneScreenMat.EnableKeyword("_EMISSION");
            phoneScreenMat.SetColor("_EmissionColor", new Color(0.55f, 0.7f, 0.9f) * 0.9f);
            beanieMat = Mat("Beanie", new Color(0.05f, 0.05f, 0.055f), 0.1f);
            backpackMat = Mat("Backpack", new Color(0.06f, 0.06f, 0.065f), 0.3f);
            // Окремі матеріали для деталей, які можна перефарбувати в гаражі (диски, пружина).
            rimPaint = Mat("RimPaint", new Color(0.08f, 0.08f, 0.09f), 0.55f, 0.5f);
            springBlack = Mat("ShockSpringBlack", new Color(0.06f, 0.06f, 0.065f), 0.6f, 0.4f);
            webPrintMat = WebPrintMaterial();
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
            // Тулуб: чорне худі (капюшон лежить на спині, кишеня-кенгуру, шнурки, білий принт-павутина на спині), таз у штанах.
            var torso = Part("Torso", body, p.pelvis);
            var kit = new MeshKit();
            var o = Geo.Offset(p.pelvis);
            Vector3 dn = (p.neck - p.chest).normalized;
            var hoodiePath = new[] { p.pelvis + Vector3.up * 0.02f, p.waist, p.chest, p.neck - dn * 0.06f };
            AddHoodie(kit, o, hoodiePath, new[] { 0.158f, 0.142f, 0.168f, 0.138f }, true);
            kit.Add(Geo.Tube(new[] { p.neck - dn * 0.08f, p.neck + (p.head - p.neck) * 0.4f },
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
                Vector3 hd = (wr - el).normalized;
                kit.Add(Geo.Tube(new[] { sh, el, wr - hd * 0.03f }, new[] { 0.062f, 0.052f, 0.046f }, 12, true, 1f, 1f, Vector3.up), o, jacket);
                kit.Add(Geo.Tube(new[] { wr - hd * 0.05f, wr + hd * 0.005f }, new[] { 0.037f, 0.035f }, 12, true), o, jacket); // манжет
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
            // Вільні чорні штани-джогери.
            kit.Add(Geo.Tube(new[] { hip, Vector3.Lerp(hip, knee, 0.5f), knee }, new[] { 0.092f, 0.079f, 0.064f }, 12), o, pants);
        }

        static void AddShin(MeshKit kit, Matrix4x4 o, Vector3 knee, Vector3 ankle, Vector3 toe)
        {
            Vector3 d = (ankle - knee).normalized;
            kit.Add(Geo.Tube(new[] { knee, Vector3.Lerp(knee, ankle, 0.5f), ankle - d * 0.02f }, new[] { 0.062f, 0.055f, 0.047f }, 12), o, pants);
            kit.Add(Geo.Tube(new[] { ankle - d * 0.05f, ankle + d * 0.005f }, new[] { 0.045f, 0.044f }, 12), o, pants); // манжет
            AddSneaker(kit, o, ankle, toe);
        }

        /// <summary>Білий кросівок: верх, «комір» навколо щиколотки, товща підошва.</summary>
        static void AddSneaker(MeshKit kit, Matrix4x4 o, Vector3 ankle, Vector3 toe)
        {
            Vector3 fd = toe - ankle;
            float len = fd.magnitude;
            Vector3 flat = Vector3.ProjectOnPlane(fd, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            kit.Add(Geo.Ellipsoid(ankle + fd * 0.42f + Vector3.down * 0.012f, new Vector3(0.052f, 0.048f, len * 0.7f + 0.05f), 14,
                Quaternion.LookRotation(fd.normalized)), o, sneakerMat);
            kit.Add(Geo.Tube(new[] { ankle + Vector3.down * 0.03f, ankle + Vector3.up * 0.02f }, new[] { 0.05f, 0.047f }, 12, true), o, sneakerMat);
            kit.Add(Geo.Ellipsoid(ankle + fd * 0.45f + Vector3.down * 0.056f, new Vector3(0.056f, 0.017f, len * 0.8f + 0.058f), 12,
                Quaternion.LookRotation(flat)), o, soleMat);
        }

        /// <summary>
        /// Худі на тулуб по осі path (від таза до шиї): сам тулуб, резинка внизу, кишеня-кенгуру, капюшон за шиєю, шнурки;
        /// print — білий принт-павутина на спині.
        /// </summary>
        static void AddHoodie(MeshKit kit, Matrix4x4 o, Vector3[] path, float[] radii, bool print, Material cloth = null)
        {
            cloth = cloth ?? jacket;
            const float ex = 1.3f, ey = 0.8f;
            kit.Add(Geo.Tube(path, radii, 24, true, ex, ey, Vector3.forward), o, cloth);
            Vector3 t0 = (path[1] - path[0]).normalized;
            Vector3 fwd0 = Vector3.Cross(Vector3.Cross(t0, Vector3.forward).normalized, t0).normalized;
            // Резинка внизу.
            kit.Add(Geo.Tube(new[] { path[0] - t0 * 0.03f, path[0] + t0 * 0.035f }, new[] { radii[0] * 1.04f, radii[0] * 1.04f }, 24, true, ex, ey, Vector3.forward), o, cloth);
            // Кишеня-кенгуру.
            Vector3 pc = Vector3.Lerp(path[0], path[1], 0.75f);
            float rp = Mathf.Lerp(radii[0], radii[1], 0.75f);
            kit.Add(Geo.Ellipsoid(pc + fwd0 * (rp * ey - 0.006f), new Vector3(0.11f, 0.065f, 0.012f), 12, Quaternion.LookRotation(fwd0, t0)), o, cloth);
            // Капюшон, складений за шиєю, і «комір» з нього.
            int n = path.Length;
            Vector3 top = path[n - 1], dn = (path[n - 1] - path[n - 2]).normalized;
            Vector3 fwdN = Vector3.Cross(Vector3.Cross(dn, Vector3.forward).normalized, dn).normalized;
            kit.Add(Geo.Ellipsoid(top - fwdN * 0.1f - dn * 0.05f, new Vector3(0.125f, 0.09f, 0.05f), 14, Quaternion.LookRotation(-fwdN, dn)), o, cloth);
            var roll = new List<Vector3>();
            var rr = new List<float>();
            for (int k = 0; k <= 6; k++)
            {
                float ang = Mathf.Lerp(-115f, 115f, k / 6f);
                roll.Add(top + dn * 0.015f + Quaternion.AngleAxis(ang, dn) * (-fwdN) * 0.088f);
                rr.Add(k == 0 || k == 6 ? 0.02f : 0.032f);
            }
            kit.Add(Geo.Tube(roll, rr, 10, true), o, cloth);
            // Шнурки капюшона.
            Vector3 side = Vector3.Cross(dn, fwdN).normalized;
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector3 s0 = top + fwdN * 0.075f + side * sx * 0.035f;
                kit.Add(Geo.Tube(new[] { s0, s0 - dn * 0.16f + fwdN * 0.012f }, new[] { 0.0055f, 0.005f }, 6, true), o, drawstringMat);
            }
            if (print)
                kit.Add(Geo.TubePatch(path, radii, ex, ey, Vector3.forward, Mathf.PI * 1.5f - 1.2f, Mathf.PI * 1.5f + 1.2f, 0.1f, 0.94f, 0.0045f), o, webPrintMat);
        }

        /// <summary>Білий принт «павутина» (вирізаний по альфі), центр у верхній третині спини.</summary>
        static Material WebPrintMaterial()
        {
            var m = Mat("WebPrint", new Color(0.95f, 0.95f, 0.93f), 0.25f);
            var tex = GenTexture("WebPrint", 512, 512, (x, y) =>
            {
                Vector2 c = new Vector2(256f, 330f);
                Vector2 d = new Vector2(x, y) - c;
                float rho = d.magnitude, phi = Mathf.Atan2(d.y, d.x);
                if (phi < 0f) phi += Mathf.PI * 2f;
                const int spokes = 13;
                float sector = Mathf.PI * 2f / spokes;
                // Трохи нерівні промені.
                float jitter(int i) => Mathf.Sin(i * 12.9898f) * 0.12f;
                float best = 1e9f;
                for (int i = 0; i < spokes; i++)
                {
                    float a = i * sector + jitter(i) * sector;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float along = Vector2.Dot(d, dir);
                    if (along < 0f) continue;
                    best = Mathf.Min(best, Mathf.Abs(dir.x * d.y - dir.y * d.x));
                }
                float w = 2.6f + rho * 0.004f;
                float line = best < w ? 1f : 0f;
                // Кола, що провисають до центру між променями.
                int si = Mathf.FloorToInt(phi / sector);
                float f = phi / sector - si;
                float sag = 1f - 0.13f * Mathf.Sin(Mathf.PI * f);
                for (int k = 0; k < 9 && line == 0f; k++)
                {
                    float R = 24f * Mathf.Pow(1.36f, k) * sag;
                    if (Mathf.Abs(rho - R) < w) line = 1f;
                }
                // Краї розірвані: далеко від центру павутина рідшає.
                float edge = Mathf.InverseLerp(330f, 250f, rho + Mathf.PerlinNoise(x * 0.02f, y * 0.02f) * 70f);
                bool keep = line > 0f && edge > 0.2f && x > 6 && x < 506 && y > 6 && y < 506;
                return new Color(1f, 1f, 1f, keep ? 1f : 0f);
            });
            Cutout(m, tex, false);
            return m;
        }

        // ================================================================ Колеса

        /// <summary>Мотоколесо: шина з крупними шашками у два ряди, чорний обід з кольоровою смужкою, спиці, маточина,
        /// гальмівний диск з супортом.</summary>
        static Transform MotoWheel(string name, Transform parent, Vector3 axle, float R, Material caliper, bool front, int spokes = 32, bool stealth = false)
        {
            Material accent = stealth ? null : rimAccent, spokeM = stealth ? bikeDark : chrome, hubM = stealth ? bikeDark : engineMat,
                discM = stealth ? engineMat : chrome;
            var w = Part(name, parent, axle);
            var kit = new MeshKit();
            float tireMinor = R * 0.17f;
            kit.Add(Geo.Torus(Vector3.zero, R - tireMinor, tireMinor, 40, 12, 0.9f), rubber);
            // Шашки протектора: два зміщені ряди + середній.
            const int knobs = 44;
            for (int k = 0; k < knobs; k++)
            {
                float a = k / (float)knobs * Mathf.PI * 2f;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.right, d), d);
                float side = (k % 2 == 0 ? 1f : -1f) * tireMinor * 0.55f;
                kit.Add(Geo.Ellipsoid(d * (R - 0.006f) + Vector3.right * side, new Vector3(0.02f, 0.012f, 0.016f), 6, rot), rubber);
                if (k % 2 == 0)
                    kit.Add(Geo.Ellipsoid(d * (R - 0.004f), new Vector3(0.012f, 0.012f, 0.014f), 6, rot), rubber);
            }
            float rimR = R - tireMinor * 2f + 0.005f;
            kit.Add(Geo.Torus(Vector3.zero, rimR, 0.013f, 40, 6, 1.7f), rimPaint);
            if (accent != null) kit.Add(Geo.Torus(Vector3.zero, rimR - 0.012f, 0.004f, 40, 4, 1.2f), accent);
            kit.Add(Geo.Cylinder(new Vector3(-0.07f, 0f, 0f), new Vector3(0.07f, 0f, 0f), 0.038f, 16), hubM);
            for (int k = 0; k < spokes; k++)
            {
                float a = k / (float)spokes * Mathf.PI * 2f, side = k % 2 == 0 ? -1f : 1f;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                Vector3 d2 = new Vector3(0f, Mathf.Cos(a + 0.4f * side), Mathf.Sin(a + 0.4f * side));
                kit.Add(Geo.Cylinder(new Vector3(side * 0.05f, 0f, 0f) + d2 * 0.033f, d * (rimR - 0.01f) + Vector3.right * side * 0.006f, 0.0025f, 4), spokeM);
            }
            // Хвилястий гальмівний диск і супорт.
            var disc = new List<Vector2>();
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f, rr = R * (0.34f + (i % 2 == 0 ? 0.012f : -0.012f));
                disc.Add(new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr));
            }
            kit.Add(Geo.Extrude(disc, 0.0025f, 0.001f, null, -0.075f), discM);
            kit.Add(Geo.Extrude(Geo.RoundRect(-0.03f, -0.045f, 0.03f, 0.045f, 0.012f), 0.016f, 0.006f), Matrix4x4.TRS(
                new Vector3(-0.075f, 0f, 0f) + (front ? new Vector3(0f, R * 0.2f, -R * 0.28f) : new Vector3(0f, R * 0.25f, R * 0.25f)),
                Quaternion.identity, Vector3.one), caliper);
            kit.Attach(w, name);
            return w.transform;
        }

        /// <summary>Пласка «смуга» рами між двома точками (у площині ZY) на боці x0.</summary>
        static Mesh FlatBar(Vector2 a, Vector2 b, float width, float x0, float halfThick = 0.012f)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * width * 0.5f;
            return Geo.Extrude(new List<Vector2> { a + n, b + n, b - n, a - n }, halfThick, Mathf.Min(0.008f, width * 0.2f), null, x0);
        }

        static Transform ScooterWheel(string name, Transform parent, Vector3 axle, float R, float width = 1f)
        {
            var w = Part(name, parent, axle);
            var kit = new MeshKit();
            float tm = R * 0.3f;
            kit.Add(Geo.Torus(Vector3.zero, R - tm, tm, 28, 10, 0.9f * width), rubber);
            kit.Add(Geo.Cylinder(new Vector3(-0.025f * width, 0f, 0f), new Vector3(0.025f * width, 0f, 0f), R - tm * 1.4f, 20), rimPaint);
            kit.Add(Geo.Cylinder(new Vector3(-0.035f, 0f, 0f), new Vector3(0.035f, 0f, 0f), 0.02f, 10), chrome);
            kit.Attach(w, name);
            return w.transform;
        }

        /// <summary>Анімація керма: деталь steer повертається навколо осі (у просторі батька), руки тягнуться за ручками.</summary>
        static void AddSteer(VehicleVisual visual, Transform steer, Vector3 axis, float maxAngle)
        {
            var sa = visual.gameObject.AddComponent<SteerAnimator>();
            sa.steer = steer;
            sa.axis = axis.normalized;
            sa.maxAngle = maxAngle;
        }

        // ================================================================ Мотоцикли

        /// <summary>Як виглядає конкретна модель мотоцикла.</summary>
        class MotoStyle
        {
            public bool petrol;
            public Material fork;        // верхні труби вилки (золото / хром)
            public Material frame;       // рама й маятник (на електробайку — під колір пластику)
            public Material caliper;     // гальмівні супорти
            public bool tallFender = true;
            public bool stealth;         // усе чорне: обода без смужки, чорні спиці, маточини, вилка, пружина
        }

        /// <summary>
        /// Електробайк або пітбайк. Розміри — для «стандартного» електробайка (колесо 0.35, база 1.25);
        /// інші моделі — та сама геометрія в масштабі під свої колеса й базу.
        /// Електробайк зроблено на кшталт легкого електрокросовика: відкрита рама з бічними пластинами,
        /// чорний акумулятор з ребрами, золота перевернута вилка, довге пласке сидіння, задранe заднє крило.
        /// </summary>
        static VehicleVisual BuildMotoModel(string name, Transform pitchPivot, VehicleProfile p, Material bodyMat, MotoStyle style)
        {
            var visual = ModelRoot(name, pitchPivot, p);
            const float R = 0.35f, half = 0.625f;
            float k = p.wheelbase / (2f * half);
            var model = Empty("Scaled", visual.transform, Vector3.zero);
            model.localScale = Vector3.one * k;
            visual.modelScale = k;
            bool petrol = style.petrol;
            var frameM = style.frame ?? frameMetal;

            var rearWheel = MotoWheel("RearWheel", model, new Vector3(0f, R, -half), R, bikeDark, false, 32, style.stealth);
            var kit = new MeshKit();
            Vector3 headTop = new Vector3(0f, 1.06f, 0.27f), headBot = new Vector3(0f, 0.88f, 0.33f);
            // Кермування: вилка, кермо, фара, переднє крило й колесо — окрема деталь, що повертається
            // навколо осі рульової колонки (SteerAnimator).
            var steerGo = Part("Steer", model, headTop);
            var steerKit = new MeshKit();
            var so = Geo.Offset(headTop);
            var frontWheel = MotoWheel("FrontWheel", steerGo.transform, new Vector3(0f, R, half) - headTop, R, style.caliper ?? forkGold, true, 32, style.stealth);
            kit.Add(Geo.Cylinder(headBot, headTop, 0.038f, 14), frameM);

            if (petrol)
            {
                // Трубчаста рама пітбайка.
                foreach (int s in new[] { -1, 1 })
                {
                    kit.Add(Geo.Tube(new[] { new Vector3(s * 0.05f, 0.97f, 0.29f), new Vector3(s * 0.1f, 0.88f, 0.08f), new Vector3(s * 0.085f, 0.63f, -0.07f) },
                        new[] { 0.026f, 0.028f, 0.026f }, 10, true, 0.55f, 1.6f), frameM);
                    kit.Add(Geo.Tube(new[] { new Vector3(s * 0.07f, 0.86f, -0.04f), new Vector3(s * 0.065f, 0.93f, -0.62f) }, new[] { 0.014f, 0.012f }, 8), frameM);
                    kit.Add(Geo.Tube(new[] { new Vector3(s * 0.08f, 0.64f, -0.08f), new Vector3(s * 0.07f, 0.9f, -0.45f) }, new[] { 0.012f, 0.011f }, 8), frameM);
                    kit.Add(Geo.Tube(new[] { new Vector3(s * 0.085f, 0.56f, -0.06f), new Vector3(s * 0.085f, 0.46f, -0.35f), new Vector3(s * 0.085f, R, -half) },
                        new[] { 0.028f, 0.024f, 0.02f }, 10, true, 0.6f, 1.5f), engineMat);
                }
                var crank = new List<Vector2> { new Vector2(0.2f, 0.62f), new Vector2(0.18f, 0.44f), new Vector2(-0.1f, 0.42f), new Vector2(-0.16f, 0.52f), new Vector2(-0.12f, 0.66f), new Vector2(0.05f, 0.7f) };
                kit.Add(Geo.Extrude(crank, 0.1f, 0.02f), engineMat);
                kit.Add(Geo.Extrude(Geo.RoundRect(-0.06f, 0.46f, 0.1f, 0.6f, 0.06f), 0.004f, 0.002f, null, 0.104f), chrome); // кришка генератора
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
                kit.Add(Geo.Cylinder(new Vector3(0.17f, 0.86f, -0.8f), new Vector3(0.172f, 0.87f, -0.83f), 0.03f, 12), bikeDark);
                var tank = new List<Vector2> { new Vector2(0.3f, 0.97f), new Vector2(0.14f, 1.07f), new Vector2(-0.1f, 1.06f), new Vector2(-0.16f, 0.98f), new Vector2(0f, 0.88f), new Vector2(0.26f, 0.9f) };
                kit.Add(Geo.Extrude(tank, 0.14f, 0.035f, y => Mathf.Clamp01((y - 0.95f) * 2.5f) * 0.04f), bodyMat);
                kit.Add(Geo.Cylinder(new Vector3(0f, 1.065f, 0.12f), new Vector3(0f, 1.08f, 0.12f), 0.03f, 12), chrome); // кришка бака
                foreach (int s in new[] { -1, 1 })
                    kit.Add(Geo.Extrude(new List<Vector2> { new Vector2(0.34f, 0.98f), new Vector2(0.12f, 0.98f), new Vector2(0.08f, 0.76f), new Vector2(0.3f, 0.78f) },
                        0.006f, 0.004f, null, s * 0.15f), bodyMat);
                // Ланцюг.
                kit.Add(Geo.Tube(new[] { new Vector3(-0.105f, 0.55f, 0.02f), new Vector3(-0.105f, 0.44f, -half) }, new[] { 0.007f, 0.007f }, 6), bikeDark);
                kit.Add(Geo.Tube(new[] { new Vector3(-0.105f, 0.47f, 0.02f), new Vector3(-0.105f, 0.27f, -half) }, new[] { 0.007f, 0.007f }, 6), bikeDark);
                kit.Add(Geo.Cylinder(new Vector3(-0.1f, R, -half), new Vector3(-0.11f, R, -half), 0.09f, 22), chrome);
            }
            else
            {
                // Чорний акумулятор з ребрами в центрі відкритої рами.
                kit.Add(Geo.Extrude(Geo.RoundRect(-0.13f, 0.5f, 0.27f, 0.9f, 0.05f), 0.095f, 0.015f), batteryMat);
                foreach (int s in new[] { -1, 1 })
                    for (int i = 0; i < 4; i++)
                        kit.Add(FlatBar(new Vector2(-0.06f, 0.64f + i * 0.055f), new Vector2(0.2f, 0.7f + i * 0.055f), 0.018f, s * 0.097f, 0.004f), bikeDark);
                // Бічні пластини рами (під колір пластику) — відкритий трикутник навколо акумулятора.
                foreach (int s in new[] { -1, 1 })
                {
                    float x0 = s * 0.112f;
                    Vector2 A = new Vector2(0.31f, 0.97f), B = new Vector2(-0.14f, 0.94f), C = new Vector2(-0.07f, 0.56f), D = new Vector2(0.24f, 0.62f);
                    kit.Add(FlatBar(A, B, 0.09f, x0), frameM);
                    kit.Add(FlatBar(B, C, 0.1f, x0), frameM);
                    kit.Add(FlatBar(C, D, 0.07f, x0), frameM);
                    kit.Add(FlatBar(D, A, 0.08f, x0), frameM);
                    kit.Add(FlatBar(new Vector2(0.05f, 0.95f), new Vector2(0.02f, 0.6f), 0.035f, x0), frameM); // середня перемичка
                    // Підрамник під сидінням.
                    kit.Add(FlatBar(new Vector2(-0.1f, 0.93f), new Vector2(-0.6f, 0.96f), 0.05f, s * 0.09f, 0.01f), frameM);
                    kit.Add(FlatBar(new Vector2(-0.06f, 0.62f), new Vector2(-0.5f, 0.92f), 0.035f, s * 0.085f, 0.01f), frameM);
                    // Пласкі пластини маятника.
                    kit.Add(FlatBar(new Vector2(-0.05f, 0.55f), new Vector2(-half, R), 0.085f, s * 0.088f, 0.014f), frameM);
                    kit.Add(Geo.Cylinder(new Vector3(s * 0.08f, R, -half), new Vector3(s * 0.11f, R, -half), 0.022f, 10), engineMat); // вісь
                }
                // Мотор зі сріблястою кришкою, ремінь до задньої зірки.
                kit.Add(Geo.Cylinder(new Vector3(-0.09f, 0.5f, -0.02f), new Vector3(0.09f, 0.5f, -0.02f), 0.115f, 24), batteryMat);
                kit.Add(Geo.Cylinder(new Vector3(0.09f, 0.5f, -0.02f), new Vector3(0.105f, 0.5f, -0.02f), 0.09f, 22), style.stealth ? bikeDark : engineMat);
                kit.Add(Geo.Cylinder(new Vector3(0.1f, R, -half), new Vector3(0.112f, R, -half), 0.1f, 24), style.stealth ? bikeDark : engineMat);
                kit.Add(Geo.Tube(new[] { new Vector3(0.108f, 0.58f, -0.02f), new Vector3(0.108f, 0.45f, -half) }, new[] { 0.008f, 0.008f }, 6), bikeDark);
                kit.Add(Geo.Tube(new[] { new Vector3(0.108f, 0.42f, -0.02f), new Vector3(0.108f, 0.25f, -half) }, new[] { 0.008f, 0.008f }, 6), bikeDark);
                // Кришка зверху (між кермом і сидінням).
                var cover = new List<Vector2> { new Vector2(0.31f, 0.99f), new Vector2(0.18f, 1.03f), new Vector2(-0.12f, 1.0f), new Vector2(-0.16f, 0.95f), new Vector2(0.0f, 0.9f), new Vector2(0.27f, 0.9f) };
                kit.Add(Geo.Extrude(cover, 0.1f, 0.025f), bodyMat);
            }

            // Підніжки.
            foreach (int s in new[] { -1, 1 })
                kit.Add(Geo.Cylinder(new Vector3(s * 0.1f, 0.46f, -0.03f), new Vector3(s * 0.21f, 0.46f, -0.03f), 0.017f, 8), bikeDark);

            // Довге пласке сидіння, бічні щитки, задране заднє крило з номерною рамкою.
            var seat = new List<Vector2> { new Vector2(-0.06f, 1.0f), new Vector2(-0.2f, 1.04f), new Vector2(-0.66f, 1.05f), new Vector2(-0.84f, 1.03f), new Vector2(-0.84f, 0.985f), new Vector2(-0.12f, 0.955f) };
            kit.Add(Geo.Extrude(seat, 0.108f, 0.03f, y => Mathf.Clamp01((y - 1.0f) * 10f) * 0.015f), seatMat);
            foreach (int s in new[] { -1, 1 })
                kit.Add(Geo.Extrude(new List<Vector2> { new Vector2(-0.18f, 0.96f), new Vector2(-0.7f, 0.99f), new Vector2(-0.64f, 0.86f), new Vector2(-0.26f, 0.8f) },
                    0.007f, 0.005f, null, s * 0.104f), bodyMat);
            // Хвіст (заднє крило з номерною рамкою і ліхтарем) — окрема деталь на шарнірі: на високому вілі
            // він чіркає по асфальту, відгинається й іскрить (TailScrape).
            Vector3 hinge = new Vector3(0f, 0.965f, -0.66f);
            var tailKit = new MeshKit();
            var to = Geo.Offset(hinge);
            tailKit.Add(Geo.Extrude(new List<Vector2> { new Vector2(-0.64f, 0.99f), new Vector2(-1.04f, 1.11f), new Vector2(-1.08f, 1.1f), new Vector2(-0.68f, 0.94f) }, 0.075f, 0.01f,
                y => Mathf.Clamp01((y - 1.0f) * 6f) * 0.03f), to, bodyMat);
            tailKit.Add(Geo.Extrude(Geo.RoundRect(-0.99f, 0.86f, -0.92f, 1.03f, 0.02f), 0.085f, 0.008f), to, bikeDark);
            tailKit.Add(Geo.Ellipsoid(new Vector3(0f, 1.06f, -0.97f), new Vector3(0.035f, 0.012f, 0.02f), 8), to, taillight);
            var tailGo = Part("Tail", model, hinge);
            tailKit.Attach(tailGo, name + "_Tail");

            // Переднє крило: довге, мотокросове, тягнеться вперед.
            var fender = new List<Vector2>();
            float f0 = style.tallFender ? 15f : 40f, f1 = 140f;
            for (int i = 0; i <= 12; i++)
            {
                float a = Mathf.Lerp(f0, f1, i / 12f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(half + Mathf.Cos(a) * (R + 0.07f), R + Mathf.Sin(a) * (R + 0.07f)));
            }
            for (int i = 12; i >= 0; i--)
            {
                float a = Mathf.Lerp(f0, f1, i / 12f) * Mathf.Deg2Rad;
                fender.Add(new Vector2(half + Mathf.Cos(a) * (R + 0.045f), R + Mathf.Sin(a) * (R + 0.045f)));
            }
            steerKit.Add(Geo.Extrude(fender, 0.07f, 0.008f, y => Mathf.Clamp01((y - (R + 0.3f)) * 3f) * 0.012f), so, bodyMat);

            // Перевернута вилка: товсті верхні труби (золото/хром), тонкі чорні ноги, траверси.
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 top = new Vector3(s * 0.085f, 1.06f, 0.285f), axle = new Vector3(s * 0.085f, R, half);
                steerKit.Add(Geo.Cylinder(top, Vector3.Lerp(top, axle, 0.58f), 0.036f, 14), so, style.fork ?? chrome);
                steerKit.Add(Geo.Cylinder(Vector3.Lerp(top, axle, 0.5f), axle + Vector3.up * 0.03f, 0.023f, 12), so, bikeDark);
                steerKit.Add(Geo.Ellipsoid(axle, new Vector3(0.022f, 0.05f, 0.038f), 8), so, bikeDark);
                steerKit.Add(Geo.Cylinder(new Vector3(s * 0.22f, 1.155f, 0.345f), new Vector3(s * 0.3f, 1.145f, 0.425f), 0.005f, 5), so, engineMat); // важіль
                steerKit.Add(Geo.Cylinder(new Vector3(s * 0.27f, 1.165f, 0.36f), new Vector3(s * 0.38f, 1.17f, 0.37f), 0.019f, 10), so, rubber);
                steerKit.Add(Geo.Cylinder(new Vector3(s * 0.05f, 1.075f, 0.29f), new Vector3(s * 0.05f, 1.13f, 0.31f), 0.014f, 8), so, bikeDark); // стійки керма
            }
            steerKit.Add(Geo.Extrude(Geo.RoundRect(0.22f, 1.04f, 0.35f, 1.075f, 0.015f), 0.13f, 0.006f), so, bikeDark);   // верхня траверса
            steerKit.Add(Geo.Extrude(Geo.RoundRect(0.26f, 0.88f, 0.39f, 0.915f, 0.015f), 0.125f, 0.006f), so, bikeDark);  // нижня траверса
            steerKit.Add(Geo.Tube(new[] { new Vector3(-0.38f, 1.17f, 0.37f), new Vector3(-0.2f, 1.145f, 0.335f), new Vector3(0f, 1.135f, 0.32f),
                new Vector3(0.2f, 1.145f, 0.335f), new Vector3(0.38f, 1.17f, 0.37f) }, new[] { 0.011f, 0.012f, 0.014f, 0.012f, 0.011f }, 8), so, bikeDark);
            steerKit.Add(Geo.Extrude(Geo.RoundRect(0.28f, 1.15f, 0.34f, 1.19f, 0.008f), 0.04f, 0.004f), so, bikeDark); // дисплей
            // Передня «номерна» панель з фарою.
            var plate = new List<Vector2> { new Vector2(0.39f, 1.1f), new Vector2(0.47f, 0.99f), new Vector2(0.45f, 0.82f), new Vector2(0.37f, 0.85f) };
            steerKit.Add(Geo.Extrude(plate, 0.1f, 0.012f, y => Mathf.Clamp01((y - 1.0f) * 5f) * 0.03f), so, bodyMat);
            steerKit.Add(Geo.Ellipsoid(new Vector3(0f, 0.95f, 0.47f), new Vector3(0.048f, 0.034f, 0.02f), 14), so, lensMat);

            // Задній амортизатор з пружиною.
            Vector3 shA = new Vector3(0f, 0.6f, -0.3f), shB = new Vector3(0f, 0.9f, -0.12f);
            kit.Add(Geo.Cylinder(shA, shB, 0.015f, 10), chrome);
            kit.Add(Geo.Cylinder(Vector3.Lerp(shA, shB, 0.78f), shB, 0.026f, 12), bikeDark);
            kit.Add(Geo.Spring(Vector3.Lerp(shA, shB, 0.12f), Vector3.Lerp(shA, shB, 0.75f), 0.032f, 0.006f), style.stealth ? springBlack : springMat);

            kit.Attach(Part("Body", model, Vector3.zero), name + "_Body");
            steerKit.Attach(steerGo, name + "_Steer");

            // Вершник сидить.
            var rider = Empty("Rider", model, Vector3.zero);
            var body = Empty("RiderBody", rider, Vector3.zero);
            BuildRider(body, new RiderPose
            {
                // Як на фото: сидить ближче до хвоста, корпус трохи відкинутий назад, руки майже прямі до керма.
                pelvis = new Vector3(0f, 1.07f, -0.36f), waist = new Vector3(0f, 1.22f, -0.34f), chest = new Vector3(0f, 1.4f, -0.29f),
                neck = new Vector3(0f, 1.58f, -0.22f), head = new Vector3(0f, 1.74f, -0.15f),
                hip = new Vector3(-0.11f, 1.06f, -0.33f), knee = new Vector3(-0.17f, 0.97f, 0.12f),
                ankle = new Vector3(-0.16f, 0.56f, -0.07f), toe = new Vector3(-0.16f, 0.48f, 0.07f),
                shoulder = new Vector3(-0.2f, 1.52f, -0.26f), elbow = new Vector3(-0.31f, 1.36f, 0.03f), wrist = new Vector3(-0.33f, 1.18f, 0.33f),
            });

            visual.rearWheel = rearWheel;
            visual.frontWheel = frontWheel;
            visual.rider = rider;
            visual.riderBody = body;
            visual.burnoutSmoke = BuildSmoke(model, new Vector3(0f, 0.15f, -half - 0.15f));
            AddSteer(visual, steerGo.transform, headTop - headBot, 34f);

            var scrape = visual.gameObject.AddComponent<TailScrape>();
            scrape.tail = tailGo.transform;
            scrape.contactPoints = new[]
            {
                new Vector3(0f, 0.135f, -0.42f), new Vector3(0f, 0.145f, -0.38f), new Vector3(0f, -0.025f, -0.02f),
                new Vector3(0f, -0.105f, -0.33f), new Vector3(0f, -0.105f, -0.26f), new Vector3(0f, 0.065f, -0.33f),
            };
            scrape.sparks = BuildSparks(model);
            var lightGo = new GameObject("SparkLight");
            lightGo.transform.SetParent(model, false);
            var sl = lightGo.AddComponent<Light>();
            sl.type = LightType.Point;
            sl.color = new Color(1f, 0.6f, 0.25f);
            sl.range = 3.5f;
            sl.intensity = 0f;
            sl.shadows = LightShadows.None;
            sl.enabled = false;
            scrape.sparkLight = sl;
            return visual;
        }

        /// <summary>Іскри з-під хвоста: яскраві розтягнуті «штрихи», що відскакують від асфальту й гаснуть.</summary>
        static ParticleSystem BuildSparks(Transform parent)
        {
            var go = new GameObject("TailSparks");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.5f, 0.12f));
            main.gravityModifier = 1.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.playOnAwake = true;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.03f;
            // Відскакують від землі.
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.dampen = 0.5f;
            col.bounce = 0.35f;
            col.lifetimeLoss = 0.25f;
            col.quality = ParticleSystemCollisionQuality.Low;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0.5f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterial = SparkMaterial();
            ps.Play();
            return ps;
        }

        /// <summary>Адитивний яскравий матеріал іскор (HDR — світиться в bloom).</summary>
        static Material SparkMaterial()
        {
            string path = $"{MaterialsDir}/Sparks.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            var tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (tex != null) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
            m.SetColor("_BaseColor", new Color(4f, 2.4f, 1f, 1f));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 2f); // адитивне
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_BLENDMODE_ADD");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Електросамокат: дека, складана кермова стійка, маленькі колеса; вершник стоїть.</summary>
        static VehicleVisual BuildScooterModel(string name, Transform pitchPivot, VehicleProfile p, Material bodyMat, bool dual)
        {
            var visual = ModelRoot(name, pitchPivot, p);
            var model = visual.transform;
            float R = p.wheelRadius, half = p.wheelbase * 0.5f;

            float ww = dual ? 1.7f : 1f, dw = dual ? 1.25f : 1f;
            var rearWheel = ScooterWheel("RearWheel", model, new Vector3(0f, R, -half), R, ww);
            var kit = new MeshKit();
            Vector3 barTop = new Vector3(0f, 1.05f, half - 0.08f);
            Vector3 neck = new Vector3(0f, R + 0.12f, half - 0.03f);
            // Кермова стійка з кермом, вилкою і переднім колесом повертається навколо своєї осі.
            var steerGo = Part("Steer", model, neck);
            var steerKit = new MeshKit();
            var so = Geo.Offset(neck);
            var frontWheel = ScooterWheel("FrontWheel", steerGo.transform, new Vector3(0f, R, half) - neck, R, ww);
            kit.Add(Geo.Extrude(Geo.RoundRect(-half + 0.08f, R + 0.01f, half - 0.12f, R + 0.07f, 0.03f), 0.085f * dw, 0.015f), bodyMat);
            kit.Add(Geo.Extrude(Geo.RoundRect(-half + 0.12f, R + 0.07f, half - 0.16f, R + 0.078f, 0.004f), 0.075f * dw, 0.003f), rubber);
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
            kit.Add(Geo.Extrude(fender, 0.04f * ww, 0.004f), bodyMat);
            // Стійка: від передньої вилки до керма, шарнир складання, кермо, ручки, дисплей, фара.
            kit.Add(Geo.Tube(new[] { new Vector3(0f, R + 0.06f, half - 0.16f), neck }, new[] { 0.025f, 0.025f }, 10), batteryMat);
            steerKit.Add(Geo.Cylinder(neck, barTop, dual ? 0.028f : 0.021f, 14), so, bodyMat);
            steerKit.Add(Geo.Ellipsoid(Vector3.Lerp(neck, barTop, 0.12f), new Vector3(0.035f, 0.04f, 0.035f), 10), so, batteryMat);
            foreach (int s in new[] { -1, 1 })
            {
                steerKit.Add(Geo.Cylinder(new Vector3(s * 0.03f, R, half), neck + new Vector3(s * 0.03f, 0f, 0f), 0.012f, 8), so, batteryMat);
                steerKit.Add(Geo.Cylinder(barTop + new Vector3(s * 0.19f, 0f, 0f), barTop + new Vector3(s * 0.28f, 0f, 0f), 0.017f, 10), so, rubber);
            }
            steerKit.Add(Geo.Cylinder(barTop + new Vector3(-0.27f, 0f, 0f), barTop + new Vector3(0.27f, 0f, 0f), 0.012f, 8), so, batteryMat);
            steerKit.Add(Geo.Extrude(Geo.RoundRect(barTop.z - 0.04f, barTop.y + 0.01f, barTop.z + 0.04f, barTop.y + 0.03f, 0.008f), 0.045f, 0.004f), so, bikeDark);
            steerKit.Add(Geo.Ellipsoid(Vector3.Lerp(neck, barTop, 0.75f) + new Vector3(0f, 0f, 0.028f), new Vector3(0.025f, 0.018f, 0.012f), 10), so, lensMat);
            if (dual)
            {
                // Двомоторний: пружинна підвіска на обох колесах, широке кермо з фарами.
                foreach (int s in new[] { -1, 1 })
                {
                    steerKit.Add(Geo.Spring(new Vector3(s * 0.05f, R + 0.02f, half - 0.02f), neck + new Vector3(s * 0.05f, -0.02f, 0f), 0.018f, 0.004f, 6), so, springMat);
                    kit.Add(Geo.Spring(new Vector3(s * 0.05f, R + 0.02f, -half + 0.02f), new Vector3(s * 0.05f, R + 0.1f, -half + 0.16f), 0.018f, 0.004f, 5), springMat);
                    steerKit.Add(Geo.Ellipsoid(barTop + new Vector3(s * 0.12f, -0.06f, 0.03f), new Vector3(0.022f, 0.018f, 0.012f), 10), so, lensMat);
                }
                steerKit.Add(Geo.Cylinder(new Vector3(-0.05f, R, half), new Vector3(0.05f, R, half), 0.05f, 16), so, batteryMat); // мотор у колесі
                kit.Add(Geo.Cylinder(new Vector3(-0.05f, R, -half), new Vector3(0.05f, R, -half), 0.05f, 16), batteryMat);
            }
            kit.Attach(Part("Body", model, Vector3.zero), name + "_Body");
            steerKit.Attach(steerGo, name + "_Steer");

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
            AddSteer(visual, steerGo.transform, barTop - neck, 38f);
            return visual;
        }

        // ================================================================ Пішоходи

        enum Outfit { Plain, Puffer, Hoodie }

        /// <summary>
        /// Людина. Корінь — на рівні ступень; Leg_*/Arm_* — шарніри в стегнах і плечах (їх гойдає анімація ходьби).
        /// Одяг: Plain — проста кофта; Puffer — стьобаний пуховик (skirt — довгий, до колін); Hoodie — худі (print — павутина на спині).
        /// phone — права рука тримає телефон перед собою. Повертає шарніри ніг і рук.
        /// </summary>
        static (Transform legL, Transform legR, Transform armL, Transform armR) BuildPerson(Transform body, Material shirt, Material pantsMat,
            Material skin, Material hair, Material shoes, bool longHair, bool skirt, Outfit outfit = Outfit.Plain, bool phone = false,
            bool beanie = false, bool hood = false, bool print = false, bool backpack = false, bool pockets = false, bool filming = false,
            bool hoodUp = false)
        {
            var kit = new MeshKit();
            Vector3 pelvis = new Vector3(0f, 0.96f, 0f), chest = new Vector3(0f, 1.3f, 0.01f), neck = new Vector3(0f, 1.5f, 0f), head = new Vector3(0f, 1.66f, 0.02f);
            bool longCoat = outfit == Outfit.Puffer && skirt;
            bool dress = outfit == Outfit.Plain && skirt;
            kit.Add(Geo.Ellipsoid(pelvis, new Vector3(0.16f, 0.11f, 0.12f), 14), pantsMat);
            if (outfit == Outfit.Puffer)
            {
                // Стьобаний пуховик: «валики» — товщі й тонші кільця по черзі.
                float hem = longCoat ? 0.6f : 0.84f;
                const int n = 11;
                var path = new Vector3[n];
                var rad = new float[n];
                for (int k = 0; k < n; k++)
                {
                    float y = Mathf.Lerp(hem, 1.45f, k / (float)(n - 1));
                    path[k] = new Vector3(0f, y, y > 1.1f ? 0.01f : 0f);
                    float baseR = y < 1.12f ? Mathf.Lerp(longCoat ? 0.185f : 0.165f, 0.158f, Mathf.InverseLerp(hem, 1.12f, y))
                        : y < 1.32f ? Mathf.Lerp(0.158f, 0.175f, Mathf.InverseLerp(1.12f, 1.32f, y))
                        : Mathf.Lerp(0.175f, 0.14f, Mathf.InverseLerp(1.32f, 1.45f, y));
                    rad[k] = baseR + (k % 2 == 1 ? 0.012f : 0f);
                }
                kit.Add(Geo.Tube(path, rad, 20, true, 1.27f, 0.84f, Vector3.forward), shirt);
                // Високий комір і блискавка.
                kit.Add(Geo.Tube(new[] { new Vector3(0f, 1.42f, 0f), new Vector3(0f, 1.57f, 0.005f) }, new[] { 0.088f, 0.075f }, 16, false), shirt);
                kit.Add(Geo.Tube(new[] { new Vector3(0f, hem + 0.02f, 0.14f), new Vector3(0f, 1.12f, 0.148f), new Vector3(0f, 1.3f, 0.157f), new Vector3(0f, 1.52f, 0.083f) },
                    new[] { 0.005f, 0.005f, 0.005f, 0.005f }, 6, true), phoneMat);
                if (hood) kit.Add(Geo.Ellipsoid(new Vector3(0f, 1.47f, -0.13f), new Vector3(0.13f, 0.09f, 0.06f), 14), shirt);
            }
            else if (outfit == Outfit.Hoodie)
            {
                var path = new[] { pelvis + Vector3.up * 0.0f, new Vector3(0f, 1.12f, 0f), chest, neck - Vector3.up * 0.05f };
                AddHoodie(kit, Matrix4x4.identity, path, new[] { 0.152f, 0.138f, 0.158f, 0.132f }, print, shirt);
            }
            else
            {
                kit.Add(Geo.Tube(new[] { pelvis + Vector3.up * 0.04f, new Vector3(0f, 1.12f, 0f), chest, neck - Vector3.up * 0.05f },
                    new[] { 0.14f, 0.125f, 0.15f, 0.13f }, 16, true, 1.3f, 0.75f, Vector3.forward), shirt);
                if (dress) kit.Add(Geo.Tube(new[] { pelvis + Vector3.up * 0.04f, pelvis + Vector3.down * 0.35f }, new[] { 0.16f, 0.22f }, 16, false, 1f, 0.8f, Vector3.forward), pantsMat);
            }
            kit.Add(Geo.Tube(new[] { neck - Vector3.up * 0.06f, neck + Vector3.up * 0.08f }, new[] { 0.055f, 0.05f }, 10), skin);
            // Голова: череп, щелепа, ніс, вуха, брови.
            kit.Add(Geo.Ellipsoid(head, new Vector3(0.088f, 0.112f, 0.102f), 18), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0f, -0.055f, 0.012f), new Vector3(0.066f, 0.05f, 0.07f), 14), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0f, -0.01f, 0.102f), new Vector3(0.015f, 0.024f, 0.021f), 8), skin); // ніс
            kit.Add(Geo.Ellipsoid(head + new Vector3(-0.088f, 0f, 0f), new Vector3(0.012f, 0.03f, 0.02f), 6), skin);
            kit.Add(Geo.Ellipsoid(head + new Vector3(0.088f, 0f, 0f), new Vector3(0.012f, 0.03f, 0.02f), 6), skin);
            foreach (float bx in new[] { -0.035f, 0.035f })
                kit.Add(Geo.Ellipsoid(head + new Vector3(bx, 0.03f, 0.092f), new Vector3(0.02f, 0.005f, 0.007f), 6), hair);
            if (beanie)
            {
                kit.Add(Geo.Ellipsoid(head + new Vector3(0f, 0.045f, -0.008f), new Vector3(0.099f, 0.098f, 0.11f), 16), beanieMat);
                kit.Add(Geo.Tube(new[] { head + new Vector3(0f, 0.025f, -0.01f), head + new Vector3(0f, 0.06f, -0.015f) }, new[] { 0.104f, 0.102f }, 18, false, 1f, 1.08f, Vector3.forward), beanieMat);
            }
            else kit.Add(Geo.Ellipsoid(head + new Vector3(0f, 0.035f, -0.012f), new Vector3(0.096f, 0.094f, 0.107f), 14), hair);
            if (longHair) kit.Add(Geo.Ellipsoid(head + new Vector3(0f, -0.08f, -0.06f), new Vector3(0.09f, 0.14f, 0.06f), 12), hair);
            if (hoodUp)
            {
                // Капюшон на голові: оболонка трохи більша за голову, обличчя видно спереду.
                kit.Add(Geo.Ellipsoid(head + new Vector3(0f, 0.025f, -0.035f), new Vector3(0.108f, 0.128f, 0.118f), 16), shirt);
                kit.Add(Geo.Tube(new[] { head + new Vector3(-0.09f, -0.09f, 0.04f), head + new Vector3(-0.1f, 0.04f, 0.07f), head + new Vector3(0f, 0.12f, 0.06f),
                    head + new Vector3(0.1f, 0.04f, 0.07f), head + new Vector3(0.09f, -0.09f, 0.04f) }, new[] { 0.018f, 0.02f, 0.02f, 0.02f, 0.018f }, 8), shirt);
            }
            if (backpack)
            {
                // Рюкзак на спині і лямки через плечі.
                var bag = Geo.RoundRect(-0.12f, 1.0f, 0.12f, 1.42f, 0.06f);
                var bagMesh = Geo.Extrude(bag, 0.075f, 0.035f);
                kit.Add(bagMesh, Matrix4x4.TRS(new Vector3(0f, 0f, -0.235f), Quaternion.Euler(0f, 90f, 0f), Vector3.one), backpackMat);
                kit.Add(Geo.Ellipsoid(new Vector3(0f, 1.1f, -0.32f), new Vector3(0.1f, 0.08f, 0.04f), 10), backpackMat); // передня кишеня
                foreach (float sx in new[] { -1f, 1f })
                    kit.Add(Geo.Tube(new[] { new Vector3(sx * 0.1f, 1.4f, -0.16f), new Vector3(sx * 0.12f, 1.48f, -0.02f), new Vector3(sx * 0.12f, 1.42f, 0.13f),
                        new Vector3(sx * 0.11f, 1.2f, 0.16f), new Vector3(sx * 0.12f, 1.05f, -0.12f) }, new[] { 0.014f, 0.014f, 0.014f, 0.014f, 0.014f }, 6, true, 1.8f, 0.6f), backpackMat);
            }
            kit.Attach(body.gameObject, "PersonBody");

            Transform Arm(int s)
            {
                bool holds = (phone || filming) && s > 0;
                bool inPocket = pockets && !holds;
                Vector3 sh = new Vector3(s * 0.2f, 1.45f, 0f), el = new Vector3(s * 0.23f, 1.17f, -0.01f), wr = new Vector3(s * 0.24f, 0.93f, 0.03f);
                if (outfit == Outfit.Puffer) { sh.x += s * 0.02f; el.x += s * 0.03f; wr.x += s * 0.02f; }
                if (holds && filming) { el = new Vector3(s * 0.24f, 1.3f, 0.2f); wr = new Vector3(s * 0.12f, 1.52f, 0.36f); }
                else if (holds) { el = new Vector3(s * 0.22f, 1.18f, 0.04f); wr = new Vector3(s * 0.1f, 1.23f, 0.27f); }
                else if (inPocket)
                {
                    // Руки в кишенях: лікоть трохи назовні, кисть схована в кишені.
                    float out0 = outfit == Outfit.Puffer ? 0.03f : 0f;
                    el = new Vector3(s * (0.27f + out0), 1.18f, -0.06f);
                    wr = outfit == Outfit.Hoodie ? new Vector3(s * 0.08f, 1.02f, 0.13f) : new Vector3(s * (0.17f + out0), 0.98f, 0.08f);
                }
                var go = Part(s < 0 ? "Arm_L" : "Arm_R", body, sh);
                var k = new MeshKit();
                var o = Geo.Offset(sh);
                Vector3 hd = (wr - el).normalized;
                if (outfit == Outfit.Puffer)
                {
                    var path = new[] { sh, Vector3.Lerp(sh, el, 0.33f), Vector3.Lerp(sh, el, 0.66f), el, Vector3.Lerp(el, wr, 0.33f), Vector3.Lerp(el, wr, 0.66f), wr - hd * 0.02f };
                    var rad = new[] { 0.068f, 0.072f, 0.064f, 0.066f, 0.056f, 0.058f, 0.05f };
                    k.Add(Geo.Tube(path, rad, 12, true, 1f, 1f, Vector3.forward), o, shirt);
                }
                else
                    k.Add(Geo.Tube(new[] { sh, el, wr }, new[] { 0.055f, 0.047f, 0.04f }, 10, true, 1f, 1f, Vector3.forward), o, shirt);
                if (holds)
                {
                    Vector3 hand = wr + hd * 0.05f;
                    k.Add(Geo.Ellipsoid(hand, new Vector3(0.03f, 0.04f, 0.055f), 8, Quaternion.LookRotation(hd)), o, skin);
                    Vector3 face = new Vector3(0f, 1.64f, 0.1f);
                    Vector3 pc = filming ? hand + new Vector3(-0.02f, 0.06f, 0.0f) : hand + new Vector3(0f, 0.035f, 0.02f);
                    Vector3 nrm = (face - pc).normalized;
                    Vector3 along = Vector3.ProjectOnPlane(hd + Vector3.left * 0.0f, nrm).normalized;
                    var q = Quaternion.LookRotation(along, nrm);
                    var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                    k.Add(Object.Instantiate(cube), o * Matrix4x4.TRS(pc, q, new Vector3(0.072f, 0.009f, 0.15f)), phoneMat);
                    k.Add(Object.Instantiate(cube), o * Matrix4x4.TRS(pc + nrm * 0.005f, q, new Vector3(0.064f, 0.002f, 0.136f)), phoneScreenMat);
                }
                else if (!inPocket)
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
                // Прямі джинси (трохи ширші внизу) і кросівки з підошвою.
                k.Add(Geo.Tube(new[] { hip, knee, ankle + Vector3.up * 0.035f }, new[] { 0.08f, 0.058f, 0.05f }, 12), o, dress ? skin : pantsMat);
                k.Add(Geo.Ellipsoid(ankle + new Vector3(0f, -0.022f, 0.045f), new Vector3(0.05f, 0.045f, 0.122f), 12), o, shoes);
                k.Add(Geo.Ellipsoid(ankle + new Vector3(0f, -0.07f, 0.045f), new Vector3(0.05f, 0.017f, 0.127f), 10), o, shoes == sneakerMat ? soleMat : shoes);
                k.Attach(go, "Leg");
                return go.transform;
            }

            return (Leg(-1), Leg(1), Arm(-1), Arm(1));
        }

        // ================================================================ Дерева

        static Mesh[] treeMeshes, treeLodMeshes;
        static Material[] treeMats;

        /// <summary>Дерево: вигнутий стовбур, гілки, крона з листяних «пучків» (картки з текстурою листя).</summary>
        static void EnsureTrees()
        {
            if (treeMeshes != null && treeMeshes[0] != null && treeLodMeshes != null && treeLodMeshes[0] != null) return;
            treeMeshes = new Mesh[3];
            treeLodMeshes = new Mesh[3];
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

                // Далека версія: простий стовбур і кілька великих листяних карток (у ~15 разів менше трикутників).
                var lod = new MeshKit();
                lod.Add(Geo.Tube(new[] { trunk[0], trunk[2] }, new[] { 0.2f, 0.11f }, 5, false), barkMat);
                var big = new List<Vector3>();
                for (int b = 0; b < 4; b++)
                {
                    float a = b / 4f * Mathf.PI * 2f;
                    big.Add(crownCenter + new Vector3(Mathf.Cos(a) * 1.1f, 0.3f + (b % 2) * 0.6f, Mathf.Sin(a) * 1.1f));
                }
                big.Add(crownCenter + Vector3.up * 1.2f);
                lod.Add(LeafCards(big, crownCenter, new System.Random(900 + v), 3, 3.2f), leafMat);
                treeLodMeshes[v] = SaveMesh(lod.Build("TreeLod" + v, out _), "TreeLod" + v);
            }
        }

        /// <summary>Пучки листя: схрещені картки; нормалі — від центру крони (м'яке «об'ємне» освітлення).</summary>
        static Mesh LeafCards(List<Vector3> clusters, Vector3 crownCenter, System.Random rng, int cardsPer = 10, float sizeMul = 1f)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            foreach (var c in clusters)
                for (int k = 0; k < cardsPer; k++)
                {
                    var rot = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f);
                    float size = (1.7f + (float)rng.NextDouble() * 0.9f) * sizeMul;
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
