using System.ComponentModel.DataAnnotations;

namespace CarReliability.Models;

/// <summary>US21: снимка към отзив (пази се в базата данни, за да е достъпна от всеки компютър).</summary>
public class EntryPhoto
{
    public int Id { get; set; }

    public int CarEntryId { get; set; }
    public CarEntry? CarEntry { get; set; }

    [Required, StringLength(50)]
    public string ContentType { get; set; } = "image/jpeg";

    [StringLength(200)]
    public string? FileName { get; set; }

    public byte[] Data { get; set; } = Array.Empty<byte>();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>US17: кола в „Моят гараж“ със срокове за обслужване, ГТП, застраховка и винетка.</summary>
public class GarageCar
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public int CarModelId { get; set; }
    public CarModel? CarModel { get; set; }

    public int? CarGenerationId { get; set; }
    public CarGeneration? CarGeneration { get; set; }

    [StringLength(60)]
    [Display(Name = "Име (по желание)")]
    public string? Nickname { get; set; }

    [Range(1950, 2030)]
    [Display(Name = "Година")]
    public int Year { get; set; }

    [Range(0, 2000000)]
    [Display(Name = "Текущ пробег (км)")]
    public int Mileage { get; set; }

    [Display(Name = "Следващо обслужване — дата")]
    public DateOnly? NextServiceDate { get; set; }

    [Range(0, 2000000)]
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

    // Датите са DateOnly (само дата, без час) — работят еднакво в PostgreSQL и SQLite
    // За да не се праща едно и също напомняне повече от веднъж
    public DateOnly? ServiceRemindedFor { get; set; }
    public int? ServiceKmRemindedFor { get; set; }
    public DateOnly? InspectionRemindedFor { get; set; }
    public DateOnly? InsuranceRemindedFor { get; set; }
    public DateOnly? VignetteRemindedFor { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
