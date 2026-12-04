using UnityEngine;

namespace Stunt
{
    /// <summary>Машина на трасі. Рухає її HighwayTraffic; тут — стан, колеса й клаксон.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class HighwayCar : MonoBehaviour
    {
        [Header("Старт (задає генератор)")]
        public int road;
        [Tooltip("+1 — від початку траси до кінця, −1 — навпаки.")]
        public int dir = 1;
        [Tooltip("0 — ліва (швидка) смуга, 1 — права.")]
        public int slot = 1;
        public float s;
        [Tooltip("Бажана швидкість, м/с.")]
        public float cruise = 27f;

        [Header("Модель")]
        public float length = 4.4f;
        public Transform[] wheels;
        public float wheelRadius = 0.33f;

        [System.NonSerialized] public float speed, offset, targetOffset, laneTimer;
        public bool Active { get; private set; } = true;

        Rigidbody rb;
        AudioSource horn;
        float honkCooldown, wheelAngle;

        public void Init(HighwayTraffic t)
        {
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            offset = targetOffset = dir * t.LaneOffset(slot);
            speed = cruise * 0.9f;
            laneTimer = Random.Range(0f, 3f);
            horn = gameObject.AddComponent<AudioSource>();
            horn.clip = TrafficSystem.HonkClip;
            horn.spatialBlend = 1f;
            horn.minDistance = 5f;
            horn.maxDistance = 90f;
            horn.volume = 0.8f;
            horn.playOnAwake = false;
        }

        public void SetActive(bool on)
        {
            Active = on;
            gameObject.SetActive(on);
        }

        public void Move(Vector3 pos, Quaternion rot, bool teleport)
        {
            if (teleport)
            {
                transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
            }
            else
            {
                rb.MovePosition(pos);
                rb.MoveRotation(rot);
            }
        }

        public void Honk()
        {
            if (honkCooldown > Time.time || horn == null || !gameObject.activeInHierarchy) return;
            horn.pitch = Random.Range(0.85f, 1.05f);
            horn.Play();
            honkCooldown = Time.time + Random.Range(2.5f, 4.5f);
        }

        void Update()
        {
            if (wheels == null) return;
            wheelAngle += speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
            foreach (var w in wheels)
                if (w != null) w.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f);
        }
    }
}
