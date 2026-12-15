using CarReliability.Data;
using CarReliability.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Services;

/// <summary>
/// ДЕМО БАЗА ДАННИ — за да може сайтът да се покаже с всички функции:
///  • 40 демо потребители (никнейм „Демо_...“, парола test123);
///  • ~7 000 отзива за ~390 модела и ~1 500 поколения (всички марки, популярните модели в България с повече отзиви);
///  • звезди, коментари, следени модели, съобщения в чата и история на влизанията.
/// Стойностите са генерирани (не са истински отзиви): надеждността зависи от марката, модела, поколението,
/// двигателя, скоростната кутия и възрастта на колата, така че класациите, графиките и сравнението изглеждат реалистично.
/// Всички демо отзиви са отбелязани с „[Демо данни]“, а потребителите — с IsTestAccount (значка „демо“).
/// Администраторът може да ги изтрие или добави отново: Админ → Каталог и демо данни.
/// </summary>
public class TestDataSeeder
{
    public const string Marker = "[Демо данни]";
    public const string NicknamePrefix = "Демо_";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConfiguration _config;
    private readonly ILogger<TestDataSeeder> _logger;

    public TestDataSeeder(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IConfiguration config, ILogger<TestDataSeeder> logger)
    {
        _db = db;
        _userManager = userManager;
        _config = config;
        _logger = logger;
    }

    private static readonly string[] FirstNames =
    {
        "Иван", "Мария", "Георги", "Елена", "Петър", "Десислава", "Николай", "Ани", "Димитър", "Цветелина",
        "Стефан", "Гергана", "Христо", "Радостина", "Мартин", "Виктория", "Александър", "Йоана", "Борислав", "Калина",
        "Тодор", "Нели", "Васил", "Силвия", "Емил", "Теодора", "Пламен", "Михаела", "Красимир", "Яна",
        "Любомир", "Габриела", "Владимир", "Симона", "Ивайло", "Даниела", "Росен", "Кристина", "Явор", "Надя"
    };

    // Склонност към надеждност на марката (+ по-надеждна, − по-проблемна) — приблизителна,
    // по обществено известни класации за надеждност; служи само за правдоподобни демо стойности.
    private static readonly Dictionary<string, double> BrandBias = new()
    {
        ["Lexus"] = 1.5, ["Toyota"] = 1.4, ["Mazda"] = 1.1, ["Honda"] = 1.0, ["Suzuki"] = 0.9, ["Subaru"] = 0.7,
        ["Mitsubishi"] = 0.6, ["Isuzu"] = 0.6, ["Kia"] = 0.6, ["Hyundai"] = 0.5, ["Skoda"] = 0.4, ["Porsche"] = 0.4,
        ["Volvo"] = 0.3, ["Dacia"] = 0.2, ["Seat"] = 0.1, ["Volkswagen"] = 0.1, ["Audi"] = 0.0, ["Cupra"] = 0.0,
        ["Tesla"] = 0.0, ["Nissan"] = -0.1, ["Infiniti"] = -0.1, ["Polestar"] = -0.1, ["Mercedes-Benz"] = -0.2,
        ["BMW"] = -0.3, ["MG"] = -0.3, ["SsangYong"] = -0.3, ["Geely"] = -0.3, ["Ford"] = -0.3, ["Saab"] = -0.4,
        ["Mini"] = -0.5, ["Opel"] = -0.5, ["Peugeot"] = -0.6, ["Renault"] = -0.7, ["Citroen"] = -0.8, ["Fiat"] = -0.8,
        ["DS"] = -0.8, ["Smart"] = -0.8, ["Chevrolet"] = -0.8, ["Daewoo"] = -1.0, ["Jeep"] = -1.0, ["Chrysler"] = -1.0,
        ["Dodge"] = -1.0, ["Lancia"] = -1.0, ["Alfa Romeo"] = -1.1, ["Jaguar"] = -1.2, ["Lada"] = -1.2, ["Land Rover"] = -1.5
    };

    private static readonly HashSet<string> Premium = new() { "Audi", "BMW", "Mercedes-Benz", "Porsche", "Land Rover", "Jaguar", "Lexus", "Volvo", "Infiniti", "Tesla", "Polestar", "Mini", "Alfa Romeo", "DS" };

    // Най-популярните модели в България — получават повече отзиви (и малка корекция на надеждността, ако е известна)
    private static readonly Dictionary<(string, string), double> Popular = new()
    {
        [("Volkswagen", "Golf")] = 0.2, [("Volkswagen", "Passat")] = -0.1, [("Volkswagen", "Polo")] = 0.1, [("Volkswagen", "Touran")] = 0, [("Volkswagen", "Tiguan")] = 0,
        [("Skoda", "Octavia")] = 0.2, [("Skoda", "Fabia")] = 0.2, [("Skoda", "Superb")] = 0.1,
        [("Audi", "A4")] = 0, [("Audi", "A6")] = -0.2, [("Audi", "A3")] = 0.1, [("Audi", "Q5")] = -0.1,
        [("BMW", "3 Series")] = 0, [("BMW", "5 Series")] = -0.1, [("BMW", "X5")] = -0.4, [("BMW", "1 Series")] = 0, [("BMW", "X3")] = -0.1,
        [("Mercedes-Benz", "C-Class")] = 0, [("Mercedes-Benz", "E-Class")] = 0.1, [("Mercedes-Benz", "A-Class")] = -0.2, [("Mercedes-Benz", "M-Class")] = -0.4,
        [("Opel", "Astra")] = 0, [("Opel", "Corsa")] = 0.1, [("Opel", "Insignia")] = -0.2, [("Opel", "Zafira")] = -0.2,
        [("Ford", "Focus")] = 0, [("Ford", "Fiesta")] = 0.1, [("Ford", "Mondeo")] = -0.1, [("Ford", "Kuga")] = -0.2,
        [("Renault", "Clio")] = 0, [("Renault", "Megane")] = -0.2, [("Renault", "Scenic")] = -0.3, [("Renault", "Captur")] = 0,
        [("Peugeot", "206")] = 0.1, [("Peugeot", "207")] = -0.1, [("Peugeot", "308")] = 0, [("Peugeot", "3008")] = 0, [("Peugeot", "208")] = 0,
        [("Citroen", "C3")] = 0, [("Citroen", "C4")] = -0.1, [("Citroen", "Berlingo")] = 0.2,
        [("Toyota", "Corolla")] = 0.2, [("Toyota", "Yaris")] = 0.1, [("Toyota", "Auris")] = 0.1, [("Toyota", "Avensis")] = 0.1, [("Toyota", "RAV4")] = 0.1, [("Toyota", "C-HR")] = 0,
        [("Honda", "Civic")] = 0.1, [("Honda", "CR-V")] = 0.2, [("Honda", "Accord")] = 0.2, [("Honda", "Jazz")] = 0.3,
        [("Hyundai", "i30")] = 0.1, [("Hyundai", "Tucson")] = 0, [("Hyundai", "i20")] = 0.1, [("Hyundai", "Santa Fe")] = 0,
        [("Kia", "Ceed")] = 0.1, [("Kia", "Sportage")] = 0, [("Kia", "Rio")] = 0.1,
        [("Dacia", "Duster")] = 0.1, [("Dacia", "Sandero")] = 0.1, [("Dacia", "Logan")] = 0.3,
        [("Seat", "Leon")] = 0, [("Seat", "Ibiza")] = 0, [("Nissan", "Qashqai")] = -0.2, [("Nissan", "Micra")] = 0.2, [("Nissan", "X-Trail")] = 0,
        [("Mazda", "3")] = 0.1, [("Mazda", "6")] = 0, [("Mazda", "CX-5")] = 0.1, [("Fiat", "Punto")] = 0, [("Fiat", "500")] = 0, [("Fiat", "Panda")] = 0.3,
        [("Mitsubishi", "Outlander")] = 0, [("Mitsubishi", "Lancer")] = 0.2, [("Mitsubishi", "ASX")] = 0.1,
        [("Volvo", "XC60")] = 0, [("Volvo", "XC90")] = -0.2, [("Volvo", "V40")] = 0.1, [("Suzuki", "Swift")] = 0.2, [("Suzuki", "Vitara")] = 0.1,
        [("Subaru", "Forester")] = 0, [("Subaru", "Outback")] = 0, [("Land Rover", "Range Rover")] = -0.3, [("Alfa Romeo", "159")] = -0.2,
        [("Tesla", "Model 3")] = 0.2, [("Tesla", "Model S")] = -0.2
    };

    private static readonly Dictionary<DefectCategory, string[]> IssueTexts = new()
    {
        [DefectCategory.Engine] = new[] { "Теч на масло от капака на клапаните.", "Повишен разход на масло след 150 000 км.", "Сменена ангренажна верига преждевременно.", "Сменена водна помпа и термостат.", "Пукната запалителна бобина.", "Прегряване — сменен радиатор." },
        [DefectCategory.Transmission] = new[] { "Сменен съединител и двумасов маховик.", "Тракане при превключване на предавките.", "Ремонт на мехатрониката на автоматичната кутия.", "Сменено масло и филтър на кутията заради рязко превключване.", "Шум от лагер в скоростната кутия." },
        [DefectCategory.Suspension] = new[] { "Сменени тампони на окачването.", "Сменени носачи и шарнири.", "Шум от предните амортисьори.", "Сменени накрайници и биалетки.", "Износени лагери на колелата." },
        [DefectCategory.Electronics] = new[] { "Грешки по таблото заради датчици.", "Отказ на мултимедията.", "Проблем с централното заключване.", "Сменен датчик за ABS.", "Изтощаване на акумулатора при престой.", "Отказ на ел. стъкло." },
        [DefectCategory.Brakes] = new[] { "Сменени дискове и накладки по-рано от очакваното.", "Заяждане на спирачен апарат.", "Сменен ръчен спирачен механизъм." },
        [DefectCategory.Body] = new[] { "Корозия по праговете и калниците.", "Влага в багажника.", "Скърцащи пластмаси в салона.", "Ръжда по задния капак." },
        [DefectCategory.Climate] = new[] { "Повреда в компресора на климатика.", "Изтичане на фреон — сменен кондензатор.", "Отказ на вентилатора на парното." },
        [DefectCategory.FuelSystem] = new[] { "Запушен DPF филтър — почистен.", "Сменени дюзи (инжектори).", "Проблем с EGR клапана.", "Сменена горивна помпа.", "Сменен дебитомер." },
        [DefectCategory.Other] = new[] { "Сменен стартер.", "Сменен алтернатор.", "Скъсан ремък на допълнителните агрегати." }
    };

    private static readonly string[] Pros =
    {
        "Икономичен разход.", "Удобно окачване.", "Евтини и лесно достъпни части.", "Просторен салон.", "Голям багажник.",
        "Много добра шумоизолация.", "Пъргав двигател.", "Надежден в зимни условия.", "Добра видимост и лесно паркиране.",
        "Стабилен на магистрала.", "Качествени материали в салона.", "Лесен за поддръжка.", "Задържа добре цената си.", "Удобни седалки за дълъг път."
    };
    private static readonly string[] Cons =
    {
        "Скъпо обслужване в официален сервиз.", "Твърдо окачване на лоши пътища.", "Малко място отзад.", "Слаба мултимедия.",
        "Висок разход в града.", "Евтини материали в салона.", "Шумен на магистрала.", "Скъпи оригинални части.",
        "Слаба видимост назад.", "Малък багажник.", "Бавна автоматична кутия.", "Чувствителен към качеството на горивото."
    };
    private static readonly string[] CommentTemplates =
    {
        "Карам {model} вече {n} години — без сериозни проблеми.", "Внимавайте за ходовата част при покупка на {model} втора ръка.",
        "Добър избор за семейството, но обслужването не е евтино.", "Някой има ли опит с автоматичната кутия на {model}?",
        "Части за {brand} се намират лесно и не са скъпи.", "При мен разходът е около {l} литра в смесен режим.",
        "Купих го на {km} хил. км и досега само консумативи.", "Дизеловите версии искат повече внимание след 200 хил. км.",
        "Новото поколение е по-удобно, но старото беше по-здраво.", "Препоръчвам — за тези пари няма по-добро.",
        "Сменял съм съединител на {km} хил. км, иначе е ок.", "Ако търсите надеждна кола, вижте бензиновите версии без турбо."
    };

    public async Task<bool> HasTestDataAsync() => await _db.Users.AnyAsync(u => u.IsTestAccount);

    /// <summary>Има ли актуалната демо база (а не старите тестови данни от по-ранна версия)?</summary>
    public const int DemoEntryTarget = 10000;

    /// <summary>Актуалната демо база: демо потребители „Демо_...“ и ~10 000 отзива с цени (по-старите версии се заменят).</summary>
    public async Task<bool> HasCurrentDemoDataAsync() =>
        await _db.Users.AnyAsync(u => u.IsTestAccount && u.Nickname.StartsWith(NicknamePrefix))
        && await _db.CarEntries.CountAsync(e => e.User!.IsTestAccount && e.PurchasePrice != null) >= DemoEntryTarget * 8 / 10;

    private class GenInfo
    {
        public int Id { get; set; }
        public int ModelId { get; set; }
        public string Model { get; set; } = "";
        public string Brand { get; set; } = "";
        public int YearFrom { get; set; }
        public int YearTo { get; set; }
        public BodyType Body { get; set; }
    }

    private class EngineInfo
    {
        public int Id { get; set; }
        public int GenerationId { get; set; }
        public FuelType Fuel { get; set; }
        public int? PowerHp { get; set; }
        public int? Cc { get; set; }
        public string Transmission { get; set; } = "";
        public string Drive { get; set; } = "";
    }

    public async Task<int> SeedAsync()
    {
        if (await HasTestDataAsync()) return 0;
        var rnd = new Random(2026);
        var now = DateTime.UtcNow;
        var password = _config["TestData:Password"] ?? "test123";

        // 1. Демо потребители
        _logger.LogInformation("Създаване на демо базата данни (~10 000 коли, отнема около минута)...");
        var users = new List<ApplicationUser>();
        for (var i = 0; i < FirstNames.Length; i++)
        {
            var email = $"demo{i + 1}@test.bg";
            var user = new ApplicationUser
            {
                UserName = email, Email = email, EmailConfirmed = true, IsTestAccount = true,
                Nickname = NicknamePrefix + FirstNames[i],
                RegisteredAt = now.AddDays(-rnd.Next(30, 700))
            };
            var result = await _userManager.CreateAsync(user, password);
            if (!result.Succeeded) continue;
            await _userManager.AddToRoleAsync(user, "User");
            users.Add(user);
        }
        // кратък адрес за вход при демонстрация
        if (users.Count > 0) await AddShortLoginAsync(users[0], "ivan@test.bg");
        if (users.Count == 0) return 0;

        // 2. Каталогът (само нужните полета)
        var gens = await _db.CarGenerations
            .Where(g => g.Source == CatalogSources.AutoEvolution && g.YearTo >= 1998 && g.YearFrom <= now.Year)
            .Select(g => new GenInfo { Id = g.Id, ModelId = g.CarModelId, Model = g.CarModel!.Name, Brand = g.CarModel.CarBrand!.Name, YearFrom = g.YearFrom, YearTo = g.YearTo, Body = g.BodyType })
            .ToListAsync();
        var genIds = gens.Select(g => g.Id).ToHashSet();
        var engines = (await _db.CarEngines
                .Select(e => new EngineInfo { Id = e.Id, GenerationId = e.CarGenerationId, Fuel = e.FuelType, PowerHp = e.PowerHp, Cc = e.DisplacementCc, Transmission = e.Transmission, Drive = e.DriveType })
                .ToListAsync())
            .Where(e => genIds.Contains(e.GenerationId))
            .GroupBy(e => e.GenerationId)
            .ToDictionary(g => g.Key, g => g.ToList());
        gens = gens.Where(g => engines.ContainsKey(g.Id)).ToList();

        double BiasOf(int modelId, string brand, string model) =>
            BrandBias.GetValueOrDefault(brand, 0) + Popular.GetValueOrDefault((brand, model), 0)
            + (new Random(modelId * 7919).NextDouble() - 0.5) * 0.6;

        var entries = new List<CarEntry>();
        CarEntry MakeEntry(GenInfo gen, EngineInfo engine)
        {
            var bias = BiasOf(gen.ModelId, gen.Brand, gen.Model);
            var genOffset = (new Random(gen.Id * 104729).NextDouble() - 0.5) * 1.4; // поколенията се различават
            var yearTo = Math.Min(gen.YearTo, now.Year - 1);
            var year = yearTo < gen.YearFrom ? gen.YearFrom : rnd.Next(gen.YearFrom, yearTo + 1);
            var age = Math.Max(1, now.Year - year);

            var engineAdj = EngineAdjustment(gen.Brand, engine.Fuel, engine.PowerHp, engine.Cc, engine.Transmission, year);
            var score = 7.0 + bias + genOffset + engineAdj - age * 0.07 + (rnd.NextDouble() - 0.5) * 2.4;
            var rating = (int)Math.Clamp(Math.Round(score), 1, 10);

            var defects = PickDefects(rnd, rating, engine.Fuel, engine.Transmission, age, out var issues);
            var defectCount = EnumText.DefectCount(defects);

            var cost = (280 + age * 32 + defectCount * 210) * (Premium.Contains(gen.Brand) ? 1.55 : 1.0)
                       * engine.Fuel switch { FuelType.Electric => 0.55, FuelType.Hybrid => 0.85, FuelType.PlugInHybrid => 0.9, FuelType.LPG => 0.95, _ => 1.0 }
                       * (0.75 + rnd.NextDouble() * 0.5);
            // пробегът варира силно — за да има коли с малък и с много голям пробег
            var mileagePerYear = rnd.Next(6000, 26000) * (engine.Fuel is FuelType.Diesel or FuelType.LPG or FuelType.CNG ? 1.3 : 1.0);

            // US20: цена при покупка — нова цена по мощност/клас, намалена с годините до покупката
            var newPrice = (14000 + (engine.PowerHp ?? 110) * 95.0)
                           * (Premium.Contains(gen.Brand) ? 1.45 : 1.0)
                           * gen.Body switch { BodyType.Suv => 1.12, BodyType.Van => 1.05, BodyType.Pickup => 1.1, BodyType.Coupe or BodyType.Convertible => 1.15, _ => 1.0 }
                           * (engine.Fuel == FuelType.Electric ? 1.25 : 1.0);
            var ageAtPurchase = rnd.Next(0, age);
            var price = Math.Max(600, newPrice * Math.Pow(0.86, ageAtPurchase) * (0.85 + rnd.NextDouble() * 0.3));
            var verified = rnd.NextDouble() < 0.35;

            return new CarEntry
            {
                CarModelId = gen.ModelId,
                CarGenerationId = gen.Id,
                CarEngineId = engine.Id,
                Year = year,
                Mileage = (int)Math.Min(age * mileagePerYear / 1000, 650) * 1000,
                MaintenanceCost = (decimal)(Math.Round(Math.Max(120, cost) / 10) * 10),
                ReliabilityRating = rating,
                PurchasePrice = rnd.NextDouble() < 0.88 ? (decimal)(Math.Round(price / 100) * 100) : null,
                IsVerified = verified,
                VinMasked = verified ? "DEM**********" + rnd.Next(1000, 9999) : null,
                VerifiedAt = verified ? now.AddDays(-rnd.Next(1, 300)) : null,
                Defects = defects,
                CommonIssues = issues.Count > 0 ? string.Join(" ", issues) : null,
                Pros = Pros[rnd.Next(Pros.Length)] + " " + Pros[rnd.Next(Pros.Length)],
                Cons = Cons[rnd.Next(Cons.Length)],
                Comment = $"{Marker} Генериран отзив за демонстрация на сайта.",
                UserId = users[rnd.Next(users.Count)].Id,
                CreatedAt = now.AddDays(-rnd.Next(1, 365)).AddMinutes(-rnd.Next(0, 1440))
            };
        }

        // 3. Избор на модели: популярните + най-представените модели на всяка марка
        var chosen = new List<(int ModelId, string Brand, string Model, bool IsPopular)>();
        foreach (var brandGroup in gens.GroupBy(g => g.ModelId).GroupBy(m => m.First().Brand))
        {
            var cap = brandGroup.Count() > 40 ? 15 : 10;
            var ranked = brandGroup
                .OrderByDescending(m => Popular.ContainsKey((brandGroup.Key, m.First().Model)))
                .ThenByDescending(m => m.Count())
                .ToList();
            foreach (var m in ranked.Take(cap).Concat(ranked.Skip(cap).Where(m => Popular.ContainsKey((brandGroup.Key, m.First().Model)))))
                chosen.Add((m.Key, brandGroup.Key, m.First().Model, Popular.ContainsKey((brandGroup.Key, m.First().Model))));
        }

        // 4. Отзиви за избраните модели (по няколко поколения на модел)
        foreach (var (modelId, _, _, isPopular) in chosen)
        {
            var modelGens = gens.Where(g => g.ModelId == modelId)
                .OrderByDescending(g => g.YearTo).Take(isPopular ? 7 : 5).ToList();
            foreach (var gen in modelGens)
            {
                var count = isPopular ? rnd.Next(7, 15) : rnd.Next(3, 7);
                var genEngines = engines[gen.Id];
                for (var i = 0; i < count; i++)
                    entries.Add(MakeEntry(gen, genEngines[rnd.Next(genEngines.Count)]));
            }
        }

        // 5. Гарантирано покритие на всеки критерий от търсачката (редки горива, купета, задвижване)
        var engineLookup = engines.Values.SelectMany(x => x).ToDictionary(e => e.Id);
        var genLookup = gens.ToDictionary(g => g.Id);
        void Ensure(string what, Func<GenInfo, EngineInfo, bool> match, int target)
        {
            var have = entries.Count(e => match(genLookup[e.CarGenerationId], engineLookup[e.CarEngineId]));
            if (have >= target) return;
            var pairs = gens.SelectMany(g => engines[g.Id].Where(e => match(g, e)).Select(e => (Gen: g, Engine: e))).ToList();
            if (pairs.Count == 0) return;
            for (var i = have; i < target; i++)
            {
                var (g, e) = pairs[rnd.Next(pairs.Count)];
                entries.Add(MakeEntry(g, e));
            }
            _logger.LogInformation("  демо: допълнени {Count} коли — {What}", target - have, what);
        }
        Ensure("хибрид", (g, e) => e.Fuel == FuelType.Hybrid, 350);
        Ensure("plug-in хибрид", (g, e) => e.Fuel == FuelType.PlugInHybrid, 120);
        Ensure("електрически", (g, e) => e.Fuel == FuelType.Electric, 300);
        Ensure("газ (LPG)", (g, e) => e.Fuel == FuelType.LPG, 40);
        Ensure("метан (CNG)", (g, e) => e.Fuel == FuelType.CNG, 100);
        Ensure("кабрио", (g, e) => g.Body == BodyType.Convertible, 280);
        Ensure("купе", (g, e) => g.Body == BodyType.Coupe, 350);
        Ensure("комби", (g, e) => g.Body == BodyType.Wagon, 400);
        Ensure("ван / миниван", (g, e) => g.Body == BodyType.Van, 220);
        Ensure("пикап", (g, e) => g.Body == BodyType.Pickup, 160);
        Ensure("задно задвижване", (g, e) => e.Drive == "Задно", 700);
        Ensure("автоматична кутия", (g, e) => !e.Transmission.Contains("ръчна") && !e.Transmission.StartsWith("Не е"), 3000);
        Ensure("коли от 1998–2004", (g, e) => g.YearFrom <= 2004, 600);

        // 6. Още отзиви за случайни модели, за да стигнем ~10 000 и да има данни за почти всеки модел
        var usedModels = entries.Select(e => e.CarModelId).ToHashSet();
        var unused = gens.Where(g => !usedModels.Contains(g.ModelId)).GroupBy(g => g.ModelId).Select(x => x.First()).ToList();
        foreach (var g in unused.OrderBy(_ => rnd.Next()).Take(Math.Max(0, (DemoEntryTarget - entries.Count) / 2)))
        {
            for (var i = 0; i < 2; i++) entries.Add(MakeEntry(g, engines[g.Id][rnd.Next(engines[g.Id].Count)]));
        }
        while (entries.Count < DemoEntryTarget)
        {
            var g = gens[rnd.Next(gens.Count)];
            entries.Add(MakeEntry(g, engines[g.Id][rnd.Next(engines[g.Id].Count)]));
        }
        var modelBias = gens.GroupBy(g => g.ModelId).ToDictionary(x => x.Key, x => BiasOf(x.Key, x.First().Brand, x.First().Model));
        chosen = entries.Select(e => e.CarModelId).Distinct()
            .Select(id => { var g = gens.First(x => x.ModelId == id); return (id, g.Brand, g.Model, Popular.ContainsKey((g.Brand, g.Model))); })
            .ToList();
        _logger.LogInformation("  демо: {Entries} отзива за {Models} модела — записване...", entries.Count, chosen.Count);

        // Записваме на части — по-бързо за облачна база
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var chunk in entries.Chunk(1000))
        {
            _db.CarEntries.AddRange(chunk);
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        // 7. Звезди, коментари, следени модели
        foreach (var (modelId, brand, modelName, isPopular) in chosen)
        {
            var bias = modelBias[modelId];
            foreach (var user in users.OrderBy(_ => rnd.Next()).Take(isPopular ? rnd.Next(5, 16) : rnd.Next(1, 4)))
            {
                var stars = (int)Math.Clamp(Math.Round(3.4 + bias * 0.8 + (rnd.NextDouble() - 0.5) * 1.8), 1, 5);
                _db.ModelRatings.Add(new ModelRating { CarModelId = modelId, UserId = user.Id, Stars = stars, CreatedAt = now.AddDays(-rnd.Next(1, 300)) });
            }
            var comments = isPopular ? rnd.Next(1, 5) : (rnd.NextDouble() < 0.25 ? 1 : 0);
            for (var i = 0; i < comments; i++)
            {
                var text = CommentTemplates[rnd.Next(CommentTemplates.Length)]
                    .Replace("{model}", modelName).Replace("{brand}", brand)
                    .Replace("{n}", rnd.Next(2, 9).ToString()).Replace("{km}", (rnd.Next(6, 25) * 10).ToString())
                    .Replace("{l}", (rnd.Next(50, 95) / 10.0).ToString("0.0"));
                _db.ModelComments.Add(new ModelComment
                {
                    CarModelId = modelId, UserId = users[rnd.Next(users.Count)].Id,
                    Text = $"{Marker} {text}", CreatedAt = now.AddDays(-rnd.Next(1, 200)).AddMinutes(-rnd.Next(0, 1440))
                });
            }
            if (rnd.NextDouble() < (isPopular ? 0.5 : 0.05))
                _db.ModelFollows.Add(new ModelFollow { CarModelId = modelId, UserId = users[rnd.Next(users.Count)].Id });
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        // 8. Разговори в чата
        var dialogs = new[]
        {
            new[] { "Здравей! Видях отзива ти — колко ти излиза поддръжката на година?", "Здрасти! Около 600 €, без неочаквани ремонти.", "Благодаря, мисля си да си взема същия модел." },
            new[] { "Здравей, каква гума караш през зимата?", "Michelin Alpin, доволен съм.", "Супер, мерси!" },
            new[] { "Имаше ли проблеми с кутията?", "Една смяна на масло на 120 хил. км и толкова.", "Ясно, благодаря за информацията." }
        };
        for (var i = 0; i + 1 < users.Count && i < 12; i += 2)
        {
            var dialog = dialogs[(i / 2) % dialogs.Length];
            var t = now.AddDays(-rnd.Next(1, 30));
            for (var j = 0; j < dialog.Length; j++)
            {
                t = t.AddMinutes(rnd.Next(2, 50));
                var (from, to) = j % 2 == 0 ? (users[i], users[i + 1]) : (users[i + 1], users[i]);
                _db.ChatMessages.Add(new ChatMessage { SenderId = from.Id, ReceiverId = to.Id, Text = dialog[j], SentAt = t, IsRead = true });
            }
        }

        // 9. Примерен гараж на първия демо потребител (Иван) — срокове, които наближават, за да се видят напомнянията (US17)
        var today = DateOnly.FromDateTime(DateTime.Now);
        async Task AddGarageCar(string brand, string model, int year, int mileage, int? serviceKm, int? inspectionDays, int? insuranceDays, int? vignetteDays, string? nickname)
        {
            var m = await _db.CarModels.FirstOrDefaultAsync(x => x.CarBrand!.Name == brand && x.Name == model);
            if (m == null) return;
            var g = await _db.CarGenerations.Where(x => x.CarModelId == m.Id && x.YearFrom <= year && x.YearTo >= year && x.Source == CatalogSources.AutoEvolution)
                .OrderBy(x => x.Name).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            _db.GarageCars.Add(new GarageCar
            {
                UserId = users[0].Id, CarModelId = m.Id, CarGenerationId = g, Year = year, Mileage = mileage, Nickname = nickname,
                NextServiceKm = serviceKm,
                InspectionDue = inspectionDays.HasValue ? today.AddDays(inspectionDays.Value) : null,
                InsuranceDue = insuranceDays.HasValue ? today.AddDays(insuranceDays.Value) : null,
                VignetteDue = vignetteDays.HasValue ? today.AddDays(vignetteDays.Value) : null,
                NextServiceDate = today.AddDays(95),
                Notes = $"{Marker} Примерна кола в гаража."
            });
        }
        await AddGarageCar("Toyota", "Corolla", 2016, 148500, 149700, 12, 45, -3, "Семейната кола");
        await AddGarageCar("Volkswagen", "Golf", 2011, 231000, 240000, 160, 20, 200, null);

        // 10. История на влизанията
        foreach (var user in users)
        {
            for (var i = 0; i < rnd.Next(3, 11); i++)
            {
                var ok = rnd.NextDouble() > 0.12;
                _db.LoginRecords.Add(new LoginRecord
                {
                    UserId = user.Id, Nickname = user.Nickname, Login = user.Email!, Method = "Парола (демо)",
                    LoggedAt = now.AddDays(-rnd.Next(0, 90)).AddMinutes(-rnd.Next(0, 1440)),
                    IpAddress = $"192.168.{rnd.Next(0, 3)}.{rnd.Next(2, 250)}", UserAgent = "Демо данни",
                    Succeeded = ok, FailureReason = ok ? null : "Грешна парола"
                });
            }
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.AutoDetectChangesEnabled = true;

        _logger.LogInformation("Демо базата е готова: {Users} потребители, {Models} модела, {Entries} отзива.", users.Count, chosen.Count, entries.Count);
        return entries.Count;
    }

    /// <summary>Двигател и кутия: хибридите и атмосферните бензинови са по-надеждни, мощните, малките турбо и DSG — по-проблемни.</summary>
    private static double EngineAdjustment(string brand, FuelType fuel, int? hp, int? cc, string transmission, int year)
    {
        var adj = 0.0;
        var japanese = brand is "Toyota" or "Lexus" or "Honda" or "Mazda";
        switch (fuel)
        {
            case FuelType.Hybrid: adj += japanese ? 0.6 : 0.2; break;
            case FuelType.PlugInHybrid: adj -= 0.1; break;
            case FuelType.Electric: adj += 0.2; break;
            case FuelType.Diesel: adj += year >= 2010 ? -0.25 : 0.1; break; // DPF при по-новите
        }
        if (hp > 300) adj -= 0.4;
        else if (hp > 220) adj -= 0.2;
        if (fuel == FuelType.Petrol && cc is > 0 and <= 1400 && year >= 2012) adj -= 0.2; // малки турбо двигатели
        var t = transmission.ToLowerInvariant();
        if (t.Contains("двоен съединител") || t.Contains("dsg") || t.Contains("автоматизирана")) adj -= 0.35;
        else if (t.Contains("cvt") && !japanese) adj -= 0.2;
        return adj;
    }

    private static DefectCategory PickDefects(Random rnd, int rating, FuelType fuel, string transmission, int age, out List<string> issues)
    {
        issues = new List<string>();
        var count = Math.Clamp((int)Math.Round((10 - rating) / 2.3 + (rnd.NextDouble() - 0.5)), 0, 5);
        var defects = DefectCategory.None;
        var t = transmission.ToLowerInvariant();
        for (var i = 0; i < count; i++)
        {
            // тегла по категории според горивото, кутията и възрастта
            var weights = new List<(DefectCategory Cat, double W)>
            {
                (DefectCategory.Engine, fuel == FuelType.Electric ? 0.2 : 2.0),
                (DefectCategory.Transmission, t.Contains("двоен съединител") || t.Contains("dsg") || t.Contains("автоматизирана") ? 2.5 : 1.0),
                (DefectCategory.Suspension, 2.0 + age * 0.05),
                (DefectCategory.Electronics, fuel is FuelType.Electric or FuelType.PlugInHybrid ? 3.0 : 1.6),
                (DefectCategory.Brakes, 1.0),
                (DefectCategory.Body, age > 12 ? 1.8 : 0.4),
                (DefectCategory.Climate, 0.8),
                (DefectCategory.FuelSystem, fuel == FuelType.Diesel ? 2.5 : fuel == FuelType.Electric ? 0 : 0.7),
                (DefectCategory.Other, 0.6)
            };
            var roll = rnd.NextDouble() * weights.Sum(w => w.W);
            foreach (var (cat, w) in weights)
            {
                roll -= w;
                if (roll > 0) continue;
                if (!defects.HasFlag(cat))
                {
                    defects |= cat;
                    var texts = IssueTexts[cat];
                    issues.Add(texts[rnd.Next(texts.Length)]);
                }
                break;
            }
        }
        return defects;
    }

    private async Task AddShortLoginAsync(ApplicationUser user, string email)
    {
        // първият демо потребител може да влиза и с по-лесния адрес ivan@test.bg
        if (await _userManager.FindByEmailAsync(email) != null) return;
        user.Email = email;
        user.UserName = email;
        await _userManager.UpdateAsync(user);
    }

    /// <summary>Изтрива демо (тестовите) потребители и всичко, което са създали.</summary>
    public async Task<int> RemoveAsync()
    {
        var testUsers = await _db.Users.Where(u => u.IsTestAccount).ToListAsync();
        foreach (var user in testUsers)
            await _userManager.DeleteAsync(user);
        return testUsers.Count;
    }
}
