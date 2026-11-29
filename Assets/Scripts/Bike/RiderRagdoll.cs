using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Перетворює вершника з простих форм на регдол при падінні: кожна частина тіла отримує
    /// Rigidbody і колайдер, а суглоби з'єднують її з батьківською частиною (голова й руки — з тулубом,
    /// гомілки — зі стегнами). Після респавну все прибирається, і вершник сідає назад.
    ///
    /// Частини шукаються за іменами з генератора сцени: Torso, Helmet, Visor, Arm_*, Thigh_*, Shin_*, Leg_*.
    /// </summary>
    public class RiderRagdoll : MonoBehaviour
    {
        [Tooltip("Контейнер частин тіла (RiderBody).")]
        public Transform bodyRoot;
        public float totalMass = 70f;

        struct Pose
        {
            public Transform t;
            public Transform parent;
            public Vector3 pos;
            public Quaternion rot;
        }

        readonly List<Pose> poses = new List<Pose>();
        readonly List<Component> added = new List<Component>();
        public bool Active { get; private set; }

        static readonly Dictionary<string, float> MassShare = new Dictionary<string, float>
        {
            { "Torso", 0.45f }, { "Helmet", 0.08f }, { "Visor", 0.01f },
            { "Arm_L", 0.05f }, { "Arm_R", 0.05f },
            { "Thigh_L", 0.1f }, { "Thigh_R", 0.1f }, { "Shin_L", 0.06f }, { "Shin_R", 0.06f },
            { "Leg_L", 0.16f }, { "Leg_R", 0.16f },
        };

        void Awake()
        {
            if (bodyRoot == null) bodyRoot = transform;
        }

        /// <summary>Розсипати вершника. velocity — стартова швидкість, spin — обертання (рад/с).</summary>
        public void Activate(Vector3 velocity, Vector3 spin, Collider ignore)
        {
            if (Active) return;
            Active = true;
            poses.Clear();
            added.Clear();

            var parts = new Dictionary<string, Transform>();
            foreach (Transform child in bodyRoot)
                if (MassShare.ContainsKey(child.name)) parts[child.name] = child;
            if (!parts.TryGetValue("Torso", out var torso)) return;

            // Частини стають сусідами в корені вершника: кожна — окремий Rigidbody у світі.
            var bodies = new Dictionary<string, Rigidbody>();
            foreach (var kv in parts)
            {
                var t = kv.Value;
                poses.Add(new Pose { t = t, parent = t.parent, pos = t.localPosition, rot = t.localRotation });

                Collider col = t.name == "Helmet"
                    ? t.gameObject.AddComponent<SphereCollider>()
                    : (Collider)t.gameObject.AddComponent<BoxCollider>();
                added.Add(col);
                if (ignore != null) Physics.IgnoreCollision(col, ignore);

                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = totalMass * MassShare[t.name];
                rb.linearDamping = 0.05f;
                rb.angularDamping = 0.5f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.linearVelocity = velocity;
                rb.angularVelocity = spin;
                added.Add(rb);
                bodies[t.name] = rb;
            }

            foreach (var kv in bodies)
            {
                string name = kv.Key;
                if (name == "Torso") continue;
                string parentName = name switch
                {
                    "Visor" => "Helmet",
                    "Shin_L" => bodies.ContainsKey("Thigh_L") ? "Thigh_L" : "Torso",
                    "Shin_R" => bodies.ContainsKey("Thigh_R") ? "Thigh_R" : "Torso",
                    _ => "Torso",
                };
                if (!bodies.TryGetValue(parentName, out var parentRb)) continue;

                if (name == "Visor")
                {
                    var fixedJoint = kv.Value.gameObject.AddComponent<FixedJoint>();
                    fixedJoint.connectedBody = parentRb;
                    added.Add(fixedJoint);
                    continue;
                }

                var joint = kv.Value.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parentRb;
                joint.anchor = AnchorTowards(kv.Value.transform, parentRb.transform.position);
                joint.axis = Vector3.right;
                joint.swingAxis = Vector3.up;
                joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
                joint.highTwistLimit = new SoftJointLimit { limit = 30f };
                joint.swing1Limit = new SoftJointLimit { limit = 45f };
                joint.swing2Limit = new SoftJointLimit { limit = 30f };
                joint.enableProjection = true;
                added.Add(joint);
            }
        }

        /// <summary>Точка частини (в її локальних координатах), найближча до батька: там суглоб.</summary>
        static Vector3 AnchorTowards(Transform part, Vector3 parentWorld)
        {
            Vector3 local = part.InverseTransformPoint(parentWorld);
            // Детальна модель: суглоб — у точці її сітки, найближчій до батька.
            var mf = part.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && part.localScale == Vector3.one)
                return mf.sharedMesh.bounds.ClosestPoint(local);
            if (part.name == "Helmet") return new Vector3(0f, -0.5f, 0f);
            // Бруски витягнуті вздовж локальної Z: суглоб на тому кінці, що ближче до батька.
            return new Vector3(0f, 0f, local.z >= 0f ? 0.5f : -0.5f);
        }

        /// <summary>Прибрати фізику і повернути частини тіла на місце.</summary>
        public void Deactivate()
        {
            if (!Active) return;
            Active = false;
            // Спершу суглоби, потім тіла й колайдери. Зупиняємо тіла одразу, бо Destroy — в кінці кадру.
            foreach (var c in added)
                if (c is Joint) Destroy(c);
            foreach (var c in added)
            {
                if (c is Rigidbody rb)
                {
                    rb.isKinematic = true;
                    Destroy(rb);
                }
                else if (c is Collider col)
                {
                    col.enabled = false;
                    Destroy(col);
                }
            }
            added.Clear();
            foreach (var p in poses)
            {
                p.t.SetParent(p.parent, false);
                p.t.localPosition = p.pos;
                p.t.localRotation = p.rot;
            }
            poses.Clear();
        }
    }
}
