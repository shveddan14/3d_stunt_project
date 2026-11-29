using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Stunt
{
    /// <summary>Стан байка, що летить мережею ~20 разів на секунду.</summary>
    public struct BikeNetState : INetworkSerializeByMemcpy
    {
        public Vector3 position;
        public Quaternion rotation;   // корінь байка (під час падіння — будь-яка орієнтація)
        public float pitch, roll, speed;
        public byte vehicle, paint, helmet, jacket;
        public byte flags;            // 1 — впав, 2 — стоїть на підніжках
        public float time;            // час відправника (для інтерполяції)
    }

    /// <summary>
    /// Гравець у мультиплеєрі. Власник (той, хто їде) щокадру читає свій справжній WheelieBike і відправляє
    /// стан; у інших цей стан показується «примарним» байком: копія моделі транспорту з кольорами гравця,
    /// рухається плавно (на 120 мс позаду, з інтерполяцією між знімками). Зіткнень між гравцями немає.
    /// </summary>
    public class NetRider : NetworkBehaviour
    {
        public static readonly List<NetRider> All = new List<NetRider>();

        readonly NetworkVariable<BikeNetState> state = new NetworkVariable<BikeNetState>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<FixedString64Bytes> nick = new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<int> score = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<FixedString64Bytes> trick = new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public string Nick => nick.Value.ToString();
        public int Score => score.Value;
        public string Trick => trick.Value.ToString();
        public Vector3 HeadPosition => visualRoot != null ? visualRoot.position + Vector3.up * 2.1f : transform.position;
        public bool Visible { get; private set; }

        WheelieBike bike;
        WheelieScoring scoring;
        float sendTimer;

        // Примарний байк (лише в інших гравців).
        Transform visualRoot, roll, pitchPivot;
        GameObject[] ghosts;
        VehicleVisual[] ghostVisuals;
        Vector3[] pitchRest;
        float[] wheelbases;
        int shownVehicle = -1;
        Renderer[] ghostRenderers;
        readonly List<BikeNetState> buffer = new List<BikeNetState>();
        float clockOffset;
        bool clockSet;
        float wheelAngle;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            bike = FindFirstObjectByType<WheelieBike>();
            scoring = bike != null ? bike.GetComponent<WheelieScoring>() : null;
            if (IsOwner)
            {
                var acc = Accounts.Instance;
                string me = Trunc(acc != null ? acc.DisplayName : "", 20);
                nick.Value = new FixedString64Bytes(me.Length > 0 ? me : "Гравець");
                Debug.Log($"[Net] Я в грі як «{Nick}»");
            }
            else
            {
                BuildGhost();
                state.OnValueChanged += OnState;
                if (state.Value.time > 0f) OnState(default, state.Value);
                Debug.Log($"[Net] Приєднався гравець «{Nick}»");
            }
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            state.OnValueChanged -= OnState;
            if (visualRoot != null) Destroy(visualRoot.gameObject);
        }

        static string Trunc(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length > n ? s.Substring(0, n) : s;

        // ------------------------------------------------------------ Власник: відправка

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) SendState();
            else Render();
        }

        void SendState()
        {
            if (bike == null) return;
            sendTimer += Time.unscaledDeltaTime;
            if (sendTimer < 0.05f) return;
            sendTimer = 0f;
            float r = bike.rollPivot != null ? bike.rollPivot.localEulerAngles.z : 0f;
            if (r > 180f) r -= 360f;
            state.Value = new BikeNetState
            {
                position = bike.transform.position,
                rotation = bike.transform.rotation,
                pitch = bike.State == BikeState.Riding ? (bike.ShowcasePitch >= 0f ? 0f : bike.Pitch) : 0f,
                roll = r,
                speed = bike.Speed,
                vehicle = (byte)Mathf.Max(0, bike.CurrentVehicle),
                paint = (byte)Progress.Paint,
                helmet = (byte)Progress.Helmet,
                jacket = (byte)Progress.Jacket,
                flags = (byte)((bike.State == BikeState.Crashed ? 1 : 0) | (bike.Standing ? 2 : 0)),
                time = Time.unscaledTime,
            };
            if (scoring != null)
            {
                if (score.Value != scoring.TotalScore) score.Value = scoring.TotalScore;
                string t = scoring.ComboActive ? (scoring.Multiplier > 1 ? $"×{scoring.Multiplier} " : "") + WheelieScoring.TrickName(scoring.CurrentTrick) : "";
                if (scoring.CurrentTrick == global::Stunt.Trick.None && !scoring.ComboActive) t = "";
                var ft = new FixedString64Bytes(Trunc(t, 30));
                if (!trick.Value.Equals(ft)) trick.Value = ft;
            }
        }

        // ------------------------------------------------------------ Інші: показ

        void OnState(BikeNetState prev, BikeNetState next)
        {
            // Годинник відправника → наш: беремо найменший зсув (найшвидший пакет).
            float offset = Time.unscaledTime - next.time;
            if (!clockSet || offset < clockOffset) { clockOffset = offset; clockSet = true; }
            clockOffset += 0.0005f; // повільно «відпускаємо», якщо мережа стала повільнішою
            buffer.Add(next);
            if (buffer.Count > 30) buffer.RemoveAt(0);
        }

        void Render()
        {
            if (visualRoot == null || buffer.Count == 0) return;
            float renderTime = Time.unscaledTime - clockOffset - 0.12f;
            BikeNetState a = buffer[0], b = buffer[buffer.Count - 1];
            for (int i = 0; i < buffer.Count - 1; i++)
                if (buffer[i].time <= renderTime && buffer[i + 1].time >= renderTime) { a = buffer[i]; b = buffer[i + 1]; break; }
            float t = b.time > a.time ? Mathf.Clamp01((renderTime - a.time) / (b.time - a.time)) : 1f;
            if (renderTime > b.time) a = b; // відстаємо — показуємо останній
            while (buffer.Count > 2 && buffer[1].time < renderTime - 0.5f) buffer.RemoveAt(0);

            // Телепорт (респавн, зміна локації) — без «пролітання» через місто.
            if ((b.position - a.position).sqrMagnitude > 25f * 25f) t = 1f;
            var p = Vector3.Lerp(a.position, b.position, t);
            var rot = Quaternion.Slerp(a.rotation, b.rotation, t);
            visualRoot.SetPositionAndRotation(p, rot);
            ShowVehicle(b.vehicle, b);
            roll.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(a.roll, b.roll, t));

            int v = shownVehicle;
            float pitch = Mathf.Lerp(a.pitch, b.pitch, t);
            var pr = Quaternion.Euler(-pitch, 0f, 0f);
            pitchPivot.localRotation = pr;
            Vector3 toFront = new Vector3(0f, 0f, wheelbases[v]);
            pitchPivot.localPosition = pitch < 0f ? pitchRest[v] + toFront - pr * toFront : pitchRest[v];

            // Колеса крутяться зі швидкістю.
            var gv = ghostVisuals[v];
            wheelAngle += Mathf.Lerp(a.speed, b.speed, t) / 0.33f * Mathf.Rad2Deg * Time.deltaTime;
            if (gv.rearWheel != null) gv.rearWheel.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f);
            if (gv.frontWheel != null) gv.frontWheel.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f);

            Visible = false;
            foreach (var r in ghostRenderers) if (r != null && r.isVisible) { Visible = true; break; }
        }

        /// <summary>Примарний байк: копії моделей усіх транспортів з локального байка (без фізики й колайдерів).</summary>
        void BuildGhost()
        {
            if (bike == null || bike.vehicles == null) return;
            visualRoot = new GameObject($"Ghost_{OwnerClientId}").transform;
            roll = new GameObject("Roll").transform;
            roll.SetParent(visualRoot, false);
            pitchPivot = new GameObject("Pitch").transform;
            pitchPivot.SetParent(roll, false);
            int n = bike.vehicles.Length;
            ghosts = new GameObject[n];
            ghostVisuals = new VehicleVisual[n];
            pitchRest = new Vector3[n];
            wheelbases = new float[n];
            var renderers = new List<Renderer>();
            for (int i = 0; i < n; i++)
            {
                var slot = bike.vehicles[i];
                var src = slot.visual;
                var g = Instantiate(src.gameObject, pitchPivot, false);
                g.transform.localPosition = src.transform.localPosition;
                g.transform.localRotation = src.transform.localRotation;
                g.SetActive(false);
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var c in g.GetComponentsInChildren<Rigidbody>(true)) Destroy(c);
                foreach (var c in g.GetComponentsInChildren<RiderRagdoll>(true)) Destroy(c);
                foreach (var ps in g.GetComponentsInChildren<ParticleSystem>(true)) Destroy(ps.gameObject);
                ghosts[i] = g;
                ghostVisuals[i] = g.GetComponent<VehicleVisual>();
                pitchRest[i] = new Vector3(0f, slot.profile.wheelRadius, -slot.profile.wheelbase * 0.5f);
                wheelbases[i] = slot.profile.wheelbase;
                renderers.AddRange(g.GetComponentsInChildren<Renderer>(true));
            }
            ghostRenderers = renderers.ToArray();
            // Свої копії матеріалів фарби/шолома/куртки, щоб не перефарбувати власний байк.
            foreach (var r in ghostRenderers)
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                    if (mats[k] != null && Role(mats[k].name) != 0) { mats[k] = new Material(mats[k]) { name = mats[k].name }; }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>1 — фарба, 2 — шолом, 3 — куртка, 0 — інше (імена можуть мати суфікс копії).</summary>
        static int Role(string n)
        {
            if (n.StartsWith("BikeBody") || n.StartsWith("PitBikeBody") || n.StartsWith("ScooterBody")) return 1;
            if (n.StartsWith("Helmet")) return 2;
            if (n.StartsWith("RiderJacket")) return 3;
            return 0;
        }

        /// <summary>Заводський колір рами (як у генераторі сцени).</summary>
        static Color StockPaint(string n) =>
            n.StartsWith("PitBikeBody") ? new Color(0.85f, 0.1f, 0.12f) :
            n.StartsWith("ScooterBody") ? new Color(0.1f, 0.65f, 0.62f) : new Color(0.95f, 0.45f, 0.08f);

        byte shownPaint = 255, shownHelmet = 255, shownJacket = 255;

        void ShowVehicle(int v, BikeNetState s)
        {
            v = Mathf.Clamp(v, 0, ghosts.Length - 1);
            if (v != shownVehicle)
            {
                for (int i = 0; i < ghosts.Length; i++) ghosts[i].SetActive(i == v);
                shownVehicle = v;
            }
            if (s.paint == shownPaint && s.helmet == shownHelmet && s.jacket == shownJacket) return;
            shownPaint = s.paint; shownHelmet = s.helmet; shownJacket = s.jacket;
            var baseColor = Shader.PropertyToID("_BaseColor");
            foreach (var r in ghostRenderers)
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    switch (Role(m.name))
                    {
                        case 1:
                            m.SetColor(baseColor, s.paint > 0 && s.paint < Progress.Paints.Length ? Progress.Paints[s.paint].color : StockPaint(m.name));
                            break;
                        case 2:
                            if (s.helmet < Progress.Helmets.Length) m.SetColor(baseColor, Progress.Helmets[s.helmet].color);
                            break;
                        case 3:
                            if (s.jacket < Progress.Jackets.Length) m.SetColor(baseColor, Progress.Jackets[s.jacket].color);
                            break;
                    }
                }
        }
    }
}
