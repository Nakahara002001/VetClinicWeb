using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using VetClinicWeb.Data;
using VetClinicWeb.Models;
using VetClinicWeb.Services;

namespace VetClinicWeb.Controllers
{
    [Authorize(Roles = "Volunteer")]
    public class VolunteerController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EmailService _emailService;
        private readonly ILogger<VolunteerController> _logger;

        public VolunteerController(
            ApplicationDbContext context,
            EmailService emailService,
            ILogger<VolunteerController> logger)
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

            var myActiveTasks = await _context.VolunteerActivities
                .Include(va => va.Task)
                .Where(va => va.VolunteerId == userId && va.CompletedAt == null)
                .OrderBy(va => va.TakenAt)
                .ToListAsync();

            var openTasksCount = await _context.VolunteerTasks
                .CountAsync(t => t.Status == "Открыта");

            var completedCount = await _context.VolunteerActivities
                .CountAsync(va => va.VolunteerId == userId && va.CompletedAt != null);

            var totalCount = await _context.VolunteerActivities
                .CountAsync(va => va.VolunteerId == userId);

            ViewBag.MyActiveTasks = myActiveTasks;
            ViewBag.OpenTasksCount = openTasksCount;
            ViewBag.CompletedCount = completedCount;
            ViewBag.TotalCount = totalCount;

            if (TempData["Success"] is string msg) ViewBag.Success = msg;
            if (TempData["Error"] is string err) ViewBag.Error = err;

            return View();
        }

        public async Task<IActionResult> Tasks(string? type, string? urgency)
        {
            var userId = GetCurrentUserId();

            var query = _context.VolunteerTasks
                .Include(t => t.Animal)
                .Include(t => t.CreatedByNavigation)
                .Where(t => t.Status == "Открыта")
                .AsQueryable();

            if (!string.IsNullOrEmpty(type))
                query = query.Where(t => t.TaskType == type);

            if (!string.IsNullOrEmpty(urgency))
            {
                var urgencyValue = urgency switch
                {
                    "High" => "Высокая",
                    "Normal" => "Средняя",
                    "Low" => "Низкая",
                    "Критическая" => "Критическая",
                    "Высокая" => "Высокая",
                    "Средняя" => "Средняя",
                    "Низкая" => "Низкая",
                    _ => urgency
                };
                query = query.Where(t => t.Urgency == urgencyValue);
            }

            var tasks = await query
                .OrderByDescending(t => t.Urgency == "Критическая")
                .ThenByDescending(t => t.Urgency == "Высокая")
                .ThenByDescending(t => t.Urgency == "Средняя")
                .ThenByDescending(t => t.Urgency == "Низкая")
                .ThenByDescending(t => t.CreatedAt)
                .ToListAsync();

            var myTaskIds = await _context.VolunteerActivities
                .Where(va => va.VolunteerId == userId && va.CompletedAt == null)
                .Select(va => va.TaskId)
                .ToListAsync();

            ViewBag.MyTaskIds = myTaskIds;
            ViewBag.TypeFilter = type;
            ViewBag.UrgencyFilter = urgency;

            return View(tasks);
        }

        [HttpGet]
        public async Task<IActionResult> CreateTask()
        {
            ViewBag.Animals = await _context.Animals
                .Where(a => a.IsHomeless)
                .ToListAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTask(VolunteerTask task)
        {
            try
            {
                var userId = GetCurrentUserId();

                // 🔧 Убираем ошибки валидации для полей, которые заполняем вручную
                ModelState.Remove("Status");
                ModelState.Remove("CreatedByNavigation");
                ModelState.Remove("VolunteerActivities");
                ModelState.Remove("Animal");

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    TempData["Error"] = $"Ошибка валидации: {string.Join(", ", errors)}";
                    ViewBag.Animals = await _context.Animals.Where(a => a.IsHomeless).ToListAsync();
                    return View(task);
                }

                // 🔧 Заполняем обязательные поля
                task.CreatedBy = userId;
                task.Status = "Открыта";
                task.CreatedAt = DateTime.Now;

                // Если TaskType не выбран, устанавливаем значение по умолчанию
                if (string.IsNullOrWhiteSpace(task.TaskType))
                {
                    task.TaskType = "Другое";
                }

                // Если Urgency не выбран, устанавливаем значение по умолчанию
                if (string.IsNullOrWhiteSpace(task.Urgency))
                {
                    task.Urgency = "Средняя";
                }

                // Если AnimalId = 0, устанавливаем null
                if (task.AnimalId.HasValue && task.AnimalId.Value == 0)
                {
                    task.AnimalId = null;
                }

                _context.VolunteerTasks.Add(task);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Задача успешно создана!";
                return RedirectToAction("Tasks");
            }
            catch (DbUpdateException ex)
            {
                var innerMessage = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка БД: {innerMessage}";
                ViewBag.Animals = await _context.Animals.Where(a => a.IsHomeless).ToListAsync();
                return View(task);
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.Message}";
                ViewBag.Animals = await _context.Animals.Where(a => a.IsHomeless).ToListAsync();
                return View(task);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcceptTask(int taskId)
        {
            try
            {
                var userId = GetCurrentUserId();

                var task = await _context.VolunteerTasks
                    .Include(t => t.CreatedByNavigation)
                    .FirstOrDefaultAsync(t => t.Id == taskId);
                if (task == null || task.Status != "Открыта")
                {
                    TempData["Error"] = "Задача недоступна.";
                    return RedirectToAction("Tasks");
                }

                var alreadyTaken = await _context.VolunteerActivities
                    .AnyAsync(va => va.TaskId == taskId && va.VolunteerId == userId && va.CompletedAt == null);
                if (alreadyTaken)
                {
                    TempData["Error"] = "Вы уже взяли эту задачу.";
                    return RedirectToAction("Tasks");
                }

                var activity = new VolunteerActivity
                {
                    TaskId = taskId,
                    VolunteerId = userId,
                    TakenAt = DateTime.Now
                };
                _context.VolunteerActivities.Add(activity);

                task.Status = "В процессе";
                await _context.SaveChangesAsync();

                // Уведомление клиенту — волонтёр взялся за задачу
                try
                {
                    var creator = task.CreatedByNavigation;
                    if (creator != null && !string.IsNullOrWhiteSpace(creator.Email))
                    {
                        await _emailService.SendClientVolunteerTaskUpdateAsync(
                            clientEmail : creator.Email,
                            clientName  : creator.FullName,
                            taskTitle   : task.Title,
                            newStatus   : "В процессе");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не удалось отправить email клиенту (AcceptTask).");
                }

                TempData["Success"] = "Задача принята! Удачи!";
                return RedirectToAction("Dashboard");
            }
            catch (DbUpdateException ex)
            {
                TempData["Error"] = $"Ошибка при принятии задачи: {ex.InnerException?.Message}";
                return RedirectToAction("Tasks");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CompleteTask(
            int activityId,
            string? reportText,
            IFormFile? reportFile)
        {
            try
            {
                var userId = GetCurrentUserId();

                var activity = await _context.VolunteerActivities
                    .Include(va => va.Task)
                        .ThenInclude(t => t.CreatedByNavigation)
                    .FirstOrDefaultAsync(va => va.Id == activityId && va.VolunteerId == userId);

                if (activity == null)
                {
                    TempData["Error"] = "Активность не найдена.";
                    return RedirectToAction("Dashboard");
                }

                if (activity.CompletedAt != null)
                {
                    TempData["Error"] = "Эта задача уже отмечена как выполненная.";
                    return RedirectToAction("Dashboard");
                }

                if (activity.Task == null)
                {
                    TempData["Error"] = "Связанная задача не найдена.";
                    return RedirectToAction("Dashboard");
                }

                // Сохранение файла отчёта
                if (reportFile != null && reportFile.Length > 0)
                {
                    var ext = Path.GetExtension(reportFile.FileName).ToLowerInvariant();
                    var allowed = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".mp4", ".mov", ".avi", ".mkv" };
                    if (!allowed.Contains(ext))
                    {
                        TempData["Error"] = "Допустимы только изображения (jpg, png, gif, webp) и видео (mp4, mov, avi, mkv).";
                        return RedirectToAction("Dashboard");
                    }

                    var uploadDir = Path.Combine("wwwroot", "uploads", "volunteer-reports");
                    Directory.CreateDirectory(uploadDir);

                    var fileName = $"report_{activityId}_{DateTime.Now:yyyyMMddHHmmss}{ext}";
                    var filePath = Path.Combine(uploadDir, fileName);

                    using var stream = new FileStream(filePath, FileMode.Create);
                    await reportFile.CopyToAsync(stream);

                    activity.ReportFilePath = $"/uploads/volunteer-reports/{fileName}";
                }

                activity.ReportText  = string.IsNullOrWhiteSpace(reportText) ? null : reportText.Trim();
                activity.CompletedAt = DateTime.Now;
                activity.Task.Status = "Завершена";

                await _context.SaveChangesAsync();

                // Уведомление клиенту — задача выполнена
                try
                {
                    var creator = activity.Task.CreatedByNavigation;
                    if (creator != null && !string.IsNullOrWhiteSpace(creator.Email))
                    {
                        await _emailService.SendClientVolunteerTaskUpdateAsync(
                            clientEmail : creator.Email,
                            clientName  : creator.FullName,
                            taskTitle   : activity.Task.Title,
                            newStatus   : "Завершена");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не удалось отправить email клиенту (CompleteTask).");
                }

                TempData["Success"] = "Задача отмечена как выполненная! Спасибо за помощь!";
                return RedirectToAction("Dashboard");
            }
            catch (DbUpdateException ex)
            {
                var innerMessage = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка БД: {innerMessage}";
                return RedirectToAction("Dashboard");
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.Message}";
                return RedirectToAction("Dashboard");
            }
        }

        public async Task<IActionResult> Notifications()
        {
            var userId = GetCurrentUserId();

            var notifications = await _context.VolunteerNotifications
                .Include(n => n.Task)
                .Where(n => n.VolunteerId == userId)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            // Помечаем все как прочитанные
            var unread = notifications.Where(n => !n.IsRead).ToList();
            if (unread.Any())
            {
                unread.ForEach(n => n.IsRead = true);
                await _context.SaveChangesAsync();
            }

            return View(notifications);
        }

        public async Task<IActionResult> MyActivity()
        {
            var userId = GetCurrentUserId();

            var activities = await _context.VolunteerActivities
                .Include(va => va.Task)
                    .ThenInclude(t => t.Animal)
                .Where(va => va.VolunteerId == userId)
                .OrderByDescending(va => va.TakenAt)
                .ToListAsync();

            return View(activities);
        }
    }
}