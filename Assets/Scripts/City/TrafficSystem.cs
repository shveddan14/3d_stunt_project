using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    public enum Signal { Green, Yellow, Red }

    /// <summary>
    /// Мозок міського трафіку. Місто — сітка перехресть nx × nz з кроком spacing; між сусідніми
    /// перехрестями двосмугова дорога. Рух правосторонній.
    /// Напрямки: 0 = північ (+Z), 1 = схід (+X), 2 = південь (−Z), 3 = захід (−X).
    ///
    /// Тут: геометрія смуг, цикл світлофорів (з різним зсувом на кожному перехресті), список машин
    /// і звук клаксона. Самі машини (TrafficCar) їздять за цими правилами.
    /// </summary>
    public class TrafficSystem : MonoBehaviour
    {
        public static TrafficSystem Instance { get; private set; }
        /// <summary>Усі міста світу.</summary>
        public static readonly List<TrafficSystem> All = new List<TrafficSystem>();

        [Header("Сон міста, коли гравець далеко")]
        public GameObject carsRoot, pedsRoot;
        [Tooltip("Далі цієї відстані від центру міста машини й пішоходи не рахуються (оптимізація).")]
        public float activeRadius = 520f;
        public bool IsActive { get; private set; } = true;

        [Header("Сітка доріг")]
        [Tooltip("Центр перехрестя (0, 0) — південно-західний кут міста.")]
        public Vector3 origin = new Vector3(-144f, 0f, 100f);
        public int nx = 5, nz = 5;
        public float spacing = 72f;
        public float roadWidth = 12f;
        [Tooltip("Відстань від осі дороги до центру смуги.")]
        public float laneOffset = 2.25f;

        [Header("Світлофори, с")]
        public float greenTime = 10f;
        public float yellowTime = 2f;
        public TrafficLightVisual[] lights;
        public Material redOn, redOff, yellowOn, yellowOff, greenOn, greenOff;

        [Header("Гравець")]
        public WheelieBike bike;

        [Header("Тротуари")]
        [Tooltip("Відстань доріжки пішоходів від краю бордюру.")]
        public float sidewalkInset = 2.2f;
        public const float CurbHeight = 0.15f;

        public readonly List<TrafficCar> cars = new List<TrafficCar>();
        public readonly List<Pedestrian> pedestrians = new List<Pedestrian>();
        public float Cycle => 2f * (greenTime + yellowTime);

        static AudioClip honkClip;

        void Awake()
        {
            if (Instance == null) Instance = this;
            All.Add(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (Instance == this) Instance = All.Count > 0 ? All[0] : null;
        }

        public Vector3 Center => (Node(0, 0) + Node(nx - 1, nz - 1)) * 0.5f;

        /// <summary>Гравець поруч — місто живе; далеко — машини й пішоходи вимкнені.</summary>
        void UpdateSleep()
        {
            if (bike == null) return;
            Vector3 d = bike.transform.position - Center;
            d.y = 0f;
            bool near = d.magnitude < activeRadius;
            if (near == IsActive) return;
            IsActive = near;
            if (carsRoot != null) carsRoot.SetActive(near);
            if (pedsRoot != null) pedsRoot.SetActive(near);
        }

        void Update()
        {
            UpdateSleep();
            if (lights == null || !IsActive) return;
            foreach (var l in lights)
            {
                if (l == null) continue;
                var s = SignalFor(l.i, l.j, l.dir);
                if (s == l.Shown) continue;
                l.Shown = s;
                if (l.red != null) l.red.sharedMaterial = s == Signal.Red ? redOn : redOff;
                if (l.yellow != null) l.yellow.sharedMaterial = s == Signal.Yellow ? yellowOn : yellowOff;
                if (l.green != null) l.green.sharedMaterial = s == Signal.Green ? greenOn : greenOff;
            }
        }

        // ------------------------------------------------------------ Геометрія

        public static Vector3 Dir(int d) => (d & 3) switch
        {
            0 => Vector3.forward,
            1 => Vector3.right,
            2 => Vector3.back,
            _ => Vector3.left,
        };

        /// <summary>Праворуч від напрямку руху.</summary>
        public static Vector3 Right(int d) => Dir(d + 1);

        public static void Step(int d, out int di, out int dj)
        {
            di = (d & 3) == 1 ? 1 : (d & 3) == 3 ? -1 : 0;
            dj = (d & 3) == 0 ? 1 : (d & 3) == 2 ? -1 : 0;
        }

        public Vector3 Node(int i, int j) => origin + new Vector3(i * spacing, 0f, j * spacing);
        public bool InGrid(int i, int j) => i >= 0 && j >= 0 && i < nx && j < nz;

        public bool HasRoad(int i, int j, int d)
        {
            Step(d, out int di, out int dj);
            return InGrid(i, j) && InGrid(i + di, j + dj);
        }

        /// <summary>Початок смуги, що виходить з перехрестя (i, j) у напрямку d.</summary>
        public Vector3 LaneStart(int i, int j, int d) => Node(i, j) + Dir(d) * (roadWidth * 0.5f) + Right(d) * laneOffset;

        /// <summary>Кінець смуги, що приходить у перехрестя (i, j) з напрямком d.</summary>
        public Vector3 LaneEnd(int i, int j, int d) => Node(i, j) - Dir(d) * (roadWidth * 0.5f) + Right(d) * laneOffset;

        /// <summary>Контрольна точка кривої Безьє для проїзду перехрестя з напрямку d у напрямок nd.</summary>
        public Vector3 TurnControl(int i, int j, int d, int nd)
        {
            Vector3 a = LaneEnd(i, j, d), b = LaneStart(i, j, nd);
            if (d == nd) return (a + b) * 0.5f;
            // Перетин продовження смуги входу і смуги виходу.
            Vector3 da = Dir(d), db = Dir(nd);
            float denom = da.x * db.z - da.z * db.x;
            if (Mathf.Abs(denom) < 1e-4f) return (a + b) * 0.5f;
            Vector3 ab = b - a;
            float t = (ab.x * db.z - ab.z * db.x) / denom;
            return a + da * t;
        }

        // ------------------------------------------------------------ Тротуари

        /// <summary>Квартал (bi, bj) лежить між перехрестями (bi, bj) і (bi + 1, bj + 1).</summary>
        public bool HasBlock(int bi, int bj) => bi >= 0 && bj >= 0 && bi < nx - 1 && bj < nz - 1;
        public Vector3 BlockCenter(int bi, int bj) => (Node(bi, bj) + Node(bi + 1, bj + 1)) * 0.5f;

        /// <summary>Кут доріжки навколо кварталу; sx, sz = ±1 — який саме кут.</summary>
        public Vector3 Corner(int bi, int bj, int sx, int sz)
        {
            float r = (spacing - roadWidth) * 0.5f - sidewalkInset;
            return BlockCenter(bi, bj) + new Vector3(sx * r, CurbHeight, sz * r);
        }

        // ------------------------------------------------------------ Світлофори

        float Offset(int i, int j) => ((i * 7 + j * 3) % 5) * (Cycle / 5f);

        /// <summary>Сигнал для машини, що під'їжджає до перехрестя (i, j) з напрямком d.</summary>
        public Signal SignalFor(int i, int j, int d)
        {
            float local = LocalTime(i, j, d);
            if (local < greenTime) return Signal.Green;
            if (local < greenTime + yellowTime) return Signal.Yellow;
            return Signal.Red;
        }

        /// <summary>Скільки ще секунд горітиме червоний для машин з напрямком d (0 — якщо не червоний).</summary>
        public float RedTimeLeft(int i, int j, int d)
        {
            float local = LocalTime(i, j, d);
            return local < greenTime + yellowTime ? 0f : Cycle - local;
        }

        float LocalTime(int i, int j, int d)
        {
            float t = Mathf.Repeat(Time.time + Offset(i, j), Cycle);
            bool northSouth = (d & 1) == 0;
            return northSouth ? t : Mathf.Repeat(t - (greenTime + yellowTime), Cycle);
        }

        // ------------------------------------------------------------ Звук

        /// <summary>Двотональний клаксон, згенерований кодом (без аудіофайлів).</summary>
        public static AudioClip HonkClip
        {
            get
            {
                if (honkClip != null) return honkClip;
                const int rate = 44100;
                int n = (int)(rate * 0.45f);
                var data = new float[n];
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)rate;
                    float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((0.45f - t) / 0.05f);
                    float s = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 415f * t)) * 0.5f
                              + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 523f * t)) * 0.5f;
                    data[k] = s * env * 0.25f;
                }
                honkClip = AudioClip.Create("Honk", n, 1, rate, false);
                honkClip.SetData(data, 0);
                return honkClip;
            }
        }
    }
}
