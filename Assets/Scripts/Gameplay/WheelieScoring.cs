using System;
using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Рахує очки за вілі. Очки копляться, поки трюк триває, і зараховуються лише після чистого
    /// приземлення на переднє колесо. Впав або жорстко приземлився — накопичене згорає.
    /// </summary>
    public class WheelieScoring : MonoBehaviour
    {
        public WheelieBike bike;

        [Header("Очки за секунду")]
        public float seatedPerSecond = 50f;
        public float standingPerSecond = 80f;
        public float twelveOClockPerSecond = 150f;

        public int TotalScore { get; private set; }
        public float PendingScore { get; private set; }
        public float CurrentDistance { get; private set; }
        public float CurrentTime { get; private set; }
        public float BestDistance { get; private set; }
        public int BestWheelieScore { get; private set; }
        public float BestTwelveOClock { get; private set; }
        public bool Active { get; private set; }
        /// <summary>Скільки секунд поспіль тримаєш «12 годин» зараз.</summary>
        public float CurrentTwelveOClock { get; private set; }

        /// <summary>Повідомлення для HUD: текст і чи це добра новина.</summary>
        public event Action<string, bool> Message;

        const string KeyBestDistance = "stunt.bestDistance";
        const string KeyBestScore = "stunt.bestWheelieScore";
        const string KeyBestTwelve = "stunt.bestTwelve";

        Vector3 lastPos;

        void Awake()
        {
            BestDistance = PlayerPrefs.GetFloat(KeyBestDistance, 0f);
            BestWheelieScore = PlayerPrefs.GetInt(KeyBestScore, 0);
            BestTwelveOClock = PlayerPrefs.GetFloat(KeyBestTwelve, 0f);
        }

        void OnEnable()
        {
            bike.FrontWheelLanded += OnLanded;
            bike.Crashed += OnCrashed;
            bike.Respawned += OnRespawned;
        }

        void OnDisable()
        {
            bike.FrontWheelLanded -= OnLanded;
            bike.Crashed -= OnCrashed;
            bike.Respawned -= OnRespawned;
        }

        void FixedUpdate()
        {
            Vector3 pos = bike.transform.position;
            if (bike.InWheelie && bike.Grounded)
            {
                if (!Active)
                {
                    Active = true;
                    PendingScore = 0f;
                    CurrentDistance = 0f;
                    CurrentTime = 0f;
                    CurrentTwelveOClock = 0f;
                }
                float dt = Time.fixedDeltaTime;
                CurrentTime += dt;
                CurrentDistance += Vector3.ProjectOnPlane(pos - lastPos, Vector3.up).magnitude;

                float rate = bike.Standing ? standingPerSecond : seatedPerSecond;
                if (bike.AtTwelveOClock)
                {
                    rate = twelveOClockPerSecond;
                    CurrentTwelveOClock += dt;
                    if (CurrentTwelveOClock > BestTwelveOClock)
                    {
                        BestTwelveOClock = CurrentTwelveOClock;
                        PlayerPrefs.SetFloat(KeyBestTwelve, BestTwelveOClock);
                    }
                }
                else CurrentTwelveOClock = 0f;

                // Швидкість теж додає: вілі на 60 км/год вартує більше, ніж на 10.
                float speedBonus = 1f + Mathf.Clamp01(bike.SpeedKmh / 60f);
                PendingScore += rate * speedBonus * dt;
            }
            lastPos = pos;
        }

        void OnLanded(float impactDegPerSec)
        {
            if (!Active) return;
            Active = false;

            if (impactDegPerSec > bike.profile.hardLandingSpeed)
            {
                Message?.Invoke($"Жорстке приземлення! −{Mathf.RoundToInt(PendingScore)}", false);
                PendingScore = 0f;
                return;
            }

            int gained = Mathf.RoundToInt(PendingScore);
            TotalScore += gained;
            string text = $"Чисто! +{gained}   ({CurrentDistance:0} м, {CurrentTime:0.0} с)";

            bool record = false;
            if (CurrentDistance > BestDistance)
            {
                BestDistance = CurrentDistance;
                PlayerPrefs.SetFloat(KeyBestDistance, BestDistance);
                record = true;
            }
            if (gained > BestWheelieScore)
            {
                BestWheelieScore = gained;
                PlayerPrefs.SetInt(KeyBestScore, BestWheelieScore);
                record = true;
            }
            if (record) text += "   НОВИЙ РЕКОРД!";
            PlayerPrefs.Save();
            PendingScore = 0f;
            Message?.Invoke(text, true);
        }

        void OnCrashed()
        {
            string lost = Active && PendingScore >= 1f ? $"  −{Mathf.RoundToInt(PendingScore)}" : "";
            Active = false;
            PendingScore = 0f;
            CurrentTwelveOClock = 0f;
            Message?.Invoke($"Перекинувся!{lost}   R — респавн", false);
        }

        void OnRespawned()
        {
            Active = false;
            PendingScore = 0f;
            CurrentTwelveOClock = 0f;
            lastPos = bike.transform.position;
        }
    }
}
