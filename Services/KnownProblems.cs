using System.Text.RegularExpressions;
using CarReliability.Models;

namespace CarReliability.Services;

public class ProblemInput
{
    public int Mileage { get; set; }
    public DefectCategory Defects { get; set; }
    public string? Issues { get; set; }
}

public class MileageBand
{
    public string Label { get; set; } = string.Empty;
    public int Reviews { get; set; }
}

public class ProblemRow
{
    public DefectCategory Category { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Total { get; set; }
    public double TotalPercent { get; set; }
    /// <summary>Процент отзиви с този дефект във всеки диапазон пробег (null = няма отзиви в диапазона).</summary>
    public List<double?> Percents { get; set; } = new();
    /// <summary>Пробегът, от който проблемът става чест (≥ 25% от отзивите), ако има такъв.</summary>
    public string? CommonFrom { get; set; }
}

public class RepeatedIssue
{
    public string Text { get; set; } = string.Empty;
    public int Count { get; set; }
    public int MedianMileage { get; set; }
}

public class KnownProblemsReport
{
    public int Reviews { get; set; }
    public List<MileageBand> Bands { get; set; } = new();
    public List<ProblemRow> Rows { get; set; } = new();
    public List<RepeatedIssue> Repeated { get; set; } = new();
    public List<string> Checklist { get; set; } = new();
    public bool HasData => Reviews > 0;
}

/// <summary>US19: „Известни проблеми“ на модел — кои дефекти при какъв пробег се появяват
/// и какво да се провери при покупка на кола втора ръка.</summary>
public static class KnownProblems
{
    private static readonly (int From, int To, string Label)[] BandDefs =
    {
        (0, 100000, "до 100 хил. км"),
        (100000, 150000, "100–150 хил."),
        (150000, 200000, "150–200 хил."),
        (200000, 250000, "200–250 хил."),
        (250000, int.MaxValue, "над 250 хил.")
    };

    private static readonly Dictionary<DefectCategory, string> Advice = new()
    {
        [DefectCategory.Engine] = "Двигател: студен старт (шум от веригата/ремъка), течове на масло, син дим, сервизна история за смяна на ангренажа.",
        [DefectCategory.Transmission] = "Скоростна кутия: рязко или забавено превключване, тракане, вибрации при потегляне (съединител/двумасов маховик).",
        [DefectCategory.Suspension] = "Ходова част: тропане по неравности, неравномерно износване на гумите, луфтове в шарнирите и тампоните.",
        [DefectCategory.Electronics] = "Електроника: светещи лампи по таблото, всички ел. стъкла, мултимедия, датчици; поискайте компютърна диагностика.",
        [DefectCategory.Brakes] = "Спирачки: дебелина на дисковете, вибрации при спиране, работа на ръчната спирачка.",
        [DefectCategory.Body] = "Купе: ръжда по праговете, калниците и под гумите на вратите; влага в багажника.",
        [DefectCategory.Climate] = "Климатик: дали духа студено след 5 минути, миризма, шум от компресора.",
        [DefectCategory.FuelSystem] = "Горивна система: запушен DPF/EGR (дизел), неравномерна работа на празен ход, дим при ускорение, грешки за дюзите.",
        [DefectCategory.Other] = "Други: стартер, алтернатор и акумулатор — проверете зареждането и паленето на студено."
    };

    public static KnownProblemsReport Build(IReadOnlyCollection<ProblemInput> entries)
    {
        var report = new KnownProblemsReport { Reviews = entries.Count };
        if (entries.Count == 0) return report;

        var bands = BandDefs.Select(b => entries.Where(e => e.Mileage >= b.From && e.Mileage < b.To).ToList()).ToList();
        report.Bands = BandDefs.Select((b, i) => new MileageBand { Label = b.Label, Reviews = bands[i].Count }).ToList();

        foreach (var (cat, name) in EnumText.Defects)
        {
            var total = entries.Count(e => e.Defects.HasFlag(cat));
            if (total == 0) continue;
            var row = new ProblemRow { Category = cat, Name = name, Total = total, TotalPercent = Math.Round(total * 100.0 / entries.Count) };
            for (var i = 0; i < bands.Count; i++)
            {
                var band = bands[i];
                row.Percents.Add(band.Count == 0 ? null : Math.Round(band.Count(e => e.Defects.HasFlag(cat)) * 100.0 / band.Count));
                if (row.CommonFrom == null && band.Count >= 2 && row.Percents[i] >= 25) row.CommonFrom = BandDefs[i].Label;
            }
            report.Rows.Add(row);
        }
        report.Rows = report.Rows.OrderByDescending(r => r.Total).ToList();

        // Най-често описвани ремонти (по изречения от описанията)
        report.Repeated = entries
            .Where(e => !string.IsNullOrWhiteSpace(e.Issues))
            .SelectMany(e => Regex.Split(e.Issues!, @"(?<=[.!?])\s+")
                .Select(s => s.Trim())
                .Where(s => s.Length >= 8)
                .Distinct()
                .Select(s => (Text: s, e.Mileage)))
            .GroupBy(x => x.Text.ToLowerInvariant().TrimEnd('.', '!', '?'))
            .Where(g => g.Count() >= 2)
            .OrderByDescending(g => g.Count())
            .Take(8)
            .Select(g =>
            {
                var km = g.Select(x => x.Mileage).OrderBy(x => x).ToList();
                return new RepeatedIssue { Text = g.First().Text, Count = g.Count(), MedianMileage = km[km.Count / 2] };
            })
            .ToList();

        report.Checklist = report.Rows.Take(4).Select(r => Advice[r.Category]).ToList();
        return report;
    }
}
