using System.Net;
using CarReliability.Data;
using CarReliability.Hubs;
using CarReliability.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Services;

public enum ReminderStatus { Ok, Soon, Overdue }

public record GarageReminder(string Kind, string Title, string Icon, string DueText, ReminderStatus Status, int? DaysLeft);

/// <summary>US17: сроковете за една кола в гаража и колко време остава до тях.</summary>
public static class GarageReminders
{
    public const int SoonDays = 30;
    public const int SoonKm = 1500;

    public static List<GarageReminder> For(GarageCar car, DateOnly today)
    {
        var list = new List<GarageReminder>();
        void Date(string kind, string title, string icon, DateOnly? due)
        {
            if (!due.HasValue) return;
            var days = due.Value.DayNumber - today.DayNumber;
            var status = days < 0 ? ReminderStatus.Overdue : days <= SoonDays ? ReminderStatus.Soon : ReminderStatus.Ok;
            var text = days < 0 ? $"изтекъл преди {-days} дни ({due:dd.MM.yyyy})"
                : days == 0 ? "изтича днес"
                : $"до {due:dd.MM.yyyy} (след {days} дни)";
            list.Add(new GarageReminder(kind, title, icon, text, status, days));
        }

        Date("service", "Обслужване", "bi-tools", car.NextServiceDate);
        if (car.NextServiceKm.HasValue)
        {
            var left = car.NextServiceKm.Value - car.Mileage;
            var status = left < 0 ? ReminderStatus.Overdue : left <= SoonKm ? ReminderStatus.Soon : ReminderStatus.Ok;
            list.Add(new GarageReminder("service-km", "Обслужване по пробег", "bi-speedometer2",
                left < 0 ? $"просрочено с {-left:N0} км (при {car.NextServiceKm:N0} км)" : $"при {car.NextServiceKm:N0} км (остават {left:N0} км)",
                status, null));
        }
        Date("inspection", "Технически преглед (ГТП)", "bi-clipboard-check", car.InspectionDue);
        Date("insurance", "Гражданска отговорност", "bi-shield-check", car.InsuranceDue);
        Date("vignette", "Винетка", "bi-sign-turn-right", car.VignetteDue);
        return list;
    }

    public static int DueCount(IEnumerable<GarageCar> cars, DateOnly today) =>
        cars.Sum(c => For(c, today).Count(r => r.Status != ReminderStatus.Ok));
}

/// <summary>US17: на всеки 6 часа проверява гаражите и праща известие в сайта + имейл,
/// когато наближава срок (30 дни / 1 500 км) — по веднъж за всеки срок.</summary>
public class GarageReminderService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<GarageReminderService> _logger;

    public GarageReminderService(IServiceScopeFactory scopeFactory, ILogger<GarageReminderService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Грешка при проверката на сроковете в гаражите.");
                }
                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // спиране на приложението
        }
    }

    public async Task CheckAsync(CancellationToken token)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emails = scope.ServiceProvider.GetRequiredService<EmailQueue>();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<ChatHub>>();
        var today = DateOnly.FromDateTime(DateTime.Now);

        var cars = await db.GarageCars.Include(c => c.User).Include(c => c.CarModel).ThenInclude(m => m!.CarBrand).ToListAsync(token);
        var sent = 0;
        foreach (var car in cars)
        {
            var name = string.IsNullOrWhiteSpace(car.Nickname) ? $"{car.CarModel?.CarBrand?.Name} {car.CarModel?.Name}" : car.Nickname;
            foreach (var r in GarageReminders.For(car, today).Where(r => r.Status != ReminderStatus.Ok))
            {
                // по веднъж за всеки срок
                switch (r.Kind)
                {
                    case "service" when car.ServiceRemindedFor != car.NextServiceDate: car.ServiceRemindedFor = car.NextServiceDate; break;
                    case "service-km" when car.ServiceKmRemindedFor != car.NextServiceKm: car.ServiceKmRemindedFor = car.NextServiceKm; break;
                    case "inspection" when car.InspectionRemindedFor != car.InspectionDue: car.InspectionRemindedFor = car.InspectionDue; break;
                    case "insurance" when car.InsuranceRemindedFor != car.InsuranceDue: car.InsuranceRemindedFor = car.InsuranceDue; break;
                    case "vignette" when car.VignetteRemindedFor != car.VignetteDue: car.VignetteRemindedFor = car.VignetteDue; break;
                    default: continue;
                }

                var message = $"{name}: {r.Title} — {r.DueText}";
                db.Notifications.Add(new Notification { UserId = car.UserId, Message = message, Url = "/Garage" });
                await hub.Clients.User(car.UserId).SendAsync("notification", new { message, url = "/Garage" }, token);
                if (!string.IsNullOrEmpty(car.User?.Email) && car.User.IsTestAccount == false)
                {
                    emails.Enqueue(new EmailMessage(car.User.Email, $"Напомняне: {r.Title} — {name}",
                        $"<p>Здравей, {WebUtility.HtmlEncode(car.User.Nickname)}!</p><p><strong>{WebUtility.HtmlEncode(name)}</strong>: {WebUtility.HtmlEncode(r.Title)} — {WebUtility.HtmlEncode(r.DueText)}.</p><p>Можеш да обновиш сроковете в „Моят гараж“ на АвтоНадеждност.бг.</p>"));
                }
                sent++;
            }
        }
        if (sent > 0)
        {
            await db.SaveChangesAsync(token);
            _logger.LogInformation("Изпратени напомняния от гаража: {Count}", sent);
        }
    }
}
