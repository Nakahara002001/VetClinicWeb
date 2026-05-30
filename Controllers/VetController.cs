using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using VetClinicWeb.Data;
using VetClinicWeb.Models;
using VetClinicWeb.Services;

namespace VetClinicWeb.Controllers
{
    [Authorize(Roles = "Vet")]
    public class VetController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<VetController> _logger;
        private readonly EmailService _emailService;

        public VetController(
            ApplicationDbContext context,
            ILogger<VetController> logger,
            EmailService emailService)
        {
            _context      = context;
            _logger       = logger;
            _emailService = emailService;
        }

        private int GetCurrentUserId()
        {
            var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return userIdClaim != null && int.TryParse(userIdClaim, out var id) ? id : 0;
        }

        private static string GetStatusLabel(string? status) => status switch
        {
            "waiting"     => "Ожидание",
            "in_progress" => "В процессе",
            "completed"   => "Завершён",
            "cancelled"   => "Отменён",
            _             => status ?? "—"
        };

        // =====================================================
        // ГЛАВНАЯ ПАНЕЛЬ (DASHBOARD)
        // =====================================================

        public async Task<IActionResult> Dashboard()
        {
            var vetId = GetCurrentUserId();
            var today    = DateTime.Today;
            var tomorrow = today.AddDays(1);

            var todayAppointments = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Client)
                .Where(a => a.VetId == vetId
                         && a.AppointDate >= today
                         && a.AppointDate < tomorrow)
                .OrderBy(a => a.AppointDate)
                .ToListAsync();

            var upcomingAppointments = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Client)
                .Where(a => a.VetId == vetId
                         && a.AppointDate >= tomorrow
                         && a.Status != "cancelled"
                         && a.Status != "completed")
                .OrderBy(a => a.AppointDate)
                .Take(10)
                .ToListAsync();

            ViewBag.TodayAppointments    = todayAppointments;
            ViewBag.UpcomingAppointments = upcomingAppointments;
            ViewBag.TotalDone       = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "completed");
            ViewBag.TotalWaiting    = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "waiting");
            ViewBag.TotalInProgress = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "in_progress");
            ViewBag.TotalCancelled  = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "cancelled");

            if (TempData["Success"] is string msg) ViewBag.Success = msg;

            return View();
        }

        // =====================================================
        // ПРОФИЛЬ ВЕТЕРИНАРА
        // =====================================================

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var userId = GetCurrentUserId();
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (TempData["Success"] is string msg) ViewBag.Success = msg;
            if (TempData["Error"]   is string err) ViewBag.Error   = err;

            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(string fullName, string email, string? phone, string? specialization)
        {
            var userId = GetCurrentUserId();
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length < 3)
            {
                ViewBag.Error = "ФИО должно содержать не менее 3 символов";
                return View(user);
            }

            if (await _context.Users.AnyAsync(u => u.Email == email && u.Id != userId))
            {
                ViewBag.Error = "Пользователь с таким email уже существует";
                return View(user);
            }

            user.FullName       = fullName.Trim();
            user.Email          = email.Trim();
            user.Phone          = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
            user.Specialization = string.IsNullOrWhiteSpace(specialization) ? null : specialization.Trim();

            await _context.SaveChangesAsync();

            // Обновляем cookie с актуальными данными, чтобы имя/email не были устаревшими
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name,           user.FullName),
                new Claim(ClaimTypes.Email,          user.Email),
                new Claim(ClaimTypes.Role,           user.Role),
                new Claim("UserId",                  user.Id.ToString())
            };
            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(claimsIdentity),
                new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7) });

            TempData["Success"] = "Профиль успешно обновлён!";
            return RedirectToAction(nameof(Profile));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var userId = GetCurrentUserId();
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (user.PasswordHash != currentPassword)
            {
                TempData["Error"] = "Текущий пароль введён неверно";
                return RedirectToAction(nameof(Profile));
            }

            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 4)
            {
                TempData["Error"] = "Новый пароль должен быть не менее 4 символов";
                return RedirectToAction(nameof(Profile));
            }

            if (newPassword != confirmPassword)
            {
                TempData["Error"] = "Пароли не совпадают";
                return RedirectToAction(nameof(Profile));
            }

            user.PasswordHash = newPassword;
            await _context.SaveChangesAsync();
            TempData["Success"] = "Пароль успешно изменён!";
            return RedirectToAction(nameof(Profile));
        }

        // =====================================================
        // УПРАВЛЕНИЕ ПРИЁМАМИ
        // =====================================================

        public async Task<IActionResult> Appointments(string? status, DateTime? dateFrom, DateTime? dateTo)
        {
            var vetId = GetCurrentUserId();

            var query = _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Client)
                .Where(a => a.VetId == vetId)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
                query = query.Where(a => a.Status == status);
            if (dateFrom.HasValue)
                query = query.Where(a => a.AppointDate >= dateFrom.Value);
            if (dateTo.HasValue)
                query = query.Where(a => a.AppointDate <= dateTo.Value.AddDays(1));

            var appointments = await query
                .OrderByDescending(a => a.AppointDate)
                .ToListAsync();

            ViewBag.StatusFilter = status;
            ViewBag.DateFrom     = dateFrom?.ToString("yyyy-MM-dd");
            ViewBag.DateTo       = dateTo?.ToString("yyyy-MM-dd");

            return View(appointments);
        }

        public async Task<IActionResult> AppointmentDetails(int id)
        {
            var vetId = GetCurrentUserId();

            var appointment = await _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Service)
                .Include(a => a.Animal)
                    .ThenInclude(an => an.MedicalCard)
                        .ThenInclude(mc => mc!.MedicalRecords)
                            .ThenInclude(mr => mr.Vet)
                .Include(a => a.Animal)
                    .ThenInclude(an => an.MedicalCard)
                        .ThenInclude(mc => mc!.Vaccinations)
                .FirstOrDefaultAsync(a => a.Id == id && a.VetId == vetId);

            if (appointment == null) return NotFound();

            // Для формы добавления: список позиций склада с остатком
            ViewBag.InventoryItems = await _context.Inventories
                .Where(i => i.Quantity > 0)
                .OrderBy(i => i.Name)
                .ToListAsync();

            // Для таймлайна: препараты, сгруппированные по MedicalRecordId
            var allMeds = await _context.AppointmentMedicines
                .Include(am => am.InventoryItem)
                .Where(am => am.AppointmentId == id)
                .OrderBy(am => am.AddedAt)
                .ToListAsync();

            // null-ключи недопустимы в Dictionary — отбираем только записи,
            // привязанные к конкретной записи медкарты, и используем int (не int?) как ключ
            ViewBag.MedicinesByRecord = allMeds
                .Where(am => am.MedicalRecordId.HasValue)
                .GroupBy(am => am.MedicalRecordId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            if (TempData["Success"] is string msg) ViewBag.Success = msg;
            if (TempData["Error"]   is string err) ViewBag.Error   = err;

            return View(appointment);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int id, string status, string? cancelReason = null)
        {
            var vetId = GetCurrentUserId();
            var appointment = await _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .FirstOrDefaultAsync(a => a.Id == id && a.VetId == vetId);

            if (appointment == null) return NotFound();

            var allowed = new[] { "waiting", "in_progress", "completed", "cancelled" };
            if (!allowed.Contains(status)) return BadRequest();

            var oldStatus = appointment.Status;
            appointment.Status = status;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                var msg = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Не удалось изменить статус: {msg}";
                return RedirectToAction(nameof(AppointmentDetails), new { id });
            }

            // При завершении — создаём финансовую запись (если её ещё нет)
            if (status == "completed" && oldStatus != "completed")
            {
                var financeExists = await _context.Finances.AnyAsync(f => f.AppointmentId == id);
                if (!financeExists)
                {
                    _context.Finances.Add(new Finance
                    {
                        FinType       = "income",
                        Amount        = appointment.TotalCost ?? appointment.Service?.Price ?? 0,
                        Description   = $"Завершён приём: {appointment.Service?.Name ?? "Услуга"}",
                        AppointmentId = id,
                        CreatedBy     = vetId,
                        FinDate       = DateTime.Now
                    });
                    await _context.SaveChangesAsync();
                }
            }

            // При отмене врачом — письмо КЛИЕНТУ и ВРАЧУ
            if (status == "cancelled" && oldStatus != "cancelled")
            {
                // 1. Клиенту — запись отменена, причина
                try
                {
                    if (!string.IsNullOrWhiteSpace(appointment.Client?.Email))
                    {
                        await _emailService.SendClientAppointmentCancelledAsync(
                            clientEmail  : appointment.Client.Email,
                            clientName   : appointment.Client.FullName,
                            animalName   : appointment.Animal?.Name ?? "питомец",
                            serviceName  : appointment.Service?.Name ?? "услуга",
                            appointDate  : appointment.AppointDate,
                            cancelledBy  : "ветеринарным врачом",
                            cancelReason : cancelReason);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не удалось отправить уведомление клиенту об отмене.");
                }

                // 2. Врачу — подтверждение что он отменил запись
                try
                {
                    var vetUser = await _context.Users.FindAsync(vetId);
                    if (vetUser != null && !string.IsNullOrWhiteSpace(vetUser.Email))
                    {
                        await _emailService.SendVetCancellationConfirmationAsync(
                            vetEmail    : vetUser.Email,
                            vetName     : vetUser.FullName,
                            clientName  : appointment.Client?.FullName ?? "Клиент",
                            animalName  : appointment.Animal?.Name ?? "питомец",
                            serviceName : appointment.Service?.Name ?? "услуга",
                            appointDate : appointment.AppointDate,
                            cancelReason: cancelReason ?? "Причина не указана");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не удалось отправить подтверждение врачу об отмене.");
                }
            }

            TempData["Success"] = $"Статус изменён: «{GetStatusLabel(status)}»";
            return RedirectToAction(nameof(AppointmentDetails), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> EditAppointment(int id)
        {
            var vetId = GetCurrentUserId();
            var appointment = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .Include(a => a.Client)
                .FirstOrDefaultAsync(a => a.Id == id && a.VetId == vetId);

            if (appointment == null) return NotFound();

            ViewBag.Services = await _context.Services.Where(s => s.IsActive).ToListAsync();

            // Для выпадающего списка препаратов — только позиции с остатком > 0
            ViewBag.InventoryItems = await _context.Inventories
                .Where(i => i.Quantity > 0)
                .OrderBy(i => i.Name)
                .ToListAsync();

            // Уже добавленные препараты к этому приёму
            ViewBag.UsedMedicines = await _context.AppointmentMedicines
                .Include(am => am.InventoryItem)
                .Where(am => am.AppointmentId == id)
                .OrderBy(am => am.AddedAt)
                .ToListAsync();

            if (TempData["Success"] is string s) ViewBag.Success = s;
            if (TempData["Error"]   is string e) ViewBag.Error   = e;

            return View(appointment);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAppointment(int id, string? complaints, decimal? totalCost, int serviceId)
        {
            var vetId = GetCurrentUserId();
            var appointment = await _context.Appointments
                .FirstOrDefaultAsync(a => a.Id == id && a.VetId == vetId);

            if (appointment == null) return NotFound();

            appointment.Complaints = complaints;
            appointment.TotalCost  = totalCost;
            appointment.ServiceId  = serviceId;

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = "Данные приёма сохранены.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Не удалось сохранить приём: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(AppointmentDetails), new { id });
        }

        // =====================================================
        // ЕДИНОЕ СОХРАНЕНИЕ: запись медкарты + препараты
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveRecordAndMedicines(
            int appointmentId, int animalId,
            string? diagnosis, string? treatment, string? notes,
            int[]? inventoryItemIds, decimal[]? quantities)
        {
            var vetId = GetCurrentUserId();

            var apptExists = await _context.Appointments
                .AnyAsync(a => a.Id == appointmentId && a.VetId == vetId);
            if (!apptExists) return NotFound();

            // ── 1. Сохраняем запись медкарты ──────────────────────────────
            int? newRecordId = null;
            bool hasRecordContent = !string.IsNullOrWhiteSpace(diagnosis)
                                 || !string.IsNullOrWhiteSpace(treatment)
                                 || !string.IsNullOrWhiteSpace(notes);

            if (hasRecordContent)
            {
                var medCard = await _context.MedicalCards
                    .FirstOrDefaultAsync(mc => mc.AnimalId == animalId);

                if (medCard == null)
                {
                    medCard = new VetClinicWeb.Models.MedicalCard
                    {
                        AnimalId  = animalId,
                        CreatedAt = DateTime.Now
                    };
                    _context.MedicalCards.Add(medCard);
                    await _context.SaveChangesAsync();
                }

                var record = new VetClinicWeb.Models.MedicalRecord
                {
                    CardId     = medCard.Id,
                    VetId      = vetId,
                    RecordDate = DateTime.Now,
                    Diagnosis  = string.IsNullOrWhiteSpace(diagnosis)  ? null : diagnosis.Trim(),
                    Treatment  = string.IsNullOrWhiteSpace(treatment)  ? null : treatment.Trim(),
                    Notes      = string.IsNullOrWhiteSpace(notes)      ? null : notes.Trim()
                };
                _context.MedicalRecords.Add(record);
                await _context.SaveChangesAsync();
                newRecordId = record.Id;
            }

            // ── 2. Списываем препараты ─────────────────────────────────────
            var errors = new List<string>();

            if (inventoryItemIds != null && quantities != null)
            {
                int count = Math.Min(inventoryItemIds.Length, quantities.Length);
                for (int i = 0; i < count; i++)
                {
                    var itemId = inventoryItemIds[i];
                    var qty    = quantities[i];
                    if (itemId <= 0 || qty <= 0) continue;

                    // Перезагружаем актуальный остаток (предыдущие итерации уже могли его изменить)
                    var item = await _context.Inventories.FindAsync(itemId);
                    if (item == null) { errors.Add($"Препарат #{itemId} не найден"); continue; }

                    if (item.Quantity < qty)
                    {
                        errors.Add($"Недостаточно «{item.Name}»: есть {item.Quantity} {item.Unit}, нужно {qty}");
                        continue;
                    }

                    _context.AppointmentMedicines.Add(new VetClinicWeb.Models.AppointmentMedicine
                    {
                        AppointmentId   = appointmentId,
                        InventoryItemId = itemId,
                        MedicalRecordId = newRecordId,
                        Quantity        = qty,
                        AddedAt         = DateTime.Now
                    });

                    // Триггер trg_InventoryMovements_UpdateQty спишет остаток автоматически
                    _context.InventoryMovements.Add(new VetClinicWeb.Models.InventoryMovement
                    {
                        ItemId  = itemId,
                        MovType = "Расход",
                        Quantity = qty,
                        Reason  = $"Списание на приём #{appointmentId}",
                        UserId  = vetId,
                        MovDate = DateTime.Now
                    });
                }

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    errors.Add(ex.InnerException?.Message ?? ex.Message);
                }
            }

            if (errors.Any())
                TempData["Error"] = string.Join("; ", errors);
            else if (hasRecordContent || (inventoryItemIds?.Length > 0))
                TempData["Success"] = "Запись сохранена" + (inventoryItemIds?.Length > 0 ? " и препараты списаны со склада." : ".");

            return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
        }

        // =====================================================
        // ПРЕПАРАТЫ НА ПРИЁМ (списание со склада)
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMedicine(int appointmentId, int inventoryItemId, decimal quantity)
        {
            var vetId = GetCurrentUserId();

            // Проверяем, что приём принадлежит этому врачу
            var apptExists = await _context.Appointments
                .AnyAsync(a => a.Id == appointmentId && a.VetId == vetId);
            if (!apptExists) return NotFound();

            if (quantity <= 0)
            {
                TempData["Error"] = "Количество должно быть больше нуля.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            // Проверяем остаток на складе
            var item = await _context.Inventories.FindAsync(inventoryItemId);
            if (item == null)
            {
                TempData["Error"] = "Препарат не найден.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            if (item.Quantity < quantity)
            {
                TempData["Error"] = $"Недостаточно остатка: есть {item.Quantity} {item.Unit}, запрошено {quantity}.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            // Записываем расход в таблицу AppointmentMedicines
            _context.AppointmentMedicines.Add(new VetClinicWeb.Models.AppointmentMedicine
            {
                AppointmentId   = appointmentId,
                InventoryItemId = inventoryItemId,
                Quantity        = quantity,
                AddedAt         = DateTime.Now
            });

            // Создаём движение склада (триггер trg_InventoryMovements_UpdateQty
            // автоматически спишет количество из Inventory.Quantity)
            _context.InventoryMovements.Add(new VetClinicWeb.Models.InventoryMovement
            {
                ItemId  = inventoryItemId,
                MovType = "Расход",
                Quantity = quantity,
                Reason  = $"Списание на приём #{appointmentId}",
                UserId  = vetId,
                MovDate = DateTime.Now
            });

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = $"«{item.Name}» — {quantity} {item.Unit} добавлено и списано со склада.";
            }
            catch (Exception ex)
            {
                var msg = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Не удалось списать препарат: {msg}";
            }

            return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveMedicine(int id, int appointmentId)
        {
            var vetId = GetCurrentUserId();

            var apptExists = await _context.Appointments
                .AnyAsync(a => a.Id == appointmentId && a.VetId == vetId);
            if (!apptExists) return NotFound();

            var med = await _context.AppointmentMedicines
                .Include(am => am.InventoryItem)
                .FirstOrDefaultAsync(am => am.Id == id && am.AppointmentId == appointmentId);

            if (med == null)
            {
                TempData["Error"] = "Запись о препарате не найдена.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            // Возвращаем на склад (приход)
            _context.InventoryMovements.Add(new VetClinicWeb.Models.InventoryMovement
            {
                ItemId   = med.InventoryItemId,
                MovType  = "Приход",
                Quantity = med.Quantity,
                Reason   = $"Возврат при удалении из приёма #{appointmentId}",
                UserId   = vetId,
                MovDate  = DateTime.Now
            });

            _context.AppointmentMedicines.Remove(med);

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = $"«{med.InventoryItem?.Name}» удалён, остаток возвращён на склад.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
        }

        // =====================================================
        // МЕДИЦИНСКИЕ ЗАПИСИ
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMedicalRecord(int appointmentId, int animalId,
            string? diagnosis, string? treatment, string? notes)
        {
            var vetId = GetCurrentUserId();

            // Получаем или создаём медицинскую карту
            var medCard = await _context.MedicalCards
                .FirstOrDefaultAsync(mc => mc.AnimalId == animalId);

            if (medCard == null)
            {
                medCard = new MedicalCard { AnimalId = animalId, CreatedAt = DateTime.Now };
                _context.MedicalCards.Add(medCard);
                await _context.SaveChangesAsync();
            }

            _context.MedicalRecords.Add(new MedicalRecord
            {
                CardId     = medCard.Id,
                VetId      = vetId,
                RecordDate = DateTime.Now,
                Diagnosis  = diagnosis,
                Treatment  = treatment,
                Notes      = notes
            });

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = "Запись добавлена в медицинскую карту.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Не удалось сохранить запись: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
        }

        // =====================================================
        // ВАКЦИНАЦИИ
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddVaccination(int appointmentId, int animalId,
            string vaccineName, DateTime vaccinatedAt, DateTime? nextDueDate, string? notes)
        {
            var vetId = GetCurrentUserId();

            if (string.IsNullOrWhiteSpace(vaccineName))
            {
                TempData["Error"] = "Название вакцины не может быть пустым.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            var appointmentExists = await _context.Appointments
                .AnyAsync(a => a.Id == appointmentId && a.VetId == vetId);
            if (!appointmentExists) return NotFound();

            var medCard = await _context.MedicalCards
                .FirstOrDefaultAsync(mc => mc.AnimalId == animalId);
            if (medCard == null)
            {
                TempData["Error"] = "Медицинская карта не найдена.";
                return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
            }

            _context.Vaccinations.Add(new Vaccination
            {
                CardId       = medCard.Id,
                VaccineName  = vaccineName.Trim(),
                VaccinatedAt = vaccinatedAt,
                NextDueDate  = nextDueDate,
                Notes        = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
            });

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Вакцинация «{vaccineName}» добавлена в медицинскую карту.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Не удалось сохранить вакцинацию: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(AppointmentDetails), new { id = appointmentId });
        }

        // =====================================================
        // МЕДИЦИНСКИЕ КАРТЫ ЖИВОТНЫХ
        // =====================================================

        public async Task<IActionResult> MedCards(string? search)
        {
            var vetId = GetCurrentUserId();

            // Все ID животных, которых лечил этот врач
            var animalIds = await _context.Appointments
                .Where(a => a.VetId == vetId)
                .Select(a => a.AnimalId)
                .Distinct()
                .ToListAsync();

            var query = _context.Animals
                .Include(a => a.Owner)
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.MedicalRecords)
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.Vaccinations)
                .Where(a => animalIds.Contains(a.Id))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(a =>
                    a.Name.Contains(search) ||
                    a.Species.Contains(search) ||
                    (a.Breed != null && a.Breed.Contains(search)) ||
                    a.Owner!.FullName.Contains(search));

            var animals = await query.OrderBy(a => a.Name).ToListAsync();

            ViewBag.Search = search;
            return View(animals);
        }

        // Медкарта конкретного животного (полная история)
        public async Task<IActionResult> AnimalMedCard(int id)
        {
            var vetId = GetCurrentUserId();

            // Проверяем что этот врач работал с животным
            var hasAccess = await _context.Appointments
                .AnyAsync(a => a.VetId == vetId && a.AnimalId == id);
            if (!hasAccess) return Forbid();

            var animal = await _context.Animals
                .Include(a => a.Owner)
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.MedicalRecords.OrderByDescending(r => r.RecordDate))
                        .ThenInclude(mr => mr.Vet)
                .Include(a => a.MedicalCard)
                    .ThenInclude(mc => mc!.Vaccinations.OrderByDescending(v => v.VaccinatedAt))
                .FirstOrDefaultAsync(a => a.Id == id);

            if (animal == null) return NotFound();

            var appointments = await _context.Appointments
                .Include(a => a.Service)
                .Where(a => a.VetId == vetId && a.AnimalId == id)
                .OrderByDescending(a => a.AppointDate)
                .ToListAsync();

            ViewBag.Appointments = appointments;
            return View(animal);
        }

        // =====================================================
        // УВЕДОМЛЕНИЯ
        // =====================================================

        public async Task<IActionResult> Notifications()
        {
            var vetId = GetCurrentUserId();
            var now   = DateTime.Now;

            // Просроченные (ожидание + дата уже прошла)
            var overdue = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Client)
                .Include(a => a.Service)
                .Where(a => a.VetId == vetId && a.Status == "waiting" && a.AppointDate < now)
                .OrderBy(a => a.AppointDate)
                .ToListAsync();

            // Предстоящие (ожидание + дата в будущем)
            var upcoming = await _context.Appointments
                .Include(a => a.Animal)
                .Include(a => a.Client)
                .Include(a => a.Service)
                .Where(a => a.VetId == vetId && a.Status == "waiting" && a.AppointDate >= now)
                .OrderBy(a => a.AppointDate)
                .Take(15)
                .ToListAsync();

            // Животные этого врача с просроченной вакцинацией
            var myAnimalIds = await _context.Appointments
                .Where(a => a.VetId == vetId)
                .Select(a => a.AnimalId)
                .Distinct()
                .ToListAsync();

            var overdueVacc = await _context.Vaccinations
                .Include(v => v.Card)
                    .ThenInclude(mc => mc.Animal)
                        .ThenInclude(a => a!.Owner)
                .Where(v => v.NextDueDate.HasValue
                         && v.NextDueDate.Value < DateTime.Today
                         && myAnimalIds.Contains(v.Card.AnimalId))
                .OrderBy(v => v.NextDueDate)
                .Take(20)
                .ToListAsync();

            ViewBag.Overdue       = overdue;
            ViewBag.Upcoming      = upcoming;
            ViewBag.OverdueVacc   = overdueVacc;

            return View();
        }

        // =====================================================
        // СТАТИСТИКА
        // =====================================================

        public async Task<IActionResult> Statistics()
        {
            var vetId = GetCurrentUserId();

            // Данные из DB-view (для имени врача и специализации)
            var workload = await _context.VwVetWorkloads
                .FirstOrDefaultAsync(v => v.VetId == vetId);

            // Считаем статусы напрямую из Appointments (точные данные)
            var totalCount     = await _context.Appointments.CountAsync(a => a.VetId == vetId);
            var doneCount      = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "completed");
            var cancelledCount = await _context.Appointments.CountAsync(a => a.VetId == vetId && a.Status == "cancelled");
            var otherCount     = Math.Max(0, totalCount - doneCount - cancelledCount);

            // Статистика по месяцам (последние 6 месяцев, только завершённые)
            var monthlyStats = await _context.Appointments
                .Where(a => a.VetId == vetId && a.Status == "completed")
                .GroupBy(a => new { a.AppointDate.Year, a.AppointDate.Month })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Year).ThenByDescending(x => x.Month)
                .Take(6)
                .ToListAsync();

            // Последние записи в медкарты
            var recentRecords = await _context.MedicalRecords
                .Include(mr => mr.Card)
                    .ThenInclude(mc => mc.Animal)
                .Where(mr => mr.VetId == vetId)
                .OrderByDescending(mr => mr.RecordDate)
                .Take(10)
                .ToListAsync();

            ViewBag.Workload       = workload;
            ViewBag.MonthlyStats   = monthlyStats;
            ViewBag.RecentRecords  = recentRecords;
            ViewBag.TotalCount     = totalCount;
            ViewBag.DoneCount      = doneCount;
            ViewBag.CancelledCount = cancelledCount;
            ViewBag.OtherCount     = otherCount;

            return View();
        }
    }
}
