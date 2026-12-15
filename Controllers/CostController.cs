using CarReliability.Data;
using CarReliability.Models;
using CarReliability.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Controllers;

public class CostDefaults
{
    public string FuelKind { get; set; } = "petrol";   // petrol | diesel | lpg | cng | electric | hybrid | phev
    public string FuelUnit { get; set; } = "л";
    public double Consumption { get; set; } = 7;       // на 100 км
    public double FuelPrice { get; set; } = 1.30;      // € за литър / kWh / кг
    public int Maintenance { get; set; } = 700;        // € на година
    public string MaintenanceSource { get; set; } = "типична стойност";
    public int Insurance { get; set; } = 250;          // гражданска отговорност, € на година
    public int Tax { get; set; } = 150;                // данък МПС, € на година
    public int Fixed { get; set; } = 80;               // винетка + ГТП, € на година
    public int? PurchasePrice { get; set; }
    public string? PriceSource { get; set; }
    public int Depreciation { get; set; } = 12;        // % загуба на стойност на година
    public int KmPerYear { get; set; } = 15000;
    public int Years { get; set; } = 5;
    public int? PowerHp { get; set; }
    public int CarAge { get; set; } = 8;
}

public class CostViewModel
{
    public int? BrandId { get; set; }
    public int? ModelId { get; set; }
    public int? GenerationId { get; set; }
    public string? Engine { get; set; }
    public int? Year { get; set; }
    public List<SelectListItem> Brands { get; set; } = new();
    public List<SelectListItem> Models { get; set; } = new();
    public List<SelectListItem> Generations { get; set; } = new();
    public List<SelectListItem> Engines { get; set; } = new();
    public string? CarTitle { get; set; }
    public CostDefaults Defaults { get; set; } = new();
}

/// <summary>US18: калкулатор на общата цена на притежание за 1–10 години
/// (гориво/ток, поддръжка, застраховка, данък, винетка и ГТП, загуба на стойност).</summary>
public class CostController : Controller
{
    private readonly ApplicationDbContext _context;

    public CostController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(int? brandId, int? modelId, int? generationId, string? engine, int? year, int? km)
    {
        var vm = new CostViewModel { BrandId = brandId, ModelId = modelId, GenerationId = generationId, Engine = engine, Year = year };

        if (generationId.HasValue && await _context.CarGenerations.FindAsync(generationId.Value) is CarGeneration g0)
            vm.ModelId = g0.CarModelId;
        else vm.GenerationId = null;
        if (vm.ModelId.HasValue && await _context.CarModels.FindAsync(vm.ModelId.Value) is CarModel m0)
            vm.BrandId = m0.CarBrandId;
        else vm.ModelId = null;

        vm.Brands = await _context.CarBrands.OrderBy(b => b.Name).Select(b => new SelectListItem(b.Name, b.Id.ToString())).ToListAsync();
        if (vm.BrandId.HasValue)
            vm.Models = await _context.CarModels.Where(m => m.CarBrandId == vm.BrandId).OrderBy(m => m.Name)
                .Select(m => new SelectListItem(m.Name, m.Id.ToString())).ToListAsync();

        CarGeneration? gen = null;
        CarModel? model = null;
        if (vm.ModelId.HasValue)
        {
            model = await _context.CarModels.Include(m => m.CarBrand).FirstAsync(m => m.Id == vm.ModelId);
            var gens = await _context.CarGenerations.Where(x => x.CarModelId == vm.ModelId).OrderBy(x => x.YearFrom).ThenBy(x => x.Name).ToListAsync();
            vm.Generations = gens.Select(x => new SelectListItem(x.DisplayName + " · " + EnumText.Body(x.BodyType), x.Id.ToString())).ToList();
            // без избрано поколение — вземаме най-новото
            gen = gens.FirstOrDefault(x => x.Id == vm.GenerationId)
                  ?? gens.Where(x => !year.HasValue || (x.YearFrom <= year && x.YearTo >= year)).OrderByDescending(x => x.YearTo).FirstOrDefault();
        }

        CarEngine? eng = null;
        if (gen != null)
        {
            var engines = await _context.CarEngines.Where(e => e.CarGenerationId == gen.Id).ToListAsync();
            vm.Engines = engines.GroupBy(e => e.Name).Select(x => x.First())
                .OrderBy(e => e.FuelType).ThenBy(e => e.PowerHp ?? 0)
                .Select(e => new SelectListItem($"{e.Name} — {EnumText.Fuel(e.FuelType)}", e.Name)).ToList();
            eng = engines.FirstOrDefault(e => e.Name == engine)
                  ?? engines.GroupBy(e => e.Name).OrderByDescending(x => x.Count()).Select(x => x.First()).FirstOrDefault();
            vm.Engine = eng?.Name;
            vm.CarTitle = $"{model!.CarBrand?.Name} {gen.Name} ({gen.Years})";
        }

        vm.Defaults = await DefaultsAsync(model, gen, eng, year, km);
        return View(vm);
    }

    private async Task<CostDefaults> DefaultsAsync(CarModel? model, CarGeneration? gen, CarEngine? eng, int? year, int? km)
    {
        var d = new CostDefaults();
        if (km is > 0 and < 200000) d.KmPerYear = km.Value > 40000 ? 15000 : km.Value; // ако е пробегът на колата, не е годишен
        if (gen == null || model == null) return d;

        var carYear = year ?? Math.Min(gen.YearTo, DateTime.Now.Year - 1);
        d.CarAge = Math.Max(0, DateTime.Now.Year - carYear);
        var fuel = eng?.FuelType ?? FuelType.Petrol;
        var hp = eng?.PowerHp;
        d.PowerHp = hp;
        var heavy = gen.BodyType is BodyType.Suv or BodyType.Van or BodyType.Pickup;
        var weightFactor = gen.WeightKg.HasValue ? Math.Clamp((gen.WeightKg.Value - 1300) / 400.0, -0.5, 2) : (heavy ? 1 : 0);
        var hpFactor = hp.HasValue ? Math.Clamp((hp.Value - 110) / 60.0, -0.5, 4) : 0;

        // Разход на 100 км — приблизително по гориво, мощност и тегло (може да се промени)
        switch (fuel)
        {
            case FuelType.Diesel: d.FuelKind = "diesel"; d.Consumption = 5.2 + weightFactor * 0.6 + hpFactor * 0.4; d.FuelPrice = 1.32; break;
            case FuelType.Hybrid: d.FuelKind = "hybrid"; d.Consumption = 4.6 + weightFactor * 0.5 + hpFactor * 0.3; d.FuelPrice = 1.30; break;
            case FuelType.PlugInHybrid: d.FuelKind = "phev"; d.Consumption = 3.2 + weightFactor * 0.4; d.FuelPrice = 1.30; break;
            case FuelType.Electric: d.FuelKind = "electric"; d.FuelUnit = "kWh"; d.Consumption = 16 + weightFactor * 2 + hpFactor * 0.5; d.FuelPrice = 0.25; break;
            case FuelType.LPG: d.FuelKind = "lpg"; d.Consumption = 9 + weightFactor + hpFactor * 0.6; d.FuelPrice = 0.65; break;
            case FuelType.CNG: d.FuelKind = "cng"; d.FuelUnit = "кг"; d.Consumption = 4.5 + weightFactor * 0.5; d.FuelPrice = 1.25; break;
            default: d.FuelKind = "petrol"; d.Consumption = 6.4 + weightFactor * 0.8 + hpFactor * 0.6; d.FuelPrice = 1.30; break;
        }
        d.Consumption = Math.Round(d.Consumption, 1);

        // Поддръжка — средно от отзивите (поколение → модел → марка)
        var genCosts = await _context.CarEntries.Where(e => e.CarGenerationId == gen.Id && e.MaintenanceCost != null).Select(e => e.MaintenanceCost!.Value).ToListAsync();
        var modelCosts = genCosts.Count >= 3 ? genCosts
            : await _context.CarEntries.Where(e => e.CarModelId == model.Id && e.MaintenanceCost != null).Select(e => e.MaintenanceCost!.Value).ToListAsync();
        if (genCosts.Count >= 3) { d.Maintenance = (int)genCosts.Average(); d.MaintenanceSource = $"средно от {genCosts.Count} отзива за това поколение"; }
        else if (modelCosts.Count >= 3) { d.Maintenance = (int)modelCosts.Average(); d.MaintenanceSource = $"средно от {modelCosts.Count} отзива за модела"; }
        else d.MaintenanceSource = "типична стойност — още няма достатъчно отзиви";
        d.Maintenance = (int)Math.Round(d.Maintenance / 10.0) * 10;

        // Гражданска отговорност — приблизително по мощност
        d.Insurance = hp switch { null => 250, <= 90 => 190, <= 130 => 240, <= 180 => 300, <= 250 => 380, _ => 480 };

        // Данък МПС — приблизително: ставка €/kW по мощност × коефициент по възраст (зависи от общината)
        var kw = (hp ?? 110) * 0.7355;
        var rate = kw switch { <= 55 => 0.35, <= 74 => 0.70, <= 110 => 0.95, <= 150 => 1.35, <= 245 => 1.80, _ => 2.70 };
        var ageCoef = d.CarAge <= 5 ? 2.8 : d.CarAge <= 14 ? 1.5 : 1.0;
        d.Tax = fuel == FuelType.Electric ? 0 : (int)Math.Round(kw * rate * ageCoef / 5) * 5;

        // Цена при покупка — медиана от отзивите за това поколение (за загубата на стойност)
        var prices = await _context.CarEntries.Where(e => e.CarGenerationId == gen.Id && e.PurchasePrice != null)
            .Select(e => new { e.Year, Price = e.PurchasePrice!.Value }).ToListAsync();
        var near = prices.Where(p => Math.Abs(p.Year - carYear) <= 2).Select(p => p.Price).OrderBy(p => p).ToList();
        if (near.Count == 0) near = prices.Select(p => p.Price).OrderBy(p => p).ToList();
        if (near.Count > 0)
        {
            d.PurchasePrice = (int)Math.Round(near[near.Count / 2] / 100) * 100;
            d.PriceSource = $"медиана от {near.Count} отзива";
        }
        d.Depreciation = d.CarAge <= 3 ? 15 : d.CarAge <= 8 ? 10 : 7;
        return d;
    }
}
