using Microsoft.EntityFrameworkCore;
using VetClinicWeb.Data;

namespace VetClinicWeb.Services
{
    /// <summary>
    /// Фоновый сервис: каждый час проверяет записи в статусе «Ожидание»,
    /// у которых дата/время уже прошли, и отправляет клиенту письмо с
    /// просьбой перенести или отменить запись.
    /// </summary>
    public class OverdueAppointmentService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<OverdueAppointmentService> _logger;

        // Хранит Id приёмов, по которым уведомление уже отправлено
        // (сбрасывается при перезапуске — для учебного проекта достаточно)
        private readonly HashSet<int> _notifiedIds = new();

        public OverdueAppointmentService(
            IServiceProvider services,
            ILogger<OverdueAppointmentService> logger)
        {
            _services = services;
            _logger   = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("OverdueAppointmentService запущен.");

            // Небольшая задержка при старте, чтобы дать приложению подняться
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckAndNotifyAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка в OverdueAppointmentService");
                }

                // Проверяем раз в час
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }

        private async Task CheckAndNotifyAsync()
        {
            using var scope        = _services.CreateScope();
            var db                 = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var emailService       = scope.ServiceProvider.GetRequiredService<EmailService>();

            var now = DateTime.Now;

            // Находим записи: статус "waiting", дата уже прошла, уведомление ещё не отправляли
            var overdue = await db.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Where(a => a.Status == "waiting"
                         && a.AppointDate < now
                         && !_notifiedIds.Contains(a.Id))
                .ToListAsync();

            if (overdue.Count == 0) return;

            _logger.LogInformation("Найдено {Count} просроченных записей для уведомления.", overdue.Count);

            foreach (var appt in overdue)
            {
                try
                {
                    await emailService.SendClientOverdueNotificationAsync(
                        clientEmail : appt.Client.Email,
                        clientName  : appt.Client.FullName,
                        animalName  : appt.Animal?.Name  ?? "питомец",
                        serviceName : appt.Service?.Name ?? "услуга",
                        appointDate : appt.AppointDate);

                    _notifiedIds.Add(appt.Id);
                    _logger.LogInformation(
                        "Уведомление о просроченной записи #{Id} отправлено на {Email}",
                        appt.Id, appt.Client.Email);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Не удалось отправить уведомление по записи #{Id}", appt.Id);
                }
            }
        }
    }
}
