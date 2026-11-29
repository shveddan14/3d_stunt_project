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
            new ShopItem("vehicle.pitbike", "Пітбайк", 3000, "Бензин, 4 передачі на автоматі. Тарахкотить і рве колесо."),
            new ShopItem("vehicle.ebike", "Електробайк", 8000, "Найпотужніший: різкий момент, найдовші вілі."),
        };

        /// <summary>Порядок — як точки SpawnSelector: 0 парковка, 1 місто.</summary>
        public static readonly ShopItem[] Places =
        {
            new ShopItem("place.parking", "Парковка", 0, "Лежачі поліцейські, конуси, коло для вілі."),
            new ShopItem("place.city", "Місто", 5000, "Трафік, світлофори, пішоходи. Трюк «вілі між машинами»."),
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
            new ShopItem("helmet.white", "Білий", 0, color: new Color(0.95f, 0.95f, 0.95f)),
            new ShopItem("helmet.black", "Чорний", 500, color: new Color(0.07f, 0.07f, 0.08f)),
            new ShopItem("helmet.red", "Червоний", 700, color: new Color(0.85f, 0.1f, 0.1f)),
            new ShopItem("helmet.neon", "Неон", 1200, color: new Color(0.8f, 1f, 0.1f)),
            new ShopItem("helmet.chrome", "Хром", 2500, color: new Color(0.75f, 0.77f, 0.8f)),
        };

        public static readonly ShopItem[] Jackets =
        {
            new ShopItem("jacket.blue", "Синя", 0, color: new Color(0.12f, 0.3f, 0.75f)),
            new ShopItem("jacket.black", "Чорна", 500, color: new Color(0.08f, 0.08f, 0.09f)),
            new ShopItem("jacket.red", "Червона", 700, color: new Color(0.75f, 0.1f, 0.1f)),
            new ShopItem("jacket.orange", "Помаранчева", 700, color: new Color(0.95f, 0.45f, 0.08f)),
            new ShopItem("jacket.white", "Біла", 1000, color: new Color(0.9f, 0.9f, 0.9f)),
        };

        public static int Credits => PlayerPrefs.GetInt(KeyCredits, 0);

        public static void AddCredits(int amount)
        {
            if (amount <= 0) return;
            PlayerPrefs.SetInt(KeyCredits, Credits + amount);
            PlayerPrefs.Save();
        }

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
    }
}
