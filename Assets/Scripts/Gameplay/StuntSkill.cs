using UnityEngine;

namespace Stunt
{
    /// <summary>
    /// Майстерність трюків. За трюки тепер не платять грошима: очки комбо йдуть у досвід,
    /// і з кожним рівнем вершник керує байком упевненіше:
    ///   • можна заходити далі за точку балансу, не перекинувшись;
    ///   • ширша зона «12 годин»;
    ///   • м'якші приземлення не рахуються жорсткими;
    ///   • байк спокійніше тримає кут (менше гойдається);
    ///   • вищий максимальний множник комбо.
    /// Гроші заробляються роботою: зміна водієм тролейбуса чи автобуса в депо.
    /// </summary>
    public static class StuntSkill
    {
        const string KeyXp = "stunt.skillxp";
        public const int MaxLevel = 30;

        public static int Xp => PlayerPrefs.GetInt(KeyXp, 0);

        /// <summary>Скільки досвіду треба мати, щоб досягти рівня (рівень 0 — з нуля).</summary>
        public static int XpForLevel(int level) => level <= 0 ? 0 : 600 * level * (level + 1) / 2 + 400 * level;

        public static int Level
        {
            get
            {
                int xp = Xp, l = 0;
                while (l < MaxLevel && xp >= XpForLevel(l + 1)) l++;
                return l;
            }
        }

        /// <summary>0..1 — поступ до наступного рівня.</summary>
        public static float Progress01
        {
            get
            {
                int l = Level;
                if (l >= MaxLevel) return 1f;
                int a = XpForLevel(l), b = XpForLevel(l + 1);
                return Mathf.Clamp01((Xp - a) / (float)(b - a));
            }
        }

        /// <summary>Додати досвід; повертає, скільки рівнів отримано.</summary>
        public static int AddXp(int amount)
        {
            if (amount <= 0) return 0;
            int before = Level;
            long xp = (long)Xp + amount;
            PlayerPrefs.SetInt(KeyXp, (int)Mathf.Min(int.MaxValue, xp));
            PlayerPrefs.Save();
            return Level - before;
        }

        public static void SetXp(int xp) => PlayerPrefs.SetInt(KeyXp, Mathf.Max(0, xp));
        public static void Reset() => PlayerPrefs.DeleteKey(KeyXp);

        /// <summary>Найбільший множник комбо: ×5 на старті, до ×10 на максимальному рівні.</summary>
        public static int MaxMultiplier(int baseMax) => baseMax + Level / 6;

        /// <summary>Що дає рівень — для меню.</summary>
        public static string Perks(int level) =>
            $"+{level * 0.35f:0.#}° до перекидання · зона «12 годин» +{level * 0.1f:0.#}° · м'якші приземлення +{level * 2}% · " +
            $"множник комбо до ×{5 + level / 6}";

        /// <summary>Застосувати майстерність до (вже скопійованого) профілю транспорту.</summary>
        public static void Apply(VehicleProfile p)
        {
            int l = Level;
            if (l <= 0 || p == null) return;
            p.crashMargin += l * 0.35f;
            p.stoppieCrashMargin += l * 0.2f;
            p.twelveOClockWindow += l * 0.1f;
            p.hardLandingSpeed *= 1f + l * 0.02f;
            p.pitchDamping *= 1f + l * 0.012f;
        }
    }
}
