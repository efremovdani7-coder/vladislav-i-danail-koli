using CarReliability.Data;
using CarReliability.Models;
using CarReliability.Services;
using CarReliability.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Controllers;

public class CarsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ReliabilityService _reliability;
    private readonly NotificationService _notifications;

    public CarsController(ApplicationDbContext context, UserManager<ApplicationUser> userManager,
        ReliabilityService reliability, NotificationService notifications)
    {
        _context = context;
        _userManager = userManager;
        _reliability = reliability;
        _notifications = notifications;
    }

    private IQueryable<CarEntry> EntriesWithDetails() => _context.CarEntries
        .Include(e => e.CarModel).ThenInclude(m => m!.CarBrand)
        .Include(e => e.CarGeneration)
        .Include(e => e.CarEngine)
        .Include(e => e.User);

    // GET: /Cars — всички отзиви
    public async Task<IActionResult> Index(int page = 1)
    {
        const int pageSize = 12;
        var total = await _context.CarEntries.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var entries = await EntriesWithDetails()
            .OrderByDescending(e => e.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        return View(new CarListViewModel { Entries = entries, CurrentPage = page, TotalPages = totalPages });
    }

    // GET: /Cars/Details/5
    public async Task<IActionResult> Details(int id)
    {
        var entry = await EntriesWithDetails().FirstOrDefaultAsync(e => e.Id == id);
        if (entry == null) return NotFound();
        ViewBag.PhotoIds = await _context.EntryPhotos.Where(p => p.CarEntryId == id).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        return View(entry);
    }

    // GET: /Cars/Search — US02: каскадни менюта марка → модел → поколение → двигател + допълнителни филтри
    public async Task<IActionResult> Search(CarSearchViewModel vm)
    {
        // несъвместим избор (напр. модел от друга марка) се изчиства
        if (vm.ModelId.HasValue && !await _context.CarModels.AnyAsync(m => m.Id == vm.ModelId && (!vm.BrandId.HasValue || m.CarBrandId == vm.BrandId)))
            vm.ModelId = null;
        if (vm.GenerationId.HasValue && (!vm.ModelId.HasValue || !await _context.CarGenerations.AnyAsync(g => g.Id == vm.GenerationId && g.CarModelId == vm.ModelId)))
            vm.GenerationId = null;
        if (!vm.GenerationId.HasValue) vm.EngineName = null;

        vm.Brands = await BrandItemsAsync();
        if (vm.BrandId.HasValue) vm.Models = await ModelItemsAsync(vm.BrandId.Value);
        if (vm.ModelId.HasValue)
        {
            var gens = await _context.CarGenerations.Where(g => g.CarModelId == vm.ModelId).OrderBy(g => g.YearFrom).ThenBy(g => g.Name).ToListAsync();
            vm.Generations = gens.Select(g => new SelectListItem(g.DisplayName + " · " + EnumText.Body(g.BodyType), g.Id.ToString())).ToList();
        }
        vm.YearOptions = Enumerable.Range(1990, DateTime.Now.Year - 1990 + 1).Reverse().ToList();
        if (vm.GenerationId.HasValue)
        {
            vm.Engines = (await CatalogController.EngineOptionsAsync(_context, vm.GenerationId.Value))
                .Select(e => new SelectListItem(e.name, e.id)).ToList();
            var gen = await _context.CarGenerations.FindAsync(vm.GenerationId.Value);
            if (gen != null) vm.YearOptions = CatalogController.YearsOf(gen).ToList();
        }
        if (vm.CurrentPage < 1) vm.CurrentPage = 1;

        var query = EntriesWithDetails().AsQueryable();
        if (vm.BrandId.HasValue) query = query.Where(e => e.CarModel!.CarBrandId == vm.BrandId.Value);
        if (vm.ModelId.HasValue) query = query.Where(e => e.CarModelId == vm.ModelId.Value);
        if (vm.GenerationId.HasValue) query = query.Where(e => e.CarGenerationId == vm.GenerationId.Value);
        if (!string.IsNullOrEmpty(vm.EngineName)) query = query.Where(e => e.CarEngine!.Name == vm.EngineName);
        if (vm.YearFrom.HasValue) query = query.Where(e => e.Year >= vm.YearFrom.Value);
        if (vm.YearTo.HasValue) query = query.Where(e => e.Year <= vm.YearTo.Value);
        if (vm.Fuel.HasValue) query = query.Where(e => e.CarEngine!.FuelType == vm.Fuel.Value);
        if (vm.Body.HasValue) query = query.Where(e => e.CarGeneration!.BodyType == vm.Body.Value);
        if (vm.Gearbox == "manual") query = query.Where(e => e.CarEngine!.Transmission.Contains("ръчна"));
        if (vm.Gearbox == "auto") query = query.Where(e => !e.CarEngine!.Transmission.Contains("ръчна") && !e.CarEngine.Transmission.StartsWith("Не е"));
        if (!string.IsNullOrEmpty(vm.Drive)) query = query.Where(e => e.CarEngine!.DriveType == vm.Drive);
        if (vm.MaxMileage.HasValue) query = query.Where(e => e.Mileage <= vm.MaxMileage.Value);
        // (double) — за да работят сравненията с цени и в SQLite
        if (vm.PriceFrom.HasValue) query = query.Where(e => e.PurchasePrice != null && (double)e.PurchasePrice >= vm.PriceFrom.Value);
        if (vm.PriceTo.HasValue) query = query.Where(e => e.PurchasePrice != null && (double)e.PurchasePrice <= vm.PriceTo.Value);
        if (vm.MinRating.HasValue) query = query.Where(e => e.ReliabilityRating >= vm.MinRating.Value);
        if (vm.OnlyVerified) query = query.Where(e => e.IsVerified);

        vm.TotalResults = await query.CountAsync();
        vm.TotalPages = (int)Math.Ceiling(vm.TotalResults / (double)vm.PageSize);
        query = vm.Sort switch
        {
            "newest" => query.OrderByDescending(e => e.Year).ThenByDescending(e => e.ReliabilityRating),
            "oldest" => query.OrderBy(e => e.Year).ThenByDescending(e => e.ReliabilityRating),
            "mileage" => query.OrderBy(e => e.Mileage),
            "price" => query.OrderBy(e => e.PurchasePrice == null).ThenBy(e => (double?)e.PurchasePrice),
            "price-desc" => query.OrderBy(e => e.PurchasePrice == null).ThenByDescending(e => (double?)e.PurchasePrice),
            "added" => query.OrderByDescending(e => e.CreatedAt),
            "worst" => query.OrderBy(e => e.ReliabilityRating).ThenByDescending(e => e.CreatedAt),
            _ => query.OrderByDescending(e => e.ReliabilityRating).ThenByDescending(e => e.CreatedAt)
        };
        vm.Results = await query
            .Skip((vm.CurrentPage - 1) * vm.PageSize).Take(vm.PageSize)
            .ToListAsync();

        if (vm.ModelId.HasValue)
        {
            var model = await _context.CarModels.Include(m => m.CarBrand).FirstOrDefaultAsync(m => m.Id == vm.ModelId.Value);
            if (model != null)
            {
                vm.SummaryTitle = model.FullName;
                vm.SummaryModelId = model.Id;
                vm.Summary = await _reliability.ForModelAsync(model.Id);
            }
        }
        else if (vm.BrandId.HasValue)
        {
            var brand = await _context.CarBrands.FindAsync(vm.BrandId.Value);
            if (brand != null)
            {
                vm.SummaryTitle = brand.Name;
                vm.SummaryBrandId = brand.Id;
                vm.Summary = await _reliability.ForBrandAsync(brand.Id);
            }
        }

        // Заявките от JavaScript получават само резултатите (без презареждане на страницата)
        if (Request.Headers["X-Requested-With"] == "fetch")
            return PartialView("_SearchResults", vm);

        return View(vm);
    }

    // GET: /Cars/Create?modelId=5 — US01
    [Authorize]
    public async Task<IActionResult> Create(int? modelId)
    {
        var vm = new CarEntryFormViewModel();
        if (modelId.HasValue)
        {
            var model = await _context.CarModels.FindAsync(modelId.Value);
            if (model != null)
            {
                vm.BrandId = model.CarBrandId;
                vm.ModelId = model.Id;
            }
        }
        await FillOptionsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Create(CarEntryFormViewModel vm, [FromServices] VinDecoder vinDecoder)
    {
        var engine = await ValidateCatalogAsync(vm);
        var photos = await ReadPhotosAsync(vm.NewPhotos, 0);
        if (!ModelState.IsValid || engine == null)
        {
            await FillOptionsAsync(vm);
            return View(vm);
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var entry = new CarEntry { UserId = user.Id, CreatedAt = DateTime.UtcNow };
        Apply(vm, entry, engine);
        var vinMessage = await VerifyVinAsync(vm, entry, engine, vinDecoder);
        photos.ForEach(entry.Photos.Add);
        _context.CarEntries.Add(entry);
        await _context.SaveChangesAsync();

        // US11: известяване на последователите на модела
        var modelName = $"{engine.CarGeneration!.CarModel!.CarBrand!.Name} {engine.CarGeneration.CarModel.Name}";
        var url = Url.Action("Details", "Models", new { id = entry.CarModelId }) ?? "/";
        var absoluteUrl = Url.Action("Details", "Models", new { id = entry.CarModelId }, Request.Scheme) ?? url;
        await _notifications.NotifyFollowersAsync(entry.CarModelId, user.Id, modelName, user.Nickname, url, absoluteUrl);

        TempData["Success"] = "Отзивът е добавен успешно!" + (vinMessage != null ? " " + vinMessage : "");
        return RedirectToAction(nameof(Details), new { id = entry.Id });
    }

    // GET: /Cars/Edit/5
    [Authorize]
    public async Task<IActionResult> Edit(int id)
    {
        var entry = await _context.CarEntries
            .Include(e => e.CarModel)
            .Include(e => e.CarEngine)
            .FirstOrDefaultAsync(e => e.Id == id);
        if (entry == null) return NotFound();
        if (!CanModify(entry)) return Forbid();

        var vm = new CarEntryFormViewModel
        {
            Id = entry.Id,
            BrandId = entry.CarModel!.CarBrandId,
            ModelId = entry.CarModelId,
            GenerationId = entry.CarGenerationId,
            Year = entry.Year,
            EngineName = entry.CarEngine!.Name,
            CarEngineId = entry.CarEngineId,
            Mileage = entry.Mileage,
            MaintenanceCost = entry.MaintenanceCost,
            ReliabilityRating = entry.ReliabilityRating,
            SelectedDefects = EnumText.Defects.Where(d => entry.Defects.HasFlag(d.Value)).Select(d => (int)d.Value).ToList(),
            CommonIssues = entry.CommonIssues,
            Pros = entry.Pros,
            Cons = entry.Cons,
            Comment = entry.Comment,
            PurchasePrice = entry.PurchasePrice,
            IsVerified = entry.IsVerified,
            VinMasked = entry.VinMasked
        };
        await LoadExistingPhotosAsync(vm);
        await FillOptionsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Edit(int id, CarEntryFormViewModel vm, [FromServices] VinDecoder vinDecoder)
    {
        var entry = await _context.CarEntries.FindAsync(id);
        if (entry == null) return NotFound();
        if (!CanModify(entry)) return Forbid();

        vm.Id = id;
        var engine = await ValidateCatalogAsync(vm);
        var remaining = await _context.EntryPhotos.CountAsync(p => p.CarEntryId == id && !vm.DeletePhotoIds.Contains(p.Id));
        var photos = await ReadPhotosAsync(vm.NewPhotos, remaining);
        if (!ModelState.IsValid || engine == null)
        {
            vm.IsVerified = entry.IsVerified;
            vm.VinMasked = entry.VinMasked;
            await LoadExistingPhotosAsync(vm);
            await FillOptionsAsync(vm);
            return View(vm);
        }

        var brandOrYearChanged = entry.CarModelId != engine.CarGeneration!.CarModelId || entry.Year != vm.Year;
        Apply(vm, entry, engine);
        entry.UpdatedAt = DateTime.UtcNow;
        string? vinMessage = null;
        if (!string.IsNullOrWhiteSpace(vm.Vin))
            vinMessage = await VerifyVinAsync(vm, entry, engine, vinDecoder);
        else if (brandOrYearChanged && entry.IsVerified)
        {
            entry.IsVerified = false;   // колата е сменена — проверката вече не важи
            vinMessage = "Значката „Проверен собственик“ е премахната, защото колата е променена. Въведете VIN отново.";
        }

        if (vm.DeletePhotoIds.Count > 0)
        {
            var toDelete = await _context.EntryPhotos.Where(p => p.CarEntryId == id && vm.DeletePhotoIds.Contains(p.Id)).ToListAsync();
            _context.EntryPhotos.RemoveRange(toDelete);
        }
        foreach (var photo in photos)
        {
            photo.CarEntryId = id;
            _context.EntryPhotos.Add(photo);
        }
        await _context.SaveChangesAsync();

        TempData["Success"] = "Данните са обновени успешно!" + (vinMessage != null ? " " + vinMessage : "");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Delete(int id, string? returnUrl)
    {
        var entry = await _context.CarEntries.FindAsync(id);
        if (entry == null) return NotFound();
        if (!CanModify(entry)) return Forbid();

        _context.CarEntries.Remove(entry);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Записът е изтрит.";

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    // ---------- помощни методи ----------

    public const int MaxPhotos = 4;
    public const int MaxPhotoBytes = 3 * 1024 * 1024;

    /// <summary>US21: проверява и прочита качените снимки (JPEG, PNG или WebP, до 3 MB, до 4 на отзив).</summary>
    private async Task<List<EntryPhoto>> ReadPhotosAsync(List<IFormFile> files, int alreadyAttached)
    {
        var result = new List<EntryPhoto>();
        files = files.Where(f => f.Length > 0).ToList();
        if (files.Count == 0) return result;
        if (alreadyAttached + files.Count > MaxPhotos)
        {
            ModelState.AddModelError(nameof(CarEntryFormViewModel.NewPhotos), $"Може да имате най-много {MaxPhotos} снимки към отзив.");
            return result;
        }
        foreach (var file in files)
        {
            if (file.Length > MaxPhotoBytes)
            {
                ModelState.AddModelError(nameof(CarEntryFormViewModel.NewPhotos), $"„{file.FileName}“ е по-голяма от 3 MB.");
                continue;
            }
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var data = ms.ToArray();
            var type = ImageType(data);
            if (type == null)
            {
                ModelState.AddModelError(nameof(CarEntryFormViewModel.NewPhotos), $"„{file.FileName}“ не е снимка (позволени са JPEG, PNG и WebP).");
                continue;
            }
            var name = Path.GetFileName(file.FileName);
            result.Add(new EntryPhoto { ContentType = type, Data = data, FileName = name.Length > 200 ? name[..200] : name });
        }
        return result;
    }

    /// <summary>Разпознава вида на снимката по първите байтове (а не по името на файла).</summary>
    private static string? ImageType(byte[] d)
    {
        if (d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d.Length > 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) return "image/png";
        if (d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P') return "image/webp";
        return null;
    }

    private async Task LoadExistingPhotosAsync(CarEntryFormViewModel vm)
    {
        if (!vm.Id.HasValue) return;
        vm.ExistingPhotos = (await _context.EntryPhotos.Where(p => p.CarEntryId == vm.Id).OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.FileName }).ToListAsync()).Select(p => (p.Id, p.FileName)).ToList();
    }

    /// <summary>US21: „Проверен собственик“ — VIN номерът (чрез NHTSA) трябва да съвпада с марката и годината на колата.
    /// Пазим само маскиран VIN (напр. WVW**********1234), не целия номер.</summary>
    private static async Task<string?> VerifyVinAsync(CarEntryFormViewModel vm, CarEntry entry, CarEngine engine, VinDecoder decoder)
    {
        if (string.IsNullOrWhiteSpace(vm.Vin)) return null;
        var vin = vm.Vin.Trim().ToUpperInvariant();
        var result = await decoder.DecodeAsync(vin);
        var brandId = engine.CarGeneration!.CarModel!.CarBrandId;
        if (!result.Ok)
            return "VIN номерът не можа да бъде проверен (" + (result.Error ?? "няма връзка") + "), затова отзивът е без значка „Проверен собственик“.";

        var yearOk = !result.Year.HasValue || Math.Abs(result.Year.Value - entry.Year) <= 1; // моделната година може да е с 1 по-голяма
        if (result.BrandId == brandId && yearOk)
        {
            entry.IsVerified = true;
            entry.VerifiedAt = DateTime.UtcNow;
            entry.VinMasked = vin[..3] + new string('*', 10) + vin[^4..];
            return "VIN номерът съвпада — отзивът е отбелязан като „Проверен собственик“.";
        }
        entry.IsVerified = false;
        return $"VIN номерът е на {result.Make} {result.Year}, а не съвпада с избраната кола, затова отзивът е без значка „Проверен собственик“.";
    }

    private bool CanModify(CarEntry entry) =>
        entry.UserId == _userManager.GetUserId(User) || User.IsInRole("Admin");

    /// <summary>Проверява, че избраните стойности си съответстват (двигателят е от избраното поколение и т.н.).</summary>
    private async Task<CarEngine?> ValidateCatalogAsync(CarEntryFormViewModel vm)
    {
        if (vm.CarEngineId is not > 0) return null;

        var engine = await _context.CarEngines
            .Include(e => e.CarGeneration).ThenInclude(g => g!.CarModel).ThenInclude(m => m!.CarBrand)
            .FirstOrDefaultAsync(e => e.Id == vm.CarEngineId);

        if (engine == null || engine.CarGenerationId != vm.GenerationId || engine.CarGeneration!.CarModelId != vm.ModelId
            || engine.CarGeneration.CarModel!.CarBrandId != vm.BrandId || engine.Name != vm.EngineName)
        {
            ModelState.AddModelError(nameof(vm.CarEngineId), "Избраният двигател не отговаря на марката, модела и поколението.");
            return null;
        }

        if (vm.Year < engine.CarGeneration.YearFrom || vm.Year > Math.Max(engine.CarGeneration.YearFrom, engine.CarGeneration.YearTo))
            ModelState.AddModelError(nameof(vm.Year), "Годината е извън периода на производство на това поколение.");
        else if ((engine.YearFrom.HasValue && vm.Year < engine.YearFrom) || (engine.YearTo.HasValue && vm.Year > engine.YearTo))
            ModelState.AddModelError(nameof(vm.CarEngineId), $"Този двигател е предлаган {engine.YearFrom}–{engine.YearTo} г. Изберете друга година или двигател.");

        return engine;
    }

    private static void Apply(CarEntryFormViewModel vm, CarEntry entry, CarEngine engine)
    {
        entry.CarEngineId = engine.Id;
        entry.CarGenerationId = engine.CarGenerationId;
        entry.CarModelId = engine.CarGeneration!.CarModelId;
        entry.Year = vm.Year ?? engine.CarGeneration.YearFrom;
        entry.Mileage = vm.Mileage ?? 0;
        entry.MaintenanceCost = vm.MaintenanceCost;
        entry.ReliabilityRating = vm.ReliabilityRating ?? 1;
        entry.PurchasePrice = vm.PurchasePrice;
        entry.Defects = vm.SelectedDefects.Aggregate(DefectCategory.None, (acc, d) => acc | (DefectCategory)d);
        entry.CommonIssues = vm.CommonIssues?.Trim();
        entry.Pros = vm.Pros?.Trim();
        entry.Cons = vm.Cons?.Trim();
        entry.Comment = vm.Comment?.Trim();
    }

    /// <summary>Попълва падащите менюта според вече избраните стойности.</summary>
    private async Task FillOptionsAsync(CarEntryFormViewModel vm)
    {
        vm.Brands = await BrandItemsAsync();
        if (vm.BrandId > 0) vm.Models = await ModelItemsAsync(vm.BrandId.Value);

        if (vm.ModelId > 0)
        {
            var gens = await _context.CarGenerations.Where(g => g.CarModelId == vm.ModelId)
                .OrderBy(g => g.YearFrom).ThenBy(g => g.Name).ToListAsync();
            vm.Generations = gens.Select(g => new SelectListItem(g.DisplayName, g.Id.ToString())).ToList();
        }

        if (vm.GenerationId > 0)
        {
            var gen = await _context.CarGenerations.FindAsync(vm.GenerationId.Value);
            if (gen != null)
                vm.Years = CatalogController.YearsOf(gen).Select(y => new SelectListItem(y.ToString(), y.ToString())).ToList();

            if (vm.Year.HasValue)
                vm.Engines = (await CatalogController.EngineOptionsAsync(_context, vm.GenerationId.Value, vm.Year))
                    .Select(e => new SelectListItem(e.name, e.id)).ToList();

            if (vm.Year.HasValue && !string.IsNullOrEmpty(vm.EngineName))
                vm.Variants = (await CatalogController.VariantOptionsAsync(_context, vm.GenerationId.Value, vm.EngineName, vm.Year))
                    .Select(v => new SelectListItem(v.name, v.id.ToString())).ToList();
        }
    }

    private async Task<List<SelectListItem>> BrandItemsAsync() =>
        await _context.CarBrands.OrderBy(b => b.Name)
            .Select(b => new SelectListItem(b.Name, b.Id.ToString())).ToListAsync();

    private async Task<List<SelectListItem>> ModelItemsAsync(int brandId) =>
        await _context.CarModels.Where(m => m.CarBrandId == brandId).OrderBy(m => m.Name)
            .Select(m => new SelectListItem(m.Name, m.Id.ToString())).ToListAsync();
}
