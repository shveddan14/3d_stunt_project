using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    public enum Trick { None, Wheelie, StandingWheelie, TwelveOClock, Stoppie, Burnout, WheelieCircle, Stoppie180, TrafficWeave }

    /// <summary>
    /// Очки за трюки і комбо.
    ///
    /// Поки трюк триває, очки копляться в комбо. Кожен НОВИЙ трюк у ланцюжку (вілі → 12 годин →
    /// вілі стоячи → стопі) піднімає множник: ×1, ×2 … ×5. Після трюку є кілька секунд, щоб почати
    /// наступний; якщо не встиг — комбо зараховується (очки × множник).
    /// Впав або жорстко приземлився — все накопичене в комбо згорає.
    /// </summary>
    public class WheelieScoring : MonoBehaviour
    {
        public WheelieBike bike;

        [Header("Очки за секунду")]
        public float seatedPerSecond = 50f;
        public float standingPerSecond = 80f;
        public float twelveOClockPerSecond = 150f;
        public float stoppiePerSecond = 100f;
        public float burnoutPerSecond = 30f;

        [Header("Разові бонуси")]
        [Tooltip("Повне коло (360°) не опускаючи переднє колесо.")]
        public int wheelieCirclePoints = 500;
        [Tooltip("Стопі, під час якого байк розвернувся щонайменше на stoppieTurnNeeded градусів.")]
        public int stoppie180Points = 400;
        public float stoppieTurnNeeded = 150f;
        [Tooltip("Вілі повз машину ближче ніж nearMissDistance метрів — бонус за кожну машину.")]
        public int trafficWeavePoints = 200;
        public float nearMissDistance = 1f;

        [Header("Комбо")]
        [Tooltip("Скільки секунд після трюку є, щоб почати наступний.")]
        public float comboGap = 2f;
        [Tooltip("Скільки треба протримати новий трюк, щоб він зарахувався в ланцюжок.")]
        public float linkMinTime = 0.4f;
        public int maxMultiplier = 5;

        // ---- Для HUD ----
        public int TotalScore { get; private set; }
        public bool ComboActive { get; private set; }
        public float ComboPoints { get; private set; }
        public int Multiplier { get; private set; } = 1;
        public string ChainText => string.Join(" → ", chain);
        public Trick CurrentTrick { get; private set; }
        /// <summary>0..1 — скільки часу на наступний трюк уже минуло (0, поки трюк триває).</summary>
        public float GapProgress => ComboActive ? Mathf.Clamp01(gap / comboGap) : 0f;
        public float CurrentWheelieDistance { get; private set; }
        public float CurrentTwelveOClock { get; private set; }

        public float BestDistance { get; private set; }
        public int BestCombo { get; private set; }
        public float BestTwelveOClock { get; private set; }

        /// <summary>Повідомлення для HUD: текст і чи це добра новина.</summary>
        public event Action<string, bool> Message;

        const string KeyBestDistance = "stunt.bestDistance";
        const string KeyBestCombo = "stunt.bestCombo";
        const string KeyBestTwelve = "stunt.bestTwelve";

        readonly List<string> chain = new List<string>();
        // Трюки, вже зараховані з моменту останнього приземлення: гойдання між вілі і
        // «12 годин» в одному вілі не накручує множник.
        readonly HashSet<Trick> usedSinceLanding = new HashSet<Trick>();
        Trick lastLinked;
        float heldTime;
        float gap;
        Vector3 lastPos;
        float lastYaw;
        float wheelieTurn;   // на скільки градусів повернувся байк у поточному вілі
        float stoppieTurn;   // те саме для поточного стопі
        bool wasInStoppie;
        // Машини, повз які вже проїхав у цьому вілі (кожна дає бонус один раз).
        readonly HashSet<TrafficCar> passedCars = new HashSet<TrafficCar>();
        int weaveCount;

        int MaxMult => StuntSkill.MaxMultiplier(maxMultiplier);

        public static string TrickName(Trick t) => t switch
        {
            Trick.Wheelie => "Вілі",
            Trick.StandingWheelie => "Вілі стоячи",
            Trick.TwelveOClock => "12 годин",
            Trick.Stoppie => "Стопі",
            Trick.Burnout => "Бернаут",
            Trick.WheelieCircle => "Коло у вілі",
            Trick.Stoppie180 => "Стопі 180°",
            Trick.TrafficWeave => "Вілі між машинами",
            _ => "",
        };

        void Awake() => ReloadRecords();

        /// <summary>Перечитати рекорди (після входу в акаунт чи завантаження з хмари).</summary>
        public void ReloadRecords()
        {
            BestDistance = PlayerPrefs.GetFloat(KeyBestDistance, 0f);
            BestCombo = PlayerPrefs.GetInt(KeyBestCombo, 0);
            BestTwelveOClock = PlayerPrefs.GetFloat(KeyBestTwelve, 0f);
        }

        void OnEnable()
        {
            bike.Landed += OnLanded;
            bike.Crashed += OnCrashed;
            bike.Respawned += OnRespawned;
            lastPos = bike.transform.position;
            lastYaw = bike.Heading;
        }

        void OnDisable()
        {
            bike.Landed -= OnLanded;
            bike.Crashed -= OnCrashed;
            bike.Respawned -= OnRespawned;
        }

        Trick Classify()
        {
            if (bike.State != BikeState.Riding) return Trick.None;
            if (bike.InStoppie) return Trick.Stoppie;
            if (bike.InBurnout) return Trick.Burnout;
            if (!bike.InWheelie || !bike.Grounded) return Trick.None;
            if (bike.AtTwelveOClock) return Trick.TwelveOClock;
            return bike.Standing ? Trick.StandingWheelie : Trick.Wheelie;
        }

        float Rate(Trick t) => t switch
        {
            Trick.Wheelie => seatedPerSecond,
            Trick.StandingWheelie => standingPerSecond,
            Trick.TwelveOClock => twelveOClockPerSecond,
            Trick.Stoppie => stoppiePerSecond,
            Trick.Burnout => burnoutPerSecond,
            _ => 0f,
        };

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 pos = bike.transform.position;
            float moved = Vector3.ProjectOnPlane(pos - lastPos, Vector3.up).magnitude;
            lastPos = pos;

            float yawNow = bike.Heading;
            float turned = Mathf.DeltaAngle(lastYaw, yawNow);
            lastYaw = yawNow;

            Trick trick = Classify();

            // Коло у вілі: рахуємо поворот, поки переднє колесо в повітрі.
            if (bike.InWheelie)
            {
                wheelieTurn += turned;
                if (Mathf.Abs(wheelieTurn) >= 360f)
                {
                    wheelieTurn -= Mathf.Sign(wheelieTurn) * 360f;
                    AwardBonus(Trick.WheelieCircle, wheelieCirclePoints);
                }
            }
            else if (bike.Pitch <= 0f) wheelieTurn = 0f;

            // Вілі між машинами: проїхав у вілі впритул (ближче ніж 1 м) повз машину.
            if (bike.InWheelie && bike.SpeedKmh > 8f && TrafficSystem.All.Count > 0) CheckNearMisses();
            else if (!bike.InWheelie)
            {
                passedCars.Clear();
                weaveCount = 0;
            }

            // Стопі з розворотом: рахуємо поворот за одне стопі, бонус — після чистого приземлення.
            if (bike.InStoppie)
            {
                if (!wasInStoppie) stoppieTurn = 0f;
                stoppieTurn += turned;
            }
            wasInStoppie = bike.InStoppie;

            // Рекорди, які не залежать від комбо.
            if (bike.InWheelie) CurrentWheelieDistance += moved;
            if (trick == Trick.TwelveOClock)
            {
                CurrentTwelveOClock += dt;
                if (CurrentTwelveOClock > BestTwelveOClock)
                {
                    BestTwelveOClock = CurrentTwelveOClock;
                    PlayerPrefs.SetFloat(KeyBestTwelve, BestTwelveOClock);
                }
            }
            else CurrentTwelveOClock = 0f;

            if (trick != Trick.None)
            {
                if (!ComboActive)
                {
                    ComboActive = true;
                    ComboPoints = 0f;
                    Multiplier = 1;
                    chain.Clear();
                    chain.Add(TrickName(trick));
                    usedSinceLanding.Clear();
                    usedSinceLanding.Add(trick);
                    lastLinked = trick;
                    CurrentTrick = trick;
                    heldTime = 0f;
                }
                else if (trick != CurrentTrick)
                {
                    CurrentTrick = trick;
                    heldTime = 0f;
                }

                heldTime += dt;
                gap = 0f;

                // Новий трюк у ланцюжку, протриманий достатньо довго, піднімає множник.
                if (trick != lastLinked && heldTime >= linkMinTime && !usedSinceLanding.Contains(trick))
                {
                    lastLinked = trick;
                    usedSinceLanding.Add(trick);
                    chain.Add(TrickName(trick));
                    if (Multiplier < MaxMult) Multiplier++;
                }

                // Швидкість теж додає: трюк на 60 км/год вартує більше, ніж на 10.
                float speedBonus = 1f + Mathf.Clamp01(bike.SpeedKmh / 60f);
                ComboPoints += Rate(trick) * speedBonus * dt;
            }
            else
            {
                CurrentTrick = Trick.None;
                if (ComboActive && bike.State == BikeState.Riding)
                {
                    gap += dt;
                    if (gap >= comboGap) BankCombo();
                }
            }
        }

        void OnLanded(TrickSide side, float impactDegPerSec)
        {
            bool clean = impactDegPerSec <= bike.profile.hardLandingSpeed;
            if (side == TrickSide.Stoppie && clean && Mathf.Abs(stoppieTurn) >= stoppieTurnNeeded)
                AwardBonus(Trick.Stoppie180, stoppie180Points);
            stoppieTurn = 0f;

            usedSinceLanding.Clear();
            lastLinked = Trick.None;

            if (side == TrickSide.Wheelie)
            {
                if (CurrentWheelieDistance > BestDistance && impactDegPerSec <= bike.profile.hardLandingSpeed)
                {
                    BestDistance = CurrentWheelieDistance;
                    PlayerPrefs.SetFloat(KeyBestDistance, BestDistance);
                    PlayerPrefs.Save();
                    Message?.Invoke($"Рекорд вілі: {BestDistance:0.0} м!", true);
                }
                CurrentWheelieDistance = 0f;
            }

            if (ComboActive && impactDegPerSec > bike.profile.hardLandingSpeed)
                LoseCombo("Жорстке приземлення!");
        }

        void CheckNearMisses()
        {
            Vector3 p = bike.transform.position + Vector3.up * 0.7f;
            foreach (var city in TrafficSystem.All)
            {
            if (!city.IsActive) continue;
            foreach (var car in city.cars)
            {
                if (car == null || passedCars.Contains(car)) continue;
                Vector3 rel = car.transform.position - p;
                if (rel.sqrMagnitude > 64f) continue;
                var col = car.GetComponent<Collider>();
                if (col == null) continue;
                // Відстань від байка (півширини 0.25 м) до кузова.
                float gap = Vector3.Distance(col.ClosestPoint(p), p) - 0.25f;
                if (gap > nearMissDistance) continue;
                passedCars.Add(car);
                weaveCount++;
                // Перша машина — нова ланка комбо, наступні в тому ж вілі — лише очки.
                AwardBonus(Trick.TrafficWeave, trafficWeavePoints, weaveCount == 1,
                    weaveCount > 1 ? $"Вілі між машинами ×{weaveCount}!  +{trafficWeavePoints}" : null);
            }
            }
        }

        /// <summary>Разовий трюк: одразу додає очки в комбо і ланку в ланцюжок.</summary>
        void AwardBonus(Trick trick, int points, bool link = true, string message = null)
        {
            if (!ComboActive)
            {
                ComboActive = true;
                ComboPoints = 0f;
                Multiplier = 1;
                chain.Clear();
            }
            else if (link && Multiplier < MaxMult) Multiplier++;
            if (link || chain.Count == 0) chain.Add(TrickName(trick));
            ComboPoints += points;
            gap = 0f;
            Message?.Invoke(message ?? $"{TrickName(trick)}!  +{points}", true);
        }

        void BankCombo()
        {
            int gained = Mathf.RoundToInt(ComboPoints * Multiplier);
            TotalScore += gained;
            // За трюки — гроші і досвід майстерності.
            Progress.AddCredits(gained);
            int levels = StuntSkill.AddXp(gained);
            string text = Multiplier > 1
                ? $"Комбо ×{Multiplier}: +{Progress.Money(gained)}\n{ChainText}"
                : $"{ChainText}: +{Progress.Money(gained)}";
            if (levels > 0)
            {
                text += $"\nМАЙСТЕРНІСТЬ — РІВЕНЬ {StuntSkill.Level}!";
                bike.RefreshTuning();
            }
            if (gained > BestCombo)
            {
                BestCombo = gained;
                PlayerPrefs.SetInt(KeyBestCombo, BestCombo);
                PlayerPrefs.Save();
                text += "   НОВИЙ РЕКОРД!";
            }
            ResetCombo();
            Message?.Invoke(text, true);
        }

        void LoseCombo(string reason)
        {
            int lost = Mathf.RoundToInt(ComboPoints * Multiplier);
            ResetCombo();
            Message?.Invoke(lost > 0 ? $"{reason}  −{lost}" : reason, false);
        }

        void ResetCombo()
        {
            ComboActive = false;
            ComboPoints = 0f;
            Multiplier = 1;
            chain.Clear();
            usedSinceLanding.Clear();
            lastLinked = Trick.None;
            CurrentTrick = Trick.None;
            heldTime = 0f;
            gap = 0f;
        }

        void OnCrashed()
        {
            CurrentWheelieDistance = 0f;
            CurrentTwelveOClock = 0f;
            int lost = Mathf.RoundToInt(ComboPoints * Multiplier);
            ResetCombo();
            Message?.Invoke(lost > 0 ? $"Перекинувся!  −{lost}\nR — респавн" : "Перекинувся!\nR — респавн", false);
        }

        void OnRespawned()
        {
            ResetCombo();
            wheelieTurn = 0f;
            stoppieTurn = 0f;
            lastYaw = bike.Heading;
            CurrentWheelieDistance = 0f;
            CurrentTwelveOClock = 0f;
            lastPos = bike.transform.position;
        }
    }
}
