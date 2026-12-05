using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Заднє крило (хвіст) байка на шарнірі. Коли на високому вілі хвіст торкається асфальту,
    /// він відгинається вгору рівно настільки, щоб не провалитися в землю, а з місця дотику летять іскри
    /// (зі скреготом і помаранчевим відблиском). Відпустило — крило пружно повертається назад.
    /// </summary>
    public class TailScrape : MonoBehaviour
    {
        [Tooltip("Хвіст: шарнір у місці кріплення крила, гнеться навколо своєї осі X.")]
        public Transform tail;
        [Tooltip("Точки хвоста, що можуть торкнутися землі (у координатах tail).")]
        public Vector3[] contactPoints;
        public ParticleSystem sparks;
        public Light sparkLight;
        [Tooltip("Найбільший кут відгину, градусів.")]
        public float maxBend = 70f;

        WheelieBike bike;
        Rigidbody bikeRb;
        Quaternion restRot;
        float bend, sparkTimer;
        AudioSource scrape;
        readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake()
        {
            bike = GetComponentInParent<WheelieBike>();
            bikeRb = bike != null ? bike.GetComponent<Rigidbody>() : null;
            if (tail != null) restRot = tail.localRotation;
            scrape = gameObject.AddComponent<AudioSource>();
            scrape.clip = ScrapeClip;
            scrape.loop = true;
            scrape.spatialBlend = 1f;
            scrape.minDistance = 3f;
            scrape.maxDistance = 40f;
            scrape.volume = 0f;
            scrape.playOnAwake = false;
        }

        void OnDisable()
        {
            if (tail != null) tail.localRotation = restRot;
            bend = 0f;
            SetSparks(0f, Vector3.zero);
        }

        void LateUpdate()
        {
            if (tail == null || contactPoints == null || contactPoints.Length == 0) return;
            float dt = Time.deltaTime;

            // Скільки треба відігнути, щоб жодна точка хвоста не була під землею.
            float need = 0f;
            Vector3 contact = Vector3.zero;
            if (Penetration(0f, out _, out _) > 0f)
            {
                float lo = 0f, hi = maxBend;
                if (Penetration(hi, out _, out _) > 0f) need = hi;
                else
                {
                    for (int i = 0; i < 12; i++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        if (Penetration(mid, out _, out _) > 0f) lo = mid; else hi = mid;
                    }
                    need = hi;
                }
            }
            // Гнеться миттєво, назад повертається пружно.
            bend = need >= bend ? need : Mathf.Max(need, Mathf.Lerp(bend, 0f, 1f - Mathf.Exp(-12f * dt)));
            tail.localRotation = restRot * Quaternion.Euler(bend, 0f, 0f);

            // Торкається землі (або майже) — іскри, якщо байк їде.
            float pen = Penetration(bend + 0.5f, out contact, out bool touching);
            bool scraping = touching && pen > -0.03f;
            float speed = bike != null ? bike.Speed : 0f;
            float k = scraping ? Mathf.Clamp01((speed - 0.8f) / 8f) : 0f;
            SetSparks(k, contact);
            if (scrape != null)
            {
                scrape.volume = Mathf.MoveTowards(scrape.volume, k * 0.55f, 4f * dt);
                scrape.pitch = 0.8f + k * 0.6f;
                if (scrape.volume > 0.01f && !scrape.isPlaying) scrape.Play();
                else if (scrape.volume <= 0.01f && scrape.isPlaying) scrape.Stop();
            }
        }

        /// <summary>
        /// Наскільки найглибша точка хвоста (при відгині angle) під землею: &gt;0 — провалилась.
        /// contact — точка на землі під нею; touching — під хвостом є земля поблизу.
        /// </summary>
        float Penetration(float angle, out Vector3 contact, out bool touching)
        {
            Quaternion rot = (tail.parent != null ? tail.parent.rotation : Quaternion.identity) * restRot * Quaternion.Euler(angle, 0f, 0f);
            float worst = float.NegativeInfinity;
            contact = Vector3.zero;
            touching = false;
            Vector3 scale = tail.lossyScale;
            foreach (var lp in contactPoints)
            {
                Vector3 p = tail.position + rot * Vector3.Scale(lp, scale);
                if (!GroundBelow(p, out float gy)) continue;
                touching = true;
                float d = gy - p.y;
                if (d > worst)
                {
                    worst = d;
                    contact = new Vector3(p.x, gy + 0.01f, p.z);
                }
            }
            return touching ? worst : -1f;
        }

        bool GroundBelow(Vector3 p, out float y)
        {
            y = 0f;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.6f, Vector3.down, hits, 1.2f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (bikeRb != null && c.attachedRigidbody == bikeRb) continue;
                if (bike != null && c.transform.IsChildOf(bike.transform)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; found = true; }
            }
            return found;
        }

        void SetSparks(float k, Vector3 at)
        {
            if (sparks != null)
            {
                var em = sparks.emission;
                em.rateOverTime = k > 0f ? 90f + k * 520f : 0f;
                if (k > 0f)
                {
                    sparks.transform.position = at;
                    // Летять назад відносно руху і трохи вгору.
                    Vector3 back = bike != null ? -bike.transform.forward : -transform.forward;
                    sparks.transform.rotation = Quaternion.LookRotation((back + Vector3.up * 0.35f).normalized, Vector3.up);
                }
            }
            if (sparkLight != null)
            {
                sparkLight.enabled = k > 0f;
                if (k > 0f)
                {
                    sparkLight.transform.position = at + Vector3.up * 0.15f;
                    sparkTimer += Time.deltaTime * 30f;
                    sparkLight.intensity = (1.5f + Mathf.PerlinNoise(sparkTimer, 0.3f) * 2.5f) * k;
                }
            }
        }

        static AudioClip scrapeClip;

        /// <summary>Скрегіт металу по асфальту: шум з різкими «зачепами» і металевим дзвоном.</summary>
        static AudioClip ScrapeClip
        {
            get
            {
                if (scrapeClip != null) return scrapeClip;
                const int rate = 22050;
                int n = rate; // 1 с, по колу
                var data = new float[n];
                var rnd = new System.Random(17);
                float lp = 0f, hp = 0f, prev = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)rate;
                    float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
                    lp += (white - lp) * 0.35f;
                    hp = lp - prev;
                    prev = lp;
                    float grit = 0.6f + 0.4f * Mathf.PerlinNoise(t * 40f, 0.5f);
                    float ring = Mathf.Sin(2f * Mathf.PI * 2350f * t) * 0.12f + Mathf.Sin(2f * Mathf.PI * 3710f * t) * 0.07f;
                    data[i] = Mathf.Clamp((hp * 2.2f + lp * 0.5f) * grit + ring * grit, -1f, 1f) * 0.7f;
                }
                // Плавний стик кінця з початком.
                const int fade = 600;
                for (int i = 0; i < fade; i++)
                {
                    float a = i / (float)fade;
                    data[n - fade + i] = Mathf.Lerp(data[n - fade + i], data[i], a);
                }
                scrapeClip = AudioClip.Create("TailScrape", n, 1, rate, false);
                scrapeClip.SetData(data, 0);
                return scrapeClip;
            }
        }
    }
}
