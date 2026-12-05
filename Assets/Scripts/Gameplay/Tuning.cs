using System.Collections.Generic;
using UnityEngine;

namespace Stunt
{
    /// <summary>Одна деталь тюнінгу: двигун, ступінь тюнінгу, електромотор чи контролер.</summary>
    public class TunePart
    {
        public string id, name, info;
        public int basePrice;
        /// <summary>Множники: тяга (розгін і підйом колеса), максимальна швидкість, ривок (Ctrl / зчеплення).</summary>
        public float power = 1f, top = 1f, punch = 1f;
        /// <summary>Звук: висота (оберти / виття мотора) і гучність.</summary>
        public float pitch = 1f, volume = 1f;

        public TunePart(string id, string name, int basePrice, string info,
            float power = 1f, float top = 1f, float punch = 1f, float pitch = 1f, float volume = 1f)
        {
            this.id = id; this.name = name; this.basePrice = basePrice; this.info = info;
            this.power = power; this.top = top; this.punch = punch; this.pitch = pitch; this.volume = volume;
        }
    }

    /// <summary>Група деталей, з якої стоїть одна (наприклад, «Двигун»). Перша — заводська, безкоштовна.</summary>
    public class TuneGroup
    {
        public string key, title;
        public TunePart[] parts;
        public TuneGroup(string key, string title, TunePart[] parts) { this.key = key; this.title = title; this.parts = parts; }
    }

    /// <summary>
    /// Тюнінг транспорту. Бензинові байки: двигун + тюнінг двигуна (стейджі).
    /// Електротранспорт: електромотор + контролер.
    /// Деталі купуються за бали окремо для кожного транспорту і ставляться в гаражі.
    /// На ходу байк їздить на копії свого профілю з урахуванням встановлених деталей.
    /// </summary>
    public static class Tuning
    {
        const string KeyEquip = "stunt.tune.";

        public static readonly TuneGroup PetrolEngines = new TuneGroup("engine", "Двигун", new[]
        {
            new TunePart("stock", "Заводський", 0, "Заводський мотор: рівна тяга, ресурсний."),
            new TunePart("sport", "Спорт", 2500, "Легший поршень, більший клапан: +15% тяги, крутиться вище.",
                power: 1.15f, top: 1.06f, punch: 1.1f, pitch: 1.06f, volume: 1.05f),
            new TunePart("race", "Рейсинг", 6000, "Гоночна голова і коротка шатунна група: +30% тяги, злий верх.",
                power: 1.3f, top: 1.12f, punch: 1.2f, pitch: 1.12f, volume: 1.1f),
            new TunePart("bigbore", "Великий об'єм", 11000, "Розточений циліндр: +50% тяги з низів, басовитий рокіт, рве колесо з місця.",
                power: 1.5f, top: 1.16f, punch: 1.35f, pitch: 0.9f, volume: 1.2f),
        });

        public static readonly TuneGroup PetrolStages = new TuneGroup("stage", "Тюнінг двигуна", new[]
        {
            new TunePart("stock", "Без тюнінгу", 0, "Заводський фільтр, глушник і карбюратор."),
            new TunePart("s1", "Стейдж 1", 1200, "Фільтр-нульовик і прямоточний вихлоп: +6% тяги, гучніше.",
                power: 1.06f, top: 1.02f, punch: 1.03f, pitch: 1.02f, volume: 1.15f),
            new TunePart("s2", "Стейдж 2", 3000, "Плюс більший карбюратор і жиклери: +12% тяги, швидша реакція на газ.",
                power: 1.12f, top: 1.05f, punch: 1.08f, pitch: 1.04f, volume: 1.22f),
            new TunePart("s3", "Стейдж 3", 6000, "Плюс спортивний розпредвал і запалювання: +20% тяги, крутиться до відсічки.",
                power: 1.2f, top: 1.08f, punch: 1.14f, pitch: 1.08f, volume: 1.3f),
        });

        public static readonly TuneGroup Motors = new TuneGroup("motor", "Електромотор", new[]
        {
            new TunePart("stock", "Заводський", 0, "Заводський мотор: тихий і економний."),
            new TunePart("boost", "Посилений", 2500, "Товстіша обмотка: +15% тяги, +6% швидкості.",
                power: 1.15f, top: 1.06f, punch: 1.05f, pitch: 1.05f),
            new TunePart("sport", "Спорт", 6000, "Сильніші магніти: +28% тяги, +12% швидкості, вищий свист.",
                power: 1.28f, top: 1.12f, punch: 1.1f, pitch: 1.12f, volume: 1.05f),
            new TunePart("race", "Рейс", 11000, "Гоночний мотор з рідинним охолодженням: +42% тяги, +18% швидкості.",
                power: 1.42f, top: 1.18f, punch: 1.15f, pitch: 1.2f, volume: 1.1f),
        });

        public static readonly TuneGroup Controllers = new TuneGroup("ctrl", "Контролер", new[]
        {
            new TunePart("stock", "Заводський", 0, "Заводський контролер: м'який старт, обмеження струму."),
            new TunePart("c60", "Спорт", 1500, "Більше струму на старті: +8% тяги, різкіший ривок.",
                power: 1.08f, top: 1.02f, punch: 1.15f, pitch: 1.02f),
            new TunePart("c90", "Рейс", 4000, "Прошивка без обмежень: +15% тяги, колесо вилітає від газу.",
                power: 1.15f, top: 1.05f, punch: 1.3f, pitch: 1.04f),
            new TunePart("c120", "Максимум", 8000, "Струм на межі: +22% тяги, вибуховий ривок, +8% швидкості.",
                power: 1.22f, top: 1.08f, punch: 1.45f, pitch: 1.06f, volume: 1.05f),
        });

        static readonly TuneGroup[] PetrolGroups = { PetrolEngines, PetrolStages };
        static readonly TuneGroup[] ElectricGroups = { Motors, Controllers };

        public static TuneGroup[] GroupsFor(EngineKind kind) => kind == EngineKind.Petrol ? PetrolGroups : ElectricGroups;

        /// <summary>Ціна деталі для транспорту: дорожчий транспорт — дорожчі деталі.</summary>
        public static int Price(TunePart part, int vehicle)
        {
            if (part.basePrice <= 0) return 0;
            int vp = vehicle >= 0 && vehicle < Progress.Vehicles.Length ? Progress.Vehicles[vehicle].price : 0;
            float k = Mathf.Lerp(0.5f, 1.4f, Mathf.Clamp01(vp / 18000f));
            return Mathf.RoundToInt(part.basePrice * k / 50f) * 50;
        }

        public static ShopItem Item(TunePart part, TuneGroup group, int vehicle)
        {
            string vid = Progress.Vehicles[vehicle].id;
            return new ShopItem($"tune.{vid}.{group.key}.{part.id}", part.name, Price(part, vehicle), part.info);
        }

        public static bool Owned(TunePart part, TuneGroup group, int vehicle) => Progress.IsUnlocked(Item(part, group, vehicle));

        static string EquipKey(TuneGroup group, int vehicle) => KeyEquip + Progress.Vehicles[vehicle].id + "." + group.key;

        /// <summary>Яка деталь з групи стоїть на транспорті (0 — заводська).</summary>
        public static int Equipped(TuneGroup group, int vehicle)
        {
            if (vehicle < 0 || vehicle >= Progress.Vehicles.Length) return 0;
            int i = Mathf.Clamp(PlayerPrefs.GetInt(EquipKey(group, vehicle), 0), 0, group.parts.Length - 1);
            return Owned(group.parts[i], group, vehicle) ? i : 0;
        }

        public static void Equip(TuneGroup group, int vehicle, int part)
        {
            PlayerPrefs.SetInt(EquipKey(group, vehicle), part);
            PlayerPrefs.Save();
        }

        /// <summary>Копія профілю з урахуванням встановлених деталей (оригінальний ассет не змінюється).</summary>
        public static VehicleProfile Build(VehicleProfile baseProfile, int vehicle)
        {
            if (baseProfile == null) return null;
            Combine(baseProfile.engineKind, vehicle, out float power, out float top, out float punch, out float pitch, out float volume);
            var p = Object.Instantiate(baseProfile);
            p.name = baseProfile.name + " (тюнінг)";
            p.hideFlags = HideFlags.DontSave;
            p.maxSpeedKmh *= top;
            p.maxAccel *= power;
            // Підйом колеса росте м'якше, ніж тяга, щоб вілі лишалось керованим.
            p.wheelieTorque *= 1f + (power - 1f) * 0.45f;
            p.popImpulse *= punch;
            p.clutchPopImpulse *= punch;
            p.motorPitch *= pitch;
            p.revScale *= pitch;
            p.engineVolume = Mathf.Clamp01(p.engineVolume * volume);
            StuntSkill.Apply(p);
            return p;
        }

        public static void Combine(EngineKind kind, int vehicle, out float power, out float top, out float punch, out float pitch, out float volume)
        {
            power = top = punch = pitch = volume = 1f;
            foreach (var g in GroupsFor(kind))
            {
                var part = g.parts[Equipped(g, vehicle)];
                power *= part.power; top *= part.top; punch *= part.punch; pitch *= part.pitch; volume *= part.volume;
            }
        }

        /// <summary>Усі деталі всіх транспортів як предмети магазину (для хмарного збереження).</summary>
        public static IEnumerable<ShopItem> AllItems()
        {
            for (int v = 0; v < Progress.Vehicles.Length; v++)
                foreach (var g in new[] { PetrolEngines, PetrolStages, Motors, Controllers })
                    foreach (var part in g.parts)
                        if (part.basePrice > 0) yield return Item(part, g, v);
        }

        /// <summary>Ключі вибору деталей (для хмарного збереження і скидання).</summary>
        public static IEnumerable<string> EquipKeys()
        {
            for (int v = 0; v < Progress.Vehicles.Length; v++)
                foreach (var g in new[] { PetrolEngines, PetrolStages, Motors, Controllers })
                    yield return EquipKey(g, v);
        }
    }
}
