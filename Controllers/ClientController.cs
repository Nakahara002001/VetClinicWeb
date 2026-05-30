using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using VetClinicWeb.Data;
using VetClinicWeb.Models;
using VetClinicWeb.Services;

namespace VetClinicWeb.Controllers
{
    [Authorize(Roles = "Client")]
    public class ClientController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EmailService _emailService;
        private readonly ILogger<ClientController> _logger;

        public ClientController(
            ApplicationDbContext context,
            EmailService emailService,
            ILogger<ClientController> logger)
        {
            _context      = context;
            _emailService = emailService;
            _logger       = logger;
        }

        private int GetCurrentUserId() =>
            int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        public async Task<IActionResult> Dashboard()
        {
            var userId = GetCurrentUserId();

            // Предстоящие записи
            var upcoming = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Vet)
                .Where(a => a.ClientId == userId
                         && a.Status != "cancelled"
                         && a.Status != "completed")
                .OrderBy(a => a.AppointDate)
                .Take(5)
                .ToListAsync();

            // Питомцы с вакцинациями
            var animals = await _context.Animals
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.Vaccinations)
                .Where(a => a.OwnerId == userId)
                .ToListAsync();

            // Всего завершённых приёмов
            var totalDone = await _context.Appointments
                .CountAsync(a => a.ClientId == userId && a.Status == "completed");

            // Последние завершённые (для уведомлений)
            var recentDone = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Where(a => a.ClientId == userId && a.Status == "completed")
                .OrderByDescending(a => a.AppointDate)
                .Take(3)
                .ToListAsync();

            ViewBag.UpcomingAppointments = upcoming;
            ViewBag.Animals              = animals;
            ViewBag.TotalDone            = totalDone;
            ViewBag.RecentDone           = recentDone;

            if (TempData["Success"] is string msg) ViewBag.Success = msg;

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> BookAppointment()
        {
            var userId = GetCurrentUserId();
            ViewBag.Services = await _context.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.Category).ThenBy(s => s.Name)
                .ToListAsync();
            ViewBag.Animals = await _context.Animals
                .Where(a => a.OwnerId == userId)
                .ToListAsync();
            ViewBag.Vets = await _context.Users
                .Where(u => u.Role == "Vet" && u.IsActive)
                .ToListAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BookAppointment(
            // Данные о питомце (общие для всех записей)
            string? newOrExisting, int? animalId,
            string? animalName, string? species, string? breed,
            int? age, string? gender, string? notes,
            // Массивы для нескольких записей
            int[]     serviceId,
            string[]  appointDate,
            string[]  vetId,
            string[]  complaints,
            // Предоплата — одна сумма на всю запись
            decimal?  prepaymentTotal,
            // Способ оплаты: "card" или "cash"
            string?   paymentMethod)
        {
            var userId = GetCurrentUserId();

            // ── 1. Определяем питомца ───────────────────────────────────────
            if (newOrExisting == "new")
            {
                if (string.IsNullOrEmpty(animalName) || string.IsNullOrEmpty(species))
                {
                    ViewBag.Error = "Укажите имя и вид питомца";
                    await ReloadBookDropdowns(userId);
                    return View();
                }
                var newAnimal = new Animal
                {
                    OwnerId   = userId,
                    Name      = animalName,
                    Species   = species,
                    Breed     = breed,
                    Age       = age,
                    Gender    = gender,
                    Notes     = notes,
                    IsHomeless = false,
                    CreatedAt = DateTime.Now
                };
                _context.Animals.Add(newAnimal);
                await _context.SaveChangesAsync();
                animalId = newAnimal.Id;
            }

            if (animalId == null)
            {
                ViewBag.Error = "Выберите или добавьте питомца";
                await ReloadBookDropdowns(userId);
                return View();
            }

            // ── 2. Проверяем и создаём все записи ──────────────────────────
            if (serviceId == null || serviceId.Length == 0)
            {
                ViewBag.Error = "Добавьте хотя бы одну запись";
                await ReloadBookDropdowns(userId);
                return View();
            }

            int count    = serviceId.Length;
            int created  = 0;
            var animal   = await _context.Animals.FindAsync(animalId.Value);
            var errors   = new List<string>();

            // Накапливаем созданные записи для последующего распределения предоплаты
            var createdAppointments = new List<(Appointment apt, Service svc)>();

            // Даты, уже принятые в этом наборе — для проверки дубликатов внутри одной отправки
            var usedDates = new HashSet<DateTime>();

            for (int i = 0; i < count; i++)
            {
                // Парсим дату
                if (i >= appointDate.Length
                    || !DateTime.TryParse(appointDate[i], out var dt)
                    || dt < DateTime.Now)
                {
                    errors.Add($"Запись #{i + 1}: некорректная или прошедшая дата");
                    continue;
                }

                // ── Проверка конфликта внутри текущего набора ──────────────
                if (usedDates.Contains(dt))
                {
                    errors.Add($"Запись #{i + 1}: время {dt:dd.MM.yyyy HH:mm} " +
                               $"уже занято другой записью из этого набора — выберите другое время");
                    continue;
                }

                // ── Проверка конфликта с существующими записями в БД ───────
                bool dbConflict = await _context.Appointments.AnyAsync(
                    a => a.ClientId == userId
                      && a.AppointDate == dt
                      && a.Status != "cancelled");

                if (dbConflict)
                {
                    errors.Add($"Запись #{i + 1}: на {dt:dd.MM.yyyy HH:mm} " +
                               $"уже есть активная запись — выберите другое время");
                    continue;
                }

                usedDates.Add(dt);

                int svcId = serviceId[i];
                int? vId  = (i < vetId.Length && int.TryParse(vetId[i], out var vid))
                            ? vid : (int?)null;
                string? cmp = (i < complaints.Length) ? complaints[i] : null;

                var service = await _context.Services.FindAsync(svcId);
                if (service == null) { errors.Add($"Запись #{i + 1}: услуга не найдена"); continue; }

                var apt = new Appointment
                {
                    ClientId         = userId,
                    AnimalId         = animalId.Value,
                    ServiceId        = svcId,
                    VetId            = vId,
                    AppointDate      = dt,
                    Status           = "waiting",
                    Complaints       = string.IsNullOrWhiteSpace(cmp) ? null : cmp,
                    TotalCost        = service.Price,
                    PrepaymentAmount = 0,
                    PaymentMethod    = string.IsNullOrWhiteSpace(paymentMethod) ? "cash" : paymentMethod,
                    CreatedAt        = DateTime.Now
                };
                _context.Appointments.Add(apt);
                createdAppointments.Add((apt, service));
                created++;

                // ── Уведомления: и врачу, и клиенту ───────────────────────
                User? vetForEmail = null;
                if (vId.HasValue)
                {
                    vetForEmail = await _context.Users.FindAsync(vId.Value);
                    // Письмо врачу — новая запись
                    if (vetForEmail != null && !string.IsNullOrWhiteSpace(vetForEmail.Email))
                    {
                        try
                        {
                            await _emailService.SendVetNewAppointmentAsync(
                                vetEmail    : vetForEmail.Email,
                                vetName     : vetForEmail.FullName,
                                clientName  : User.Identity!.Name ?? "Клиент",
                                animalName  : animal?.Name ?? "питомец",
                                serviceName : service.Name,
                                appointDate : dt);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Не удалось отправить уведомление врачу.");
                        }
                    }
                }

                // Письмо клиенту — подтверждение записи
                try
                {
                    var currentUser = await _context.Users.FindAsync(userId);
                    if (currentUser != null && !string.IsNullOrWhiteSpace(currentUser.Email))
                    {
                        await _emailService.SendClientBookingConfirmationAsync(
                            clientEmail : currentUser.Email,
                            clientName  : currentUser.FullName,
                            animalName  : animal?.Name ?? "питомец",
                            serviceName : service.Name,
                            appointDate : dt,
                            vetName     : vetForEmail?.FullName);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не удалось отправить подтверждение клиенту.");
                }
            }

            await _context.SaveChangesAsync();

            // ── Распределяем предоплату пропорционально стоимости ──────────
            var prepay = prepaymentTotal ?? 0m;
            var method = string.IsNullOrWhiteSpace(paymentMethod) ? "cash" : paymentMethod;

            // Генерируем один номер квитанции на всю сессию записи (для карты)
            string? receiptNumber = null;
            if (method == "card" && prepay > 0)
            {
                receiptNumber = $"REC-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}";
            }

            if (prepay > 0 && createdAppointments.Count > 0)
            {
                var totalPrice = createdAppointments.Sum(x => x.svc.Price);
                if (totalPrice <= 0) totalPrice = 1; // защита от деления на ноль
                if (prepay > totalPrice) prepay = totalPrice; // не больше стоимости

                decimal distributed = 0m;
                for (int i = 0; i < createdAppointments.Count; i++)
                {
                    var (apt, svc) = createdAppointments[i];
                    decimal share;

                    if (i == createdAppointments.Count - 1)
                        // Последняя запись — берёт остаток (избегаем ошибок округления)
                        share = prepay - distributed;
                    else
                        share = Math.Round(prepay * svc.Price / totalPrice, 2);

                    if (share <= 0) continue;

                    apt.PrepaymentAmount = share;
                    if (receiptNumber != null)
                        apt.ReceiptNumber = receiptNumber;

                    _context.Finances.Add(new Finance
                    {
                        FinType       = "income",
                        Amount        = share,
                        Description   = $"Предоплата: {svc.Name}",
                        AppointmentId = apt.Id,
                        CreatedBy     = userId,
                        FinDate       = DateTime.Now
                    });
                    distributed += share;
                }

                await _context.SaveChangesAsync();

                // Отправляем квитанцию на email при оплате картой
                if (method == "card" && receiptNumber != null)
                {
                    try
                    {
                        var currentUser = await _context.Users.FindAsync(userId);
                        if (currentUser != null && !string.IsNullOrWhiteSpace(currentUser.Email))
                        {
                            var firstApt = createdAppointments[0];
                            await _emailService.SendPaymentReceiptAsync(
                                clientEmail  : currentUser.Email,
                                clientName   : currentUser.FullName,
                                receiptNumber: receiptNumber,
                                amount       : prepay,
                                serviceName  : createdAppointments.Count == 1
                                               ? firstApt.svc.Name
                                               : $"{createdAppointments.Count} услуги",
                                appointDate  : firstApt.apt.AppointDate);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Не удалось отправить квитанцию об оплате.");
                    }
                }
            }

            // ── Итоговое сообщение ─────────────────────────────────────────
            string successMsg;
            if (errors.Any())
                successMsg = $"Создано {created} из {count} записей. Ошибки: {string.Join("; ", errors)}";
            else if (prepay > 0 && method == "card")
                successMsg = created == 1
                    ? $"Запись создана! Оплата картой {prepay:N0} сом. Квитанция {receiptNumber} выслана на email."
                    : $"Создано {created} записей! Оплата картой {prepay:N0} сом. Квитанция {receiptNumber} выслана на email.";
            else if (prepay > 0)
                successMsg = created == 1
                    ? $"Запись создана! Аванс наличными {prepay:N0} сом зафиксирован."
                    : $"Создано {created} записей! Аванс наличными {prepay:N0} сом распределён.";
            else
                successMsg = created == 1 ? "Запись успешно создана!" : $"Создано {created} записей!";

            TempData["Success"] = successMsg;
            return RedirectToAction("Dashboard");
        }

        private async Task ReloadBookDropdowns(int userId)
        {
            ViewBag.Services = await _context.Services.Where(s => s.IsActive).ToListAsync();
            ViewBag.Animals = await _context.Animals.Where(a => a.OwnerId == userId).ToListAsync();
            ViewBag.Vets = await _context.Users.Where(u => u.Role == "Vet" && u.IsActive).ToListAsync();
        }

        public async Task<IActionResult> Services()
        {
            var services = await _context.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.Category).ThenBy(s => s.Name)
                .ToListAsync();
            return View(services);
        }

        public async Task<IActionResult> MyAnimals()
        {
            var userId = GetCurrentUserId();
            var animals = await _context.Animals
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.MedicalRecords)
                .Where(a => a.OwnerId == userId)
                .ToListAsync();
            return View(animals);
        }

        [HttpGet]
        public IActionResult AddAnimal() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddAnimal(Animal animal)
        {
            var userId = GetCurrentUserId();
            animal.OwnerId = userId;
            animal.IsHomeless = false;
            animal.CreatedAt = DateTime.Now;
            _context.Animals.Add(animal);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Питомец успешно добавлен!";
            return RedirectToAction("MyAnimals");
        }

        public async Task<IActionResult> AppointmentHistory()
        {
            var userId = GetCurrentUserId();
            var history = await _context.VwClientHistories
                .Where(h => h.ClientId == userId)
                .OrderByDescending(h => h.AppointDate)
                .ToListAsync();
            return View(history);
        }

        public async Task<IActionResult> AppointmentDetails(int id)
        {
            var userId = GetCurrentUserId();
            var appointment = await _context.Appointments
                .Include(a => a.Animal).ThenInclude(an => an.MedicalCard)
                    .ThenInclude(mc => mc!.MedicalRecords).ThenInclude(mr => mr.Vet)
                .Include(a => a.Service)
                .Include(a => a.Vet)
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientId == userId);

            if (appointment == null) return NotFound();
            return View(appointment);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelAppointment(int id)
        {
            var userId = GetCurrentUserId();
            var appointment = await _context.Appointments
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientId == userId);
            if (appointment != null && appointment.Status == "waiting")
            {
                appointment.Status = "cancelled";
                await _context.SaveChangesAsync();
                TempData["Success"] = "Запись отменена.";
            }
            return RedirectToAction("Dashboard");
        }

        // ── Уведомления ─────────────────────────────────────────────────
        public async Task<IActionResult> Notifications()
        {
            var userId = GetCurrentUserId();

            // 1. Отменённые записи (последние 30 дней)
            var cancelled = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Where(a => a.ClientId == userId
                         && a.Status == "cancelled"
                         && a.AppointDate >= DateTime.Now.AddDays(-30))
                .OrderByDescending(a => a.AppointDate)
                .ToListAsync();

            // 2. Просроченные (ожидание, дата прошла) — нужно перенести/отменить
            var overdueApts = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Where(a => a.ClientId == userId
                         && a.Status == "waiting"
                         && a.AppointDate < DateTime.Now)
                .OrderByDescending(a => a.AppointDate)
                .ToListAsync();

            // 3. Предстоящие (в течение 7 дней) — напоминания
            var upcoming = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Vet)
                .Where(a => a.ClientId == userId
                         && a.Status == "waiting"
                         && a.AppointDate >= DateTime.Now
                         && a.AppointDate <= DateTime.Now.AddDays(7))
                .OrderBy(a => a.AppointDate)
                .ToListAsync();

            // 4. Животные с просроченной вакцинацией
            var animals = await _context.Animals
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.Vaccinations)
                .Where(a => a.OwnerId == userId)
                .ToListAsync();

            // 5. Недавно завершённые приёмы (информация)
            var recentDone = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Vet)
                .Where(a => a.ClientId == userId
                         && a.Status == "completed"
                         && a.AppointDate >= DateTime.Now.AddDays(-14))
                .OrderByDescending(a => a.AppointDate)
                .Take(5)
                .ToListAsync();

            ViewBag.CancelledApts = cancelled;
            ViewBag.OverdueApts   = overdueApts;
            ViewBag.UpcomingApts  = upcoming;
            ViewBag.Animals       = animals;
            ViewBag.RecentDone    = recentDone;

            return View();
        }

        // ── Волонтёрские задачи ─────────────────────────────────────────

        [HttpGet]
        public async Task<IActionResult> VolunteerTasks()
        {
            var userId = GetCurrentUserId();

            var myTasks = await _context.VolunteerTasks
                .Include(t => t.Animal)
                .Include(t => t.VolunteerActivities)
                .Where(t => t.CreatedBy == userId)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            ViewBag.Animals = await _context.Animals
                .Where(a => a.OwnerId == userId)
                .OrderBy(a => a.Name)
                .ToListAsync();

            return View(myTasks);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateVolunteerTask(
            string title, string taskType, string urgency,
            string? description, int? animalId)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                TempData["Error"] = "Укажите название запроса";
                return RedirectToAction(nameof(VolunteerTasks));
            }

            var userId = GetCurrentUserId();

            var task = new VolunteerTask
            {
                Title       = title.Trim(),
                TaskType    = taskType ?? "Другое",
                Urgency     = urgency  ?? "Средняя",
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                Status      = "Открыта",
                CreatedBy   = userId,
                CreatedAt   = DateTime.Now,
                AnimalId    = (animalId.HasValue && animalId > 0) ? animalId : null
            };

            _context.VolunteerTasks.Add(task);
            await _context.SaveChangesAsync();

            // Уведомления всем активным волонтёрам
            var volunteers = await _context.Users
                .Where(u => u.Role == "Volunteer" && u.IsActive)
                .ToListAsync();

            if (volunteers.Any())
            {
                var creator = await _context.Users.FindAsync(userId);
                var notifications = volunteers.Select(v => new VolunteerNotification
                {
                    VolunteerId = v.Id,
                    TaskId      = task.Id,
                    Message     = $"Новый запрос: «{task.Title}» — {task.TaskType}, срочность: {task.Urgency}",
                    IsRead      = false,
                    CreatedAt   = DateTime.Now
                }).ToList();

                _context.VolunteerNotifications.AddRange(notifications);
                await _context.SaveChangesAsync();

                foreach (var vol in volunteers.Where(v => !string.IsNullOrWhiteSpace(v.Email)))
                {
                    try
                    {
                        await _emailService.SendVolunteerNewTaskAsync(
                            volEmail  : vol.Email,
                            volName   : vol.FullName,
                            taskTitle : task.Title,
                            clientName: creator?.FullName ?? "Клиент",
                            taskType  : task.TaskType,
                            urgency   : task.Urgency);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Не удалось отправить email волонтёру {Id}", vol.Id);
                    }
                }
            }

            TempData["Success"] = "Запрос отправлен! Волонтёры получат уведомление и смогут взяться за выполнение.";
            return RedirectToAction(nameof(VolunteerTasks));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelMyVolunteerTask(int id)
        {
            var userId = GetCurrentUserId();

            var task = await _context.VolunteerTasks
                .FirstOrDefaultAsync(t => t.Id == id && t.CreatedBy == userId);

            if (task == null)
            {
                TempData["Error"] = "Задача не найдена";
                return RedirectToAction(nameof(VolunteerTasks));
            }

            if (task.Status != "Открыта")
            {
                TempData["Error"] = "Отменить можно только открытый запрос";
                return RedirectToAction(nameof(VolunteerTasks));
            }

            task.Status = "Отменена";
            await _context.SaveChangesAsync();

            TempData["Success"] = "Запрос отменён";
            return RedirectToAction(nameof(VolunteerTasks));
        }
    }
}
