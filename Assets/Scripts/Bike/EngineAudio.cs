using UnityEngine;

namespace Stunt
{
    public enum EngineKind { Electric, Petrol }

    /// <summary>
    /// Звук транспорту, синтезований кодом у реальному часі (без аудіофайлів):
    ///  • бензиновий одноциліндровий (пітбайк) — спалахи в циліндрі з частотою обертів, пропущені
    ///    крізь «резонатори» глушника; з газом звук гучнішає і стає хрипкішим;
    ///  • електромотор (електробайк, самокат) — виття, що росте з швидкістю, і тонкий писк контролера під газом;
    ///  • вітер і шини — шум, що наростає з швидкістю; вереск шини в заносі й бернауті.
    ///
    /// Головний потік лише передає параметри (оберти, газ, швидкість), сам звук рахує аудіопотік
    /// в OnAudioFilterRead.
    /// </summary>
    [RequireComponent(typeof(WheelieBike))]
    public class EngineAudio : MonoBehaviour
    {
        [Range(0f, 1f)] public float masterVolume = 0.8f;
        [Tooltip("Оберти холостого ходу і відсічки бензинового двигуна.")]
        public float idleRpm = 1500f, maxRpm = 11000f;

        WheelieBike bike;
        AudioSource source;

        // Параметри для аудіопотоку (пишуться в Update).
        volatile float pRpm01, pThrottle, pSpeed01, pSpeed, pSkid, pVolume, pPitch, pRev = 1f;
        volatile int pKind;
        volatile bool pOn;
        float rpmSmooth, skidSmooth;

        // Стан синтезатора (лише аудіопотік).
        int sampleRate;
        uint rng = 22222u;
        double firePhase;
        float fireEnv, whinePhase1, pwmPhase, screechPhase, wobble;
        float windLp, windLp2, tireLp, outLp;
        float rpmA, thrA, spdA, spdMsA, skidA, volA; // згладжені в аудіопотоці
        Biquad r1, r2, r3, r4, screech;

        void Awake()
        {
            bike = GetComponent<WheelieBike>();
            sampleRate = AudioSettings.outputSampleRate;
            source = gameObject.AddComponent<AudioSource>();
            // «Одиничний» кліп: лише щоб AudioSource грав і викликав OnAudioFilterRead.
            var clip = AudioClip.Create("EngineCarrier", sampleRate, 1, sampleRate, false);
            var ones = new float[sampleRate];
            for (int k = 0; k < ones.Length; k++) ones[k] = 1f;
            clip.SetData(ones, 0);
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f; // гравець завжди поруч з камерою
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.priority = 0; // мотор гравця ніколи не «витісняють» інші звуки (клаксони, дощ)
            source.Play();
        }

        void Update()
        {
            var p = bike.profile;
            if (p == null) return;
            float dt = Time.deltaTime;
            bool riding = bike.State == BikeState.Riding;
            float thr = riding ? bike.input.Throttle : 0f;
            float speed01 = Mathf.Clamp01(Mathf.Abs(bike.Speed) / Mathf.Max(1f, p.MaxSpeed));

            float rpmTarget;
            if (p.engineKind == EngineKind.Petrol)
            {
                // На місці (відцентрове зчеплення) двигун вільно розкручується від газу.
                rpmTarget = bike.Rpm01;
                if (!riding) rpmTarget = 0f;
                else if (Mathf.Abs(bike.Speed) < 2f || bike.ClutchIn || bike.InBurnout)
                    rpmTarget = Mathf.Max(rpmTarget, thr * 0.75f);
                if (riding && !bike.Grounded) rpmTarget = Mathf.Max(rpmTarget, thr); // колесо в повітрі — без навантаження
                rpmSmooth = Mathf.MoveTowards(rpmSmooth, rpmTarget, (rpmTarget > rpmSmooth ? 2.2f : 1.6f) * dt);
            }
            else rpmSmooth = speed01;

            float skid = riding && (bike.InBurnout || bike.Skidding) ? (bike.InBurnout ? thr : Mathf.Clamp01(Mathf.Abs(bike.Slip) / 4f)) : 0f;
            skidSmooth = Mathf.MoveTowards(skidSmooth, skid, 4f * dt);

            pKind = (int)p.engineKind;
            pRpm01 = rpmSmooth;
            pThrottle = thr;
            pSpeed01 = riding ? speed01 : 0f;
            pSpeed = riding ? Mathf.Abs(bike.Speed) : 0f;
            pSkid = skidSmooth;
            // Байк покинули (стоїть на підніжці, вершник пішки) — мотор заглушено.
            bool engineOn = !bike.Parked && !bike.RiderAway;
            pVolume = engineOn ? masterVolume * GameSettings.EngineVolume / 0.8f * p.engineVolume : 0f;
            pPitch = p.motorPitch;
            pRev = p.revScale;
            pOn = true;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (!pOn || sampleRate <= 0) { System.Array.Clear(data, 0, data.Length); return; }
            float sr = sampleRate;
            int frames = data.Length / channels;
            float k = 1f - Mathf.Exp(-1f / (sr * 0.03f)); // згладжування параметрів ~30 мс

            // Коефіцієнти фільтрів — раз на буфер (за поточними обертами).
            float r = rpmA;
            // Резонанси: корпус/циліндр, вихлопна труба, «хрип» глушника, впуск.
            // Раніше майже весь звук був нижче 200 Гц — на динаміках ноутбука мотор було ледь чути.
            r1.SetBandPass(140f + r * 160f, 2.2f, sr);
            r2.SetBandPass(520f + r * 780f, 2.4f, sr);
            r3.SetBandPass(1500f + r * 1700f, 2.2f, sr);
            r4.SetBandPass(3200f + r * 1500f, 1.5f, sr);
            screech.SetBandPass(1350f + 150f * Mathf.Sin(wobble), 6f, sr);
            float envDecay = Mathf.Exp(-1f / (sr * 0.0025f));
            float windK = 1f - Mathf.Exp(-2f * Mathf.PI * 500f / sr);
            float tireK = 1f - Mathf.Exp(-2f * Mathf.PI * 160f / sr);
            float outK = 1f - Mathf.Exp(-2f * Mathf.PI * 5000f / sr);
            bool petrol = pKind == (int)EngineKind.Petrol;

            for (int n = 0; n < frames; n++)
            {
                rpmA += (pRpm01 - rpmA) * k;
                thrA += (pThrottle - thrA) * k;
                spdA += (pSpeed01 - spdA) * k;
                spdMsA += (pSpeed - spdMsA) * k;
                skidA += (pSkid - skidA) * k;
                volA += (pVolume - volA) * k;

                float y;
                if (petrol)
                {
                    float rpm = Mathf.Lerp(idleRpm, maxRpm, rpmA) * pRev;
                    firePhase += rpm / 120f / sr; // 4-тактний: спалах кожні 2 оберти
                    if (firePhase >= 1.0)
                    {
                        firePhase -= 1.0;
                        fireEnv = (0.6f + 0.4f * thrA) * (0.8f + 0.4f * Rand01());
                    }
                    fireEnv *= envDecay;
                    // Спалах — різкий удар, багатий на гармоніки, з шорсткістю, що росте з газом.
                    float e = fireEnv * (1f + RandSigned() * (0.35f + 0.65f * thrA));
                    float body = r1.Process(e);
                    float pipe = r2.Process(e);
                    float rasp = r3.Process(e);
                    float hiss = r4.Process(RandSigned()) * (0.04f + 0.12f * thrA) * (0.4f + rpmA);
                    y = 0.9f * body + 1.25f * pipe + (0.55f + 0.9f * thrA) * rasp + hiss;
                    // Трохи «перевантаження» глушника — дає характерний тріск пітбайка.
                    y = Tanh(y * (3.2f + 2.5f * thrA)) * 1.05f;
                }
                else
                {
                    // Виття мотора: основний тон + гармоніки, гучніше під навантаженням.
                    // Тон вищий, ніж раніше (на низьких частотах динаміки ноутбука майже не грають).
                    float f = (220f + spdMsA * 45f) * pPitch;
                    whinePhase1 += f / sr;
                    if (whinePhase1 > 1f) whinePhase1 -= 1f;
                    float ph = whinePhase1 * 2f * Mathf.PI;
                    float load = Mathf.Clamp01(0.15f + thrA * 0.6f + spdA * 0.35f);
                    float whine = Mathf.Sin(ph) * 0.5f + Mathf.Sin(2f * ph) * 0.26f + Mathf.Sin(3f * ph) * 0.14f
                                  + Mathf.Sin(4f * ph) * 0.08f + Mathf.Sin(6f * ph) * 0.04f;
                    // Писк контролера (ШІМ) — лише під газом.
                    pwmPhase += 3800f * pPitch / sr;
                    if (pwmPhase > 1f) pwmPhase -= 1f;
                    float pwm = Mathf.Sin(pwmPhase * 2f * Mathf.PI) * 0.06f * thrA;
                    float moving = Mathf.Clamp01(spdMsA * 2f + thrA * 3f); // на місці без газу — тиша
                    y = (whine * load + pwm) * moving * 0.55f;
                }

                // Вітер і шини.
                float noise = RandSigned();
                windLp += (noise - windLp) * windK;
                windLp2 += (windLp - windLp2) * windK;
                tireLp += (noise - tireLp) * tireK;
                y += windLp2 * 1.6f * spdA * spdA + tireLp * 0.9f * Mathf.Min(1f, spdMsA * 0.15f) * (1f - spdA * 0.5f);

                // Вереск шини.
                if (skidA > 0.01f)
                {
                    screechPhase += (900f + 120f * Mathf.Sin(wobble)) / sr;
                    if (screechPhase > 1f) screechPhase -= 1f;
                    y += (screech.Process(noise) * 2.5f + Mathf.Sin(screechPhase * 2f * Mathf.PI) * 0.12f) * skidA;
                }
                wobble += 2f * Mathf.PI * 7f / sr;
                if (wobble > 2f * Mathf.PI) wobble -= 2f * Mathf.PI;

                outLp += (y - outLp) * outK;
                float s = Tanh(outLp * volA);
                for (int c = 0; c < channels; c++) data[n * channels + c] = s;
            }
        }

        float Rand01()
        {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777216f;
        }

        float RandSigned() => Rand01() * 2f - 1f;

        static float Tanh(float x)
        {
            if (x > 3f) return 1f;
            if (x < -3f) return -1f;
            float x2 = x * x;
            return x * (27f + x2) / (27f + 9f * x2);
        }

        /// <summary>Смуговий фільтр другого порядку (RBJ).</summary>
        struct Biquad
        {
            float b0, b2, a1, a2, x1, x2, y1, y2;

            public void SetBandPass(float f, float q, float sr)
            {
                float w = 2f * Mathf.PI * Mathf.Min(f, sr * 0.45f) / sr;
                float alpha = Mathf.Sin(w) / (2f * q);
                float a0 = 1f + alpha;
                b0 = alpha / a0;
                b2 = -alpha / a0;
                a1 = -2f * Mathf.Cos(w) / a0;
                a2 = (1f - alpha) / a0;
            }

            public float Process(float x)
            {
                float y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = x;
                y2 = y1;
                y1 = y;
                return y;
            }
        }
    }
}
