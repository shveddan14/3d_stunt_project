using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    public enum Trick { None, Wheelie, StandingWheelie, TwelveOClock, Stoppie }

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

        public static string TrickName(Trick t) => t switch
        {
            Trick.Wheelie => "Вілі",
            Trick.StandingWheelie => "Вілі стоячи",
            Trick.TwelveOClock => "12 годин",
            Trick.Stoppie => "Стопі",
            _ => "",
        };

        void Awake()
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
            _ => 0f,
        };

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 pos = bike.transform.position;
            float moved = Vector3.ProjectOnPlane(pos - lastPos, Vector3.up).magnitude;
            lastPos = pos;

            Trick trick = Classify();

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
                    if (Multiplier < maxMultiplier) Multiplier++;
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

        void BankCombo()
        {
            int gained = Mathf.RoundToInt(ComboPoints * Multiplier);
            TotalScore += gained;
            string text = Multiplier > 1
                ? $"Комбо ×{Multiplier}: +{gained}\n{ChainText}"
                : $"{ChainText}: +{gained}";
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
            CurrentWheelieDistance = 0f;
            CurrentTwelveOClock = 0f;
            lastPos = bike.transform.position;
        }
    }
}
