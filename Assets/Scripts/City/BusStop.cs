using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Зупинка міського транспорту: павільйон, люди, що чекають, і пересадка.
    /// Коли тролейбус/автобус зупиняється, частина пасажирів виходить і розходиться,
    /// а ті, хто чекав, ідуть до дверей і з'являються в салоні. Згодом на зупинку приходять нові люди.
    /// </summary>
    /// <summary>Тролейбус чи автобус, у який можна сісти на зупинці (міський або той, яким керує гравець).</summary>
    public interface ITransitVehicle
    {
        int PassengerCount { get; }
        int FreeSeats { get; }
        void AddPassenger();
        void RemovePassenger();
        Vector3 DoorWorld(int k);
    }

    public class BusStop : MonoBehaviour
    {
        [Tooltip("Ділянка дороги: від перехрестя (i, j) у напрямку dir (пласка сітка міста).")]
        public int i, j, dir;
        [Tooltip("Де зупиняється центр транспорту: відстань від початку смуги, м.")]
        public float along;
        [Tooltip("Люди зупинки (запас): частина чекає, решта з'являється, коли хтось виходить.")]
        public Transform[] people;
        [Tooltip("Місця, де стоять ті, хто чекає (у координатах зупинки).")]
        public Vector3[] spots;

        enum State { Hidden, Waiting, Boarding, Leaving }

        State[] state;
        Vector3[] target;
        ITransitVehicle[] boardingBus;
        Transform[] legL, legR;
        float[] phase;
        float respawn;
        const float WalkSpeed = 1.4f;

        /// <summary>Хтось ще йде до дверей — транспорт чекає.</summary>
        public bool Busy
        {
            get
            {
                if (state == null) return false;
                foreach (var s in state) if (s == State.Boarding) return true;
                return false;
            }
        }

        void Awake()
        {
            int n = people != null ? people.Length : 0;
            state = new State[n];
            target = new Vector3[n];
            boardingBus = new ITransitVehicle[n];
            legL = new Transform[n];
            legR = new Transform[n];
            phase = new float[n];
            for (int k = 0; k < n; k++)
            {
                var p = people[k];
                if (p == null) continue;
                var body = p.Find("Body");
                if (body != null) { legL[k] = body.Find("Leg_L"); legR[k] = body.Find("Leg_R"); }
                state[k] = p.gameObject.activeSelf ? State.Waiting : State.Hidden;
                phase[k] = Random.value * 10f;
            }
            respawn = Random.Range(8f, 20f);
        }

        /// <summary>Транспорт став біля зупинки: висадка і посадка.</summary>
        public void Arrive(ITransitVehicle bus) => Arrive(bus, out _, out _);

        /// <summary>Висадка й посадка; повертає, скільки людей вийшло і скільки йде до дверей.</summary>
        public void Arrive(ITransitVehicle bus, out int alighted, out int boarding)
        {
            alighted = boarding = 0;
            if (state == null) return;
            // Виходять: з'являються біля дверей і розходяться тротуаром.
            int leave = Mathf.Min(bus.PassengerCount, Random.Range(0, 4));
            for (int n = 0; n < leave; n++)
            {
                int k = Find(State.Hidden);
                if (k < 0) break;
                bus.RemovePassenger();
                var p = people[k];
                Vector3 door = bus.DoorWorld(n);
                p.position = door;
                float side = Random.value < 0.5f ? -1f : 1f;
                target[k] = transform.position + transform.right * side * Random.Range(7f, 12f) + transform.forward * Random.Range(-0.5f, 0.8f);
                state[k] = State.Leaving;
                p.gameObject.SetActive(true);
                alighted++;
            }
            // Заходять ті, хто чекав (поки є місця).
            int room = bus.FreeSeats;
            for (int k = 0; k < people.Length && room > 0; k++)
            {
                if (state[k] != State.Waiting) continue;
                state[k] = State.Boarding;
                boardingBus[k] = bus;
                target[k] = bus.DoorWorld(0);
                room--;
                boarding++;
            }
        }

        /// <summary>Скільки людей зараз чекає на зупинці.</summary>
        public int WaitingCount
        {
            get
            {
                int n = 0;
                if (state != null) foreach (var s in state) if (s == State.Waiting) n++;
                return n;
            }
        }

        /// <summary>Транспорт поїхав, не дочекавшись: ті, хто йшов до дверей, лишаються чекати.</summary>
        public void Depart(ITransitVehicle bus)
        {
            if (state == null) return;
            for (int k = 0; k < state.Length; k++)
                if (state[k] == State.Boarding && boardingBus[k] == bus)
                {
                    state[k] = State.Waiting;
                    boardingBus[k] = null;
                }
        }

        int Find(State s)
        {
            for (int k = 0; k < state.Length; k++) if (state[k] == s && people[k] != null) return k;
            return -1;
        }

        void Update()
        {
            if (state == null) return;
            float dt = Time.deltaTime;

            // Нові люди приходять на зупинку.
            respawn -= dt;
            if (respawn <= 0f)
            {
                respawn = Random.Range(10f, 28f);
                int waiting = 0;
                foreach (var s in state) if (s == State.Waiting) waiting++;
                int k = Find(State.Hidden);
                if (k >= 0 && waiting < spots.Length)
                {
                    var p = people[k];
                    p.localPosition = spots[waiting % spots.Length];
                    p.localRotation = Quaternion.identity;
                    state[k] = State.Waiting;
                    p.gameObject.SetActive(true);
                }
            }

            for (int k = 0; k < state.Length; k++)
            {
                var p = people[k];
                if (p == null || (state[k] != State.Boarding && state[k] != State.Leaving)) { Legs(k, 0f, dt); continue; }
                if (state[k] == State.Boarding && boardingBus[k] != null) target[k] = boardingBus[k].DoorWorld(0);
                Vector3 to = target[k] - p.position;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                float step = WalkSpeed * dt;
                if (flat.magnitude <= step + 0.05f)
                {
                    // Дійшов: зайшов у салон або пішов далі (зникає).
                    if (state[k] == State.Boarding && boardingBus[k] != null) boardingBus[k].AddPassenger();
                    boardingBus[k] = null;
                    state[k] = State.Hidden;
                    p.gameObject.SetActive(false);
                    continue;
                }
                Vector3 dirv = flat.normalized;
                p.position += dirv * step + Vector3.up * Mathf.Clamp(to.y, -step, step);
                p.rotation = Quaternion.RotateTowards(p.rotation, Quaternion.LookRotation(dirv), 540f * dt);
                Legs(k, 1f, dt);
            }
        }

        void Legs(int k, float amount, float dt)
        {
            if (legL[k] == null || legR[k] == null) return;
            phase[k] += dt * 7f * amount;
            float a = Mathf.Sin(phase[k]) * 28f * amount;
            legL[k].localRotation = Quaternion.Euler(a, 0f, 0f);
            legR[k].localRotation = Quaternion.Euler(-a, 0f, 0f);
        }
    }
}
