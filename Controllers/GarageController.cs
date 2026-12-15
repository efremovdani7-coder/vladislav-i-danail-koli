using System.ComponentModel.DataAnnotations;
using CarReliability.Data;
using CarReliability.Models;
using CarReliability.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Controllers;

public class GarageFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Изберете марка.")]
    [Display(Name = "Марка")]
    public int? BrandId { get; set; }

    [Required(ErrorMessage = "Изберете модел.")]
    [Display(Name = "Модел")]
    public int? ModelId { get; set; }

    [Display(Name = "Поколение (по желание)")]
    public int? GenerationId { get; set; }

    [Required(ErrorMessage = "Въведете година.")]
    [Range(1950, 2030, ErrorMessage = "Невалидна година.")]
    [Display(Name = "Година")]
    public int? Year { get; set; }

    [Required(ErrorMessage = "Въведете пробега.")]
    [Range(0, 2000000, ErrorMessage = "Пробегът трябва да е между 0 и 2 000 000 км.")]
    [Display(Name = "Текущ пробег (км)")]
    public int? Mileage { get; set; }

    [StringLength(60)]
    [Display(Name = "Име на колата (по желание)")]
    public string? Nickname { get; set; }

    [Display(Name = "Следващо обслужване — дата")]
    public DateOnly? NextServiceDate { get; set; }

    [Range(0, 2000000, ErrorMessage = "Невалиден пробег.")]
    [Display(Name = "Следващо обслужване — при пробег (км)")]
    public int? NextServiceKm { get; set; }

    [Display(Name = "Годишен технически преглед (ГТП) до")]
    public DateOnly? InspectionDue { get; set; }

    [Display(Name = "Гражданска отговорност до")]
    public DateOnly? InsuranceDue { get; set; }

    [Display(Name = "Винетка до")]
    public DateOnly? VignetteDue { get; set; }

    [StringLength(500)]
    [Display(Name = "Бележки")]
    public string? Notes { get; set; }

    public List<SelectListItem> Brands { get; set; } = new();
    public List<SelectListItem> Models { get; set; } = new();
    public List<SelectListItem> Generations { get; set; } = new();
}

/// <summary>US17: „Моят гараж“ — колите на потребителя и напомняния за срокове.</summary>
[Authorize]
public class GarageController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public GarageController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    private string Me => _userManager.GetUserId(User)!;

    public async Task<IActionResult> Index()
    {
        var cars = await _context.GarageCars
            .Include(c => c.CarModel).ThenInclude(m => m!.CarBrand)
            .Include(c => c.CarGeneration)
            .Where(c => c.UserId == Me)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync();
        return View(cars);
    }

    public async Task<IActionResult> Create(int? modelId)
    {
        var vm = new GarageFormViewModel();
        if (modelId.HasValue && await _context.CarModels.FindAsync(modelId.Value) is CarModel m)
        {
            vm.BrandId = m.CarBrandId;
            vm.ModelId = m.Id;
        }
        await FillAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(GarageFormViewModel vm)
    {
        if (!await ValidateAsync(vm)) { await FillAsync(vm); return View("Form", vm); }
        var car = new GarageCar { UserId = Me };
        Apply(vm, car);
        _context.GarageCars.Add(car);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Колата е добавена в гаража. Ще получавате напомняния 30 дни преди всеки срок.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var car = await _context.GarageCars.Include(c => c.CarModel).FirstOrDefaultAsync(c => c.Id == id && c.UserId == Me);
        if (car == null) return NotFound();
        var vm = new GarageFormViewModel
        {
            Id = car.Id, BrandId = car.CarModel!.CarBrandId, ModelId = car.CarModelId, GenerationId = car.CarGenerationId,
            Year = car.Year, Mileage = car.Mileage, Nickname = car.Nickname, NextServiceDate = car.NextServiceDate,
            NextServiceKm = car.NextServiceKm, InspectionDue = car.InspectionDue, InsuranceDue = car.InsuranceDue,
            VignetteDue = car.VignetteDue, Notes = car.Notes
        };
        await FillAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, GarageFormViewModel vm)
    {
        var car = await _context.GarageCars.FirstOrDefaultAsync(c => c.Id == id && c.UserId == Me);
        if (car == null) return NotFound();
        vm.Id = id;
        if (!await ValidateAsync(vm)) { await FillAsync(vm); return View("Form", vm); }
        Apply(vm, car);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Данните за колата са обновени.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Бързо обновяване на пробега от страницата на гаража.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMileage(int id, int mileage)
    {
        var car = await _context.GarageCars.FirstOrDefaultAsync(c => c.Id == id && c.UserId == Me);
        if (car == null) return NotFound();
        if (mileage < 0 || mileage > 2000000) { TempData["Error"] = "Невалиден пробег."; return RedirectToAction(nameof(Index)); }
        car.Mileage = mileage;
        await _context.SaveChangesAsync();
        TempData["Success"] = "Пробегът е обновен.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Отбелязва срок като изпълнен и го премества една година напред (ГТП, застраховка, винетка).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Renew(int id, string kind)
    {
        var car = await _context.GarageCars.FirstOrDefaultAsync(c => c.Id == id && c.UserId == Me);
        if (car == null) return NotFound();
        var today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly Next(DateOnly? d) => (d.HasValue && d.Value > today ? d.Value : today).AddYears(1);
        switch (kind)
        {
            case "inspection": car.InspectionDue = Next(car.InspectionDue); break;
            case "insurance": car.InsuranceDue = Next(car.InsuranceDue); break;
            case "vignette": car.VignetteDue = Next(car.VignetteDue); break;
            case "service": car.NextServiceDate = today.AddYears(1); break;
            case "service-km": car.NextServiceKm = car.Mileage + 15000; break;
            default: return BadRequest();
        }
        await _context.SaveChangesAsync();
        TempData["Success"] = "Срокът е подновен.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var car = await _context.GarageCars.FirstOrDefaultAsync(c => c.Id == id && c.UserId == Me);
        if (car == null) return NotFound();
        _context.GarageCars.Remove(car);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Колата е премахната от гаража.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> ValidateAsync(GarageFormViewModel vm)
    {
        if (!ModelState.IsValid) return false;
        var model = await _context.CarModels.FindAsync(vm.ModelId!.Value);
        if (model == null || model.CarBrandId != vm.BrandId)
            ModelState.AddModelError(nameof(vm.ModelId), "Моделът не отговаря на марката.");
        if (vm.GenerationId.HasValue && !await _context.CarGenerations.AnyAsync(g => g.Id == vm.GenerationId && g.CarModelId == vm.ModelId))
            ModelState.AddModelError(nameof(vm.GenerationId), "Поколението не отговаря на модела.");
        return ModelState.IsValid;
    }

    private static void Apply(GarageFormViewModel vm, GarageCar car)
    {
        car.CarModelId = vm.ModelId!.Value;
        car.CarGenerationId = vm.GenerationId;
        car.Year = vm.Year!.Value;
        car.Mileage = vm.Mileage!.Value;
        car.Nickname = string.IsNullOrWhiteSpace(vm.Nickname) ? null : vm.Nickname.Trim();
        car.NextServiceDate = vm.NextServiceDate;
        car.NextServiceKm = vm.NextServiceKm;
        car.InspectionDue = vm.InspectionDue;
        car.InsuranceDue = vm.InsuranceDue;
        car.VignetteDue = vm.VignetteDue;
        car.Notes = vm.Notes?.Trim();
    }

    private async Task FillAsync(GarageFormViewModel vm)
    {
        vm.Brands = await _context.CarBrands.OrderBy(b => b.Name).Select(b => new SelectListItem(b.Name, b.Id.ToString())).ToListAsync();
        if (vm.BrandId.HasValue)
            vm.Models = await _context.CarModels.Where(m => m.CarBrandId == vm.BrandId).OrderBy(m => m.Name)
                .Select(m => new SelectListItem(m.Name, m.Id.ToString())).ToListAsync();
        if (vm.ModelId.HasValue)
        {
            var gens = await _context.CarGenerations.Where(g => g.CarModelId == vm.ModelId).OrderBy(g => g.YearFrom).ThenBy(g => g.Name).ToListAsync();
            vm.Generations = gens.Select(g => new SelectListItem(g.DisplayName + " · " + EnumText.Body(g.BodyType), g.Id.ToString())).ToList();
        }
    }
}
