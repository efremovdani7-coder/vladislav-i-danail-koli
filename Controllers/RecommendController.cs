using CarReliability.Data;
using CarReliability.Models;
using CarReliability.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Controllers;

public class RecommendFilter
{
    public int? Budget { get; set; }
    public int? YearFrom { get; set; }
    public BodyType? Body { get; set; }
    public FuelType? Fuel { get; set; }
    public int MinReviews { get; set; } = 3;
    public string Sort { get; set; } = "index";
}

public class Recommendation
{
    public CarGeneration Generation { get; set; } = null!;
    public string Brand { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public ReliabilityStats Stats { get; set; } = new();
    public int MedianPrice { get; set; }
    public int LowPrice { get; set; }
    public int HighPrice { get; set; }
    public int PricedReviews { get; set; }
    public int MedianYear { get; set; }
    public List<string> Fuels { get; set; } = new();
    public int VerifiedReviews { get; set; }
}

public class RecommendViewModel
{
    public RecommendFilter Filter { get; set; } = new();
    public List<Recommendation> Results { get; set; } = new();
    public int PricedEntries { get; set; }
    public bool Searched { get; set; }
}

/// <summary>US20: „Коя кола да купя?“ — най-надеждните коли в рамките на бюджета,
/// според реалните цени при покупка и отзивите на собствениците.</summary>
public class RecommendController : Controller
{
    private readonly ApplicationDbContext _context;

    public RecommendController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index([FromQuery] RecommendFilter filter)
    {
        var vm = new RecommendViewModel { Filter = filter, PricedEntries = await _context.CarEntries.CountAsync(e => e.PurchasePrice != null) };
        if (!filter.Budget.HasValue)
        {
            return View(vm);
        }
        vm.Searched = true;
        filter.MinReviews = Math.Clamp(filter.MinReviews, 1, 20);

        var query = _context.CarEntries.Where(e => e.PurchasePrice != null);
        if (filter.YearFrom.HasValue) query = query.Where(e => e.Year >= filter.YearFrom.Value);
        if (filter.Body.HasValue) query = query.Where(e => e.CarGeneration!.BodyType == filter.Body.Value);
        if (filter.Fuel.HasValue) query = query.Where(e => e.CarEngine!.FuelType == filter.Fuel.Value);

        var rows = await query.Select(e => new
        {
            e.CarGenerationId,
            e.Year,
            Price = e.PurchasePrice!.Value,
            e.IsVerified,
            Fuel = e.CarEngine!.FuelType,
            Point = new EntryPoint
            {
                ModelId = e.CarModelId, BrandId = e.CarModel!.CarBrandId, GenerationId = e.CarGenerationId, Year = e.Year,
                Mileage = e.Mileage, Cost = e.MaintenanceCost, Rating = e.ReliabilityRating, Defects = e.Defects
            }
        }).ToListAsync();

        var candidates = rows.GroupBy(r => r.CarGenerationId)
            .Where(g => g.Count() >= filter.MinReviews)
            .Select(g =>
            {
                var prices = g.Select(r => (int)r.Price).OrderBy(p => p).ToList();
                var years = g.Select(r => r.Year).OrderBy(y => y).ToList();
                return new
                {
                    GenerationId = g.Key,
                    Median = prices[prices.Count / 2],
                    Low = prices[prices.Count / 4],
                    High = prices[Math.Min(prices.Count - 1, prices.Count * 3 / 4)],
                    Count = prices.Count,
                    MedianYear = years[years.Count / 2],
                    Verified = g.Count(r => r.IsVerified),
                    Fuels = g.Select(r => r.Fuel).Distinct().OrderBy(f => f).Select(EnumText.Fuel).ToList(),
                    Stats = ReliabilityService.Compute(g.Select(r => r.Point).ToList(), Array.Empty<int>())
                };
            })
            .Where(c => c.Median <= filter.Budget.Value)
            .ToList();

        var ordered = filter.Sort switch
        {
            "price" => candidates.OrderBy(c => c.Median).ThenByDescending(c => c.Stats.Index),
            "cost" => candidates.OrderBy(c => c.Stats.AvgCost ?? decimal.MaxValue).ThenByDescending(c => c.Stats.Index),
            "newest" => candidates.OrderByDescending(c => c.MedianYear).ThenByDescending(c => c.Stats.Index),
            _ => candidates.OrderByDescending(c => c.Stats.Index).ThenByDescending(c => c.Count)
        };
        var top = ordered.Take(18).ToList();

        var ids = top.Select(t => t.GenerationId).ToList();
        var gens = await _context.CarGenerations.Include(g => g.CarModel).ThenInclude(m => m!.CarBrand)
            .Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id);

        vm.Results = top.Where(t => gens.ContainsKey(t.GenerationId)).Select(t => new Recommendation
        {
            Generation = gens[t.GenerationId],
            Brand = gens[t.GenerationId].CarModel?.CarBrand?.Name ?? "",
            Model = gens[t.GenerationId].CarModel?.Name ?? "",
            Stats = t.Stats,
            MedianPrice = t.Median,
            LowPrice = t.Low,
            HighPrice = t.High,
            PricedReviews = t.Count,
            MedianYear = t.MedianYear,
            Fuels = t.Fuels,
            VerifiedReviews = t.Verified
        }).ToList();

        return View(vm);
    }
}
