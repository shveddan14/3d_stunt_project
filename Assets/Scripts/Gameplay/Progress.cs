using UnityEngine;

namespace Stunt
{
    /// <summary>Одна річ, яку можна відкрити за бали: транспорт, локація або колір.</summary>
    public class ShopItem
    {
        public string id, name, info;
        public int price;
        public Color color;

        public ShopItem(string id, string name, int price, string info = "", Color color = default)
        {
            this.id = id;
            this.name = name;
            this.price = price;
            this.info = info;
            this.color = color;
        }
    }

    /// <summary>
    /// Прогрес гравця: бали (заробляються трюками — кожне зараховане комбо додає стільки ж балів)
    /// і відкриті речі. Усе зберігається в PlayerPrefs.
    ///
    /// Старт: самокат і парковка. Далі за бали — пітбайк, електробайк, місто, фарби, шоломи, куртки.
    /// </summary>
    public static class Progress
    {
        const string KeyCredits = "stunt.credits";
        const string KeyUnlock = "stunt.unlock.";
        const string KeyPaint = "stunt.paint", KeyHelmet = "stunt.helmet", KeyJacket = "stunt.jacket";

        /// <summary>Порядок — як слоти транспорту на байку: 0 самокат, 1 пітбайк, 2 електробайк.</summary>
        public static readonly ShopItem[] Vehicles =
        {
            new ShopItem("vehicle.scooter", "Електросамокат", 0, "Стоїш весь час. Легкий, тихий — щоб навчитись вілі."),
            new ShopItem("vehicle.pitbike", "Пітбайк 125", 3000, "Бензин, 4 передачі на автоматі. Тарахкотить і рве колесо."),
            new ShopItem("vehicle.ebike", "Електробайк Лайт", 8000, "Легкий електрокросовик: різкий момент, довгі вілі."),
            new ShopItem("vehicle.scooter.dual", "Самокат Дуал", 4000, "Два мотори, підвіска, великі колеса — до 70 км/год."),
            new ShopItem("vehicle.pitbike.190", "Пітбайк 190", 9000, "Більший двигун і колеса, до 92 км/год. Злий і гучний."),
            new ShopItem("vehicle.ebike.mini", "Електробайк Міні", 5000, "Менший і легший: спокійний, слухняний, для тренувань."),
            new ShopItem("vehicle.ebike.volt", "Електробайк Вольт", 18000, "Найбільший і найпотужніший: до 105 км/год, тягне як ракета."),
        };

        /// <summary>Порядок показу (гараж, клавіші 1–7): самокати → пітбайки → електробайки.</summary>
        public static readonly int[] VehicleOrder = { 0, 3, 1, 4, 5, 2, 6 };

        /// <summary>Порядок — як точки SpawnSelector: 0 парковка, 1 місто.</summary>
        public static readonly ShopItem[] Places =
        {
            new ShopItem("place.parking", "Парковка", 0, "Лежачі поліцейські, конуси, коло для вілі."),
            new ShopItem("place.city", "Місто", 5000, "Трафік, світлофори, пішоходи. Трюк «вілі між машинами»."),
            new ShopItem("place.city.east", "Східне місто", 7000, "Діловий центр: хмарочоси зі скла, широкі вулиці."),
            new ShopItem("place.city.north", "Північне місто", 7000, "Старе місто: низька цегляна забудова, багато скверів."),
            new ShopItem("place.city.west", "Західне місто", 5000, "Тихе передмістя з парками і малими будинками."),
            new ShopItem("place.forest", "Ліс", 6000, "Офроад: пагорби, ґрунтові стежки з трамплінами між деревами."),
        };

        /// <summary>Фарба рами. Перша — заводська (свій колір у кожного транспорту).</summary>
        public static readonly ShopItem[] Paints =
        {
            new ShopItem("paint.stock", "Заводська", 0),
            new ShopItem("paint.black", "Чорна", 800, color: new Color(0.06f, 0.06f, 0.07f)),
            new ShopItem("paint.white", "Біла", 800, color: new Color(0.92f, 0.92f, 0.9f)),
            new ShopItem("paint.lime", "Лайм", 1500, color: new Color(0.55f, 0.9f, 0.1f)),
            new ShopItem("paint.purple", "Фіолетова", 1500, color: new Color(0.45f, 0.15f, 0.75f)),
            new ShopItem("paint.gold", "Золота", 3000, color: new Color(0.95f, 0.72f, 0.2f)),
        };

        public static readonly ShopItem[] Helmets =
        {
            new ShopItem("helmet.black", "Чорний", 0, color: new Color(0.06f, 0.06f, 0.07f)),
            new ShopItem("helmet.white", "Білий", 500, color: new Color(0.95f, 0.95f, 0.95f)),
            new ShopItem("helmet.red", "Червоний", 700, color: new Color(0.85f, 0.1f, 0.1f)),
            new ShopItem("helmet.neon", "Неон", 1200, color: new Color(0.8f, 1f, 0.1f)),
            new ShopItem("helmet.chrome", "Хром", 2500, color: new Color(0.75f, 0.77f, 0.8f)),
        };

        public static readonly ShopItem[] Jackets =
        {
            new ShopItem("jacket.black", "Чорне", 0, color: new Color(0.06f, 0.06f, 0.065f)),
            new ShopItem("jacket.blue", "Синє", 500, color: new Color(0.12f, 0.3f, 0.75f)),
            new ShopItem("jacket.red", "Червоне", 700, color: new Color(0.75f, 0.1f, 0.1f)),
            new ShopItem("jacket.orange", "Помаранчеве", 700, color: new Color(0.95f, 0.45f, 0.08f)),
            new ShopItem("jacket.white", "Біле", 1000, color: new Color(0.9f, 0.9f, 0.9f)),
        };

        /// <summary>Деталь байка, яку можна пофарбувати окремо (за іменем матеріалу).</summary>
        public class PartColorGroup
        {
            public string key, title;
            public string[] materials;
            public ShopItem[] colors;
            public PartColorGroup(string key, string title, string[] materials, int priceK)
            {
                this.key = key; this.title = title; this.materials = materials;
                colors = new ShopItem[PartPalette.Length];
                for (int i = 0; i < PartPalette.Length; i++)
                {
                    var c = PartPalette[i];
                    colors[i] = new ShopItem($"color.{key}.{c.id}", c.name, c.price * priceK / 100, color: c.color);
                }
            }
            /// <summary>Матеріал належить цій деталі: точна назва або з неї починається (ForkGold, ShockSpringBlack…).</summary>
            public bool Matches(string matName)
            {
                foreach (var m in materials) if (matName.StartsWith(m)) return true;
                return false;
            }
        }

        /// <summary>Кольори для деталей. Перший — заводський (свій у кожного транспорту).</summary>
        static readonly ShopItem[] PartPalette =
        {
            new ShopItem("stock", "Заводський", 0),
            new ShopItem("black", "Чорний", 300, color: new Color(0.05f, 0.05f, 0.055f)),
            new ShopItem("white", "Білий", 300, color: new Color(0.92f, 0.92f, 0.9f)),
            new ShopItem("red", "Червоний", 500, color: new Color(0.85f, 0.08f, 0.06f)),
            new ShopItem("orange", "Помаранч", 500, color: new Color(1f, 0.42f, 0.05f)),
            new ShopItem("blue", "Синій", 500, color: new Color(0.1f, 0.35f, 0.95f)),
            new ShopItem("lime", "Лайм", 700, color: new Color(0.55f, 0.95f, 0.1f)),
            new ShopItem("purple", "Фіолет", 700, color: new Color(0.5f, 0.15f, 0.85f)),
            new ShopItem("gold", "Золото", 1000, color: new Color(0.95f, 0.68f, 0.18f)),
        };

        public static readonly PartColorGroup[] PartColors =
        {
            new PartColorGroup("rims", "Диски", new[] { "RimPaint" }, 100),
            new PartColorGroup("fork", "Вилка", new[] { "Fork" }, 120),
            new PartColorGroup("spring", "Пружина амортизатора", new[] { "ShockSpring" }, 80),
            new PartColorGroup("seat", "Сидіння", new[] { "SeatLeather" }, 80),
        };

        const string KeyPartColor = "stunt.partcolor.";

        public static int GetPartColor(int group) => Get(KeyPartColor + PartColors[group].key, PartColors[group].colors);
        public static void SetPartColor(int group, int value) => Set(KeyPartColor + PartColors[group].key, value);

        public static int Credits => PlayerPrefs.GetInt(KeyCredits, 0);

        public static void AddCredits(int amount)
        {
            if (amount <= 0) return;
            PlayerPrefs.SetInt(KeyCredits, Credits + amount);
            PlayerPrefs.Save();
        }

        /// <summary>Як показувати гроші: «12 500 ₴».</summary>
        public static string Money(int amount) => amount.ToString("N0").Replace(',', ' ') + " ₴";

        public static bool IsUnlocked(ShopItem item) => item.price <= 0 || PlayerPrefs.GetInt(KeyUnlock + item.id, 0) == 1;

        /// <summary>Відкрити за бали. false — не вистачає балів.</summary>
        public static bool TryUnlock(ShopItem item)
        {
            if (IsUnlocked(item)) return true;
            if (Credits < item.price) return false;
            PlayerPrefs.SetInt(KeyCredits, Credits - item.price);
            PlayerPrefs.SetInt(KeyUnlock + item.id, 1);
            PlayerPrefs.Save();
            return true;
        }

        public static bool VehicleUnlocked(int i) => i >= 0 && i < Vehicles.Length && IsUnlocked(Vehicles[i]);
        public static bool PlaceUnlocked(int i) => i >= 0 && i < Places.Length && IsUnlocked(Places[i]);

        public static int Paint { get => Get(KeyPaint, Paints); set => Set(KeyPaint, value); }
        public static int Helmet { get => Get(KeyHelmet, Helmets); set => Set(KeyHelmet, value); }
        public static int Jacket { get => Get(KeyJacket, Jackets); set => Set(KeyJacket, value); }

        static int Get(string key, ShopItem[] items)
        {
            int i = Mathf.Clamp(PlayerPrefs.GetInt(key, 0), 0, items.Length - 1);
            return IsUnlocked(items[i]) ? i : 0;
        }

        static void Set(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------ Хмарне збереження

        [System.Serializable]
        class SaveData
        {
            public int credits;
            public System.Collections.Generic.List<string> unlocks = new System.Collections.Generic.List<string>();
            public int paint, helmet, jacket;
            public float bestDistance, bestTwelve;
            public int bestCombo;
            public int skillXp;
            /// <summary>Встановлені деталі тюнінгу: «ключ=номер».</summary>
            public System.Collections.Generic.List<string> tune = new System.Collections.Generic.List<string>();
            public System.Collections.Generic.List<int> partColors = new System.Collections.Generic.List<int>();
        }

        static System.Collections.Generic.IEnumerable<ShopItem> AllItems()
        {
            foreach (var group in new[] { Vehicles, Places, Paints, Helmets, Jackets })
                foreach (var it in group) yield return it;
            foreach (var it in Tuning.AllItems()) yield return it;
            foreach (var g in PartColors)
                foreach (var it in g.colors) yield return it;
        }

        /// <summary>Весь прогрес гравця одним JSON (для хмари).</summary>
        public static string Export()
        {
            var d = new SaveData
            {
                credits = Credits,
                paint = Paint, helmet = Helmet, jacket = Jacket,
                bestDistance = PlayerPrefs.GetFloat("stunt.bestDistance", 0f),
                bestTwelve = PlayerPrefs.GetFloat("stunt.bestTwelve", 0f),
                bestCombo = PlayerPrefs.GetInt("stunt.bestCombo", 0),
                skillXp = StuntSkill.Xp,
            };
            foreach (var it in AllItems())
                if (it.price > 0 && IsUnlocked(it)) d.unlocks.Add(it.id);
            foreach (var k in Tuning.EquipKeys())
                if (PlayerPrefs.HasKey(k)) d.tune.Add(k + "=" + PlayerPrefs.GetInt(k));
            for (int g = 0; g < PartColors.Length; g++) d.partColors.Add(GetPartColor(g));
            return JsonUtility.ToJson(d);
        }

        /// <summary>Замінити локальний прогрес тим, що прийшов з хмари.</summary>
        public static void Import(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var d = JsonUtility.FromJson<SaveData>(json);
            if (d == null) return;
            ResetLocal();
            PlayerPrefs.SetInt(KeyCredits, d.credits);
            foreach (var id in d.unlocks) PlayerPrefs.SetInt(KeyUnlock + id, 1);
            PlayerPrefs.SetInt(KeyPaint, d.paint);
            PlayerPrefs.SetInt(KeyHelmet, d.helmet);
            PlayerPrefs.SetInt(KeyJacket, d.jacket);
            PlayerPrefs.SetFloat("stunt.bestDistance", d.bestDistance);
            PlayerPrefs.SetFloat("stunt.bestTwelve", d.bestTwelve);
            PlayerPrefs.SetInt("stunt.bestCombo", d.bestCombo);
            StuntSkill.SetXp(d.skillXp);
            if (d.partColors != null)
                for (int g = 0; g < PartColors.Length && g < d.partColors.Count; g++)
                    PlayerPrefs.SetInt(KeyPartColor + PartColors[g].key, d.partColors[g]);
            if (d.tune != null)
                foreach (var t in d.tune)
                {
                    int eq = t.LastIndexOf('=');
                    if (eq > 0 && int.TryParse(t.Substring(eq + 1), out int v)) PlayerPrefs.SetInt(t.Substring(0, eq), v);
                }
            PlayerPrefs.Save();
        }

        /// <summary>Чистий прогрес (новий гість). Налаштування гри не чіпає.</summary>
        public static void ResetLocal()
        {
            PlayerPrefs.DeleteKey(KeyCredits);
            foreach (var it in AllItems()) PlayerPrefs.DeleteKey(KeyUnlock + it.id);
            foreach (var k in new[] { KeyPaint, KeyHelmet, KeyJacket, "stunt.bestDistance", "stunt.bestTwelve", "stunt.bestCombo" })
                PlayerPrefs.DeleteKey(k);
            foreach (var k in Tuning.EquipKeys()) PlayerPrefs.DeleteKey(k);
            StuntSkill.Reset();
            foreach (var g in PartColors) PlayerPrefs.DeleteKey(KeyPartColor + g.key);
            PlayerPrefs.Save();
        }
    }
}
