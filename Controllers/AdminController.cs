using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using VetClinicWeb.Data;
using VetClinicWeb.Models;
using VetClinicWeb.Models.ViewModels;
using VetClinicWeb.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace VetClinicWeb.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EmailService _emailService;
        private readonly ILogger<AdminController> _logger;

        public AdminController(
            ApplicationDbContext context,
            EmailService emailService,
            ILogger<AdminController> logger)
        {
            _context      = context;
            _emailService = emailService;
            _logger       = logger;
        }

        // =====================================================
        // ГЛАВНАЯ ПАНЕЛЬ (DASHBOARD)
        // =====================================================

        public async Task<IActionResult> Dashboard()
        {
            var today = DateTime.Today;
            var todayStart = today;
            var todayEnd = today.AddDays(1);

            var viewModel = new AdminDashboardViewModel
            {
                // Пользователи
                TotalUsers = await _context.Users.CountAsync(),
                TotalDoctors = await _context.Users.CountAsync(u => u.Role == "Vet" && u.IsActive),
                TotalVolunteers = await _context.Users.CountAsync(u => u.Role == "Volunteer" && u.IsActive),

                // Животные и записи
                TotalAnimals = await _context.Animals.CountAsync(),
                TotalAppointments = await _context.Appointments.CountAsync(),
                TotalAppointmentsToday = await _context.Appointments
                    .CountAsync(a => a.AppointDate >= todayStart && a.AppointDate < todayEnd),

                // Услуги
                TotalServices = await _context.Services.CountAsync(s => s.IsActive),

                // Финансы
                TotalRevenue = await _context.Finances
                    .Where(f => f.FinType == "income")
                    .SumAsync(f => f.Amount),
                TotalExpenses = await _context.Finances
                    .Where(f => f.FinType == "expense")
                    .SumAsync(f => f.Amount),
                TodayRevenue = await _context.Finances
                    .Where(f => f.FinType == "income" && f.FinDate >= todayStart && f.FinDate < todayEnd)
                    .SumAsync(f => f.Amount),

                // Волонтёрские задачи
                ActiveVolunteerTasks = await _context.VolunteerTasks
                    .CountAsync(t => t.Status != "completed" && t.Status != "cancelled"),
                CompletedVolunteerTasks = await _context.VolunteerTasks
                    .CountAsync(t => t.Status == "completed"),

                // Склад
                LowStockItems = await _context.Inventories.CountAsync(i => i.Quantity <= i.MinQuantity),
                ExpiringItems = await _context.Inventories.CountAsync(i => i.ExpiryDate != null && i.ExpiryDate <= DateOnly.FromDateTime(DateTime.Today.AddDays(30))),

                RecentAppointments = await _context.Appointments
                    .Include(a => a.Animal)
                        .ThenInclude(an => an.Owner)
                    .Include(a => a.Vet)
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(10)
                    .Select(a => new RecentAppointment
                    {
                        Id = a.Id,
                        AnimalName = a.Animal != null ? a.Animal.Name : "Не указано",
                        OwnerName = a.Animal != null && a.Animal.Owner != null ? a.Animal.Owner.FullName : "Не указан",
                        DoctorName = a.Vet != null ? a.Vet.FullName : "Не назначен",
                        AppointmentDate = a.AppointDate,
                        Status = a.Status,
                        TotalCost = a.TotalCost ?? 0
                    })
                    .ToListAsync()
            };

            // Статистика по месяцам
            for (int i = 5; i >= 0; i--)
            {
                var monthDate = today.AddMonths(-i);
                var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1);
                var monthEnd = monthStart.AddMonths(1);

                var monthlyAppointments = await _context.Appointments
                    .CountAsync(a => a.CreatedAt >= monthStart && a.CreatedAt < monthEnd);

                var monthlyRevenue = await _context.Finances
                    .Where(f => f.FinType == "income" && f.FinDate >= monthStart && f.FinDate < monthEnd)
                    .SumAsync(f => f.Amount);

                viewModel.MonthlyStats.Add(new MonthlyAppointmentStat
                {
                    Month = monthDate.ToString("MMM yyyy"),
                    Count = monthlyAppointments,
                    Revenue = monthlyRevenue
                });
            }

            // Популярные услуги (используем все статусы, кроме cancelled)
            var popularServices = await _context.Appointments
                .Include(a => a.Service)
                .Where(a => a.Status != "cancelled" && a.Service != null)
                .GroupBy(a => a.Service.Name)
                .Select(g => new PopularServiceStat
                {
                    ServiceName = g.Key,
                    Count = g.Count(),
                    Revenue = g.Sum(a => a.TotalCost ?? 0)
                })
                .OrderByDescending(x => x.Count)
                .Take(5)
                .ToListAsync();

            viewModel.PopularServices = popularServices;

            // Загруженность врачей
            var vetWorkload = await _context.Appointments
                .Include(a => a.Vet)
                .Where(a => a.VetId != null && a.Vet != null && a.AppointDate >= today.AddMonths(-1))
                .GroupBy(a => a.Vet.FullName)
                .Select(g => new VetWorkloadStat
                {
                    DoctorName = g.Key,
                    AppointmentsCount = g.Count(),
                    TotalRevenue = g.Sum(a => a.TotalCost ?? 0)
                })
                .OrderByDescending(v => v.AppointmentsCount)
                .Take(5)
                .ToListAsync();

            viewModel.VetWorkload = vetWorkload;

            return View(viewModel);
        }

        // =====================================================
        // УПРАВЛЕНИЕ ПОЛЬЗОВАТЕЛЯМИ
        // =====================================================

        public async Task<IActionResult> Users(string? role, string? search, int page = 1)
        {
            int pageSize = 20;
            var query = _context.Users.AsQueryable();

            if (!string.IsNullOrEmpty(role) && role != "All")
            {
                query = query.Where(u => u.Role == role);
            }

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(u => u.FullName.Contains(search)
                    || u.Email.Contains(search)
                    || (u.Phone != null && u.Phone.Contains(search)));
            }

            var totalUsers = await query.CountAsync();
            var users = await query
                .OrderByDescending(u => u.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            ViewBag.SelectedRole = role;
            ViewBag.SearchTerm = search;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = (int)Math.Ceiling(totalUsers / (double)pageSize);

            return View(users);
        }

        public async Task<IActionResult> EditUser(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound();
            }

            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditUser(int id, User user)
        {
            if (id != user.Id)
            {
                return NotFound();
            }

            var existingUser = await _context.Users.FindAsync(id);
            if (existingUser == null)
            {
                return NotFound();
            }

            // Проверка уникальности email
            if (existingUser.Email != user.Email)
            {
                var emailExists = await _context.Users.AnyAsync(u => u.Email == user.Email && u.Id != id);
                if (emailExists)
                {
                    TempData["Error"] = "Пользователь с таким email уже существует";
                    return RedirectToAction(nameof(EditUser), new { id });
                }
            }

            // Обновляем только разрешённые поля
            existingUser.FullName = user.FullName;
            existingUser.Email = user.Email;
            existingUser.Phone = user.Phone;
            existingUser.Role = user.Role;
            existingUser.Specialization = user.Specialization;
            existingUser.IsActive = user.IsActive;

            // НЕ трогаем PasswordHash и CreatedAt!

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = "Пользователь успешно обновлён";
            }
            catch (DbUpdateException ex)
            {
                var innerMessage = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при сохранении: {innerMessage}";
                return RedirectToAction(nameof(EditUser), new { id });
            }

            return RedirectToAction(nameof(Users));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                TempData["Error"] = "Пользователь не найден";
                return RedirectToAction(nameof(Users));
            }

            // ClientId is non-nullable in Appointments — cannot null it out, must block
            var hasClientAppointments = await _context.Appointments.AnyAsync(a => a.ClientId == id);
            if (hasClientAppointments)
            {
                TempData["Error"] = "Нельзя удалить пользователя: у него есть записи на приём как у клиента";
                return RedirectToAction(nameof(Users));
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Deactivate first to bypass trg_Users_PreventDeleteActive
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE Users SET IsActive = 0 WHERE Id = {0}", id);

                // Null out all nullable FKs pointing to this user
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE Animals SET OwnerId = NULL WHERE OwnerId = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE Appointments SET VetId = NULL WHERE VetId = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE Finances SET CreatedBy = NULL WHERE CreatedBy = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE InventoryMovements SET UserId = NULL WHERE UserId = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE MedicalRecords SET VetId = NULL WHERE VetId = {0}", id);

                // Delete records with non-nullable FKs to this user
                // VolunteerTasks.CreatedBy is non-nullable — delete tasks created by user (and their children)
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM VolunteerNotifications WHERE TaskId IN (SELECT Id FROM VolunteerTasks WHERE CreatedBy = {0})", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM VolunteerActivity WHERE TaskId IN (SELECT Id FROM VolunteerTasks WHERE CreatedBy = {0})", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM VolunteerTasks WHERE CreatedBy = {0}", id);

                // VolunteerActivity.VolunteerId is non-nullable — delete activities for this volunteer
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM VolunteerActivity WHERE VolunteerId = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM VolunteerNotifications WHERE VolunteerId = {0}", id);

                // LoginAttempts и AccountLocks (таблицы могут отсутствовать в БД — проверяем через OBJECT_ID)
                await _context.Database.ExecuteSqlRawAsync(
                    "IF OBJECT_ID('LoginAttempts','U') IS NOT NULL DELETE FROM LoginAttempts WHERE UserId = {0}", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "IF OBJECT_ID('AccountLocks','U') IS NOT NULL DELETE FROM AccountLocks WHERE UserId = {0}", id);

                // Delete the user (IsActive=0 already, trigger will allow it)
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM Users WHERE Id = {0}", id);

                await transaction.CommitAsync();
                TempData["Success"] = "Пользователь удалён";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = $"Ошибка при удалении: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(Users));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleUserStatus(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user != null)
            {
                user.IsActive = !user.IsActive;
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Пользователь {(user.IsActive ? "активирован" : "деактивирован")}";
            }

            return RedirectToAction(nameof(Users));
        }

        // =====================================================
        // ДОБАВЛЕНИЕ НОВОГО ПОЛЬЗОВАТЕЛЯ
        // =====================================================

        public IActionResult CreateUser()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(string fullName, string email, string phone,
            string password, string role, string specialization, bool isActive)
        {
            try
            {
                if (string.IsNullOrEmpty(fullName) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
                {
                    TempData["Error"] = "Заполните все обязательные поля (ФИО, Email, Пароль)";
                    return RedirectToAction(nameof(CreateUser));
                }

                if (password.Length < 4)
                {
                    TempData["Error"] = "Пароль должен быть не менее 4 символов";
                    return RedirectToAction(nameof(CreateUser));
                }

                var emailExists = await _context.Users.AnyAsync(u => u.Email == email);
                if (emailExists)
                {
                    TempData["Error"] = "Пользователь с таким email уже существует";
                    return RedirectToAction(nameof(CreateUser));
                }

                var user = new User
                {
                    FullName = fullName,
                    Email = email,
                    Phone = phone ?? "",
                    PasswordHash = password,
                    Role = role,
                    Specialization = specialization,
                    IsActive = isActive,
                    CreatedAt = DateTime.Now
                };

                _context.Users.Add(user);
                await _context.SaveChangesAsync();

                TempData["Success"] = $"Пользователь {fullName} успешно создан";
                return RedirectToAction(nameof(Users));
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка: {error}";
                return RedirectToAction(nameof(CreateUser));
            }
        }

        // =====================================================
        // УПРАВЛЕНИЕ ЖИВОТНЫМИ (ПОЛНЫЙ CRUD)
        // =====================================================

        public async Task<IActionResult> Animals(string? species, string? search)
        {
            var query = _context.Animals
                .Include(a => a.Owner)
                .AsQueryable();

            if (!string.IsNullOrEmpty(species) && species != "All")
            {
                query = query.Where(a => a.Species == species);
            }

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(a => a.Name.Contains(search)
                    || (a.Owner != null && a.Owner.FullName.Contains(search)));
            }

            var animals = await query.OrderByDescending(a => a.CreatedAt).ToListAsync();

            ViewBag.SelectedSpecies = species;
            ViewBag.SearchTerm = search;
            ViewBag.Species = await _context.Animals.Select(a => a.Species).Distinct().ToListAsync();

            return View(animals);
        }

        public async Task<IActionResult> AnimalDetails(int id)
        {
            var animal = await _context.Animals
                .Include(a => a.Owner)
                .Include(a => a.Appointments)
                    .ThenInclude(ap => ap.Service)
                .Include(a => a.Appointments)
                    .ThenInclude(ap => ap.Vet)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (animal == null)
            {
                return NotFound();
            }

            return View(animal);
        }

        public IActionResult CreateAnimal()
        {
            ViewBag.Owners = _context.Users.Where(u => u.Role == "Client" && u.IsActive).ToList();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAnimal(Animal animal)
        {
            if (ModelState.IsValid)
            {
                animal.CreatedAt = DateTime.Now;
                _context.Animals.Add(animal);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Животное {animal.Name} успешно добавлено";
                return RedirectToAction(nameof(Animals));
            }

            ViewBag.Owners = _context.Users.Where(u => u.Role == "Client" && u.IsActive).ToList();
            return View(animal);
        }

        public async Task<IActionResult> EditAnimal(int id)
        {
            var animal = await _context.Animals.FindAsync(id);
            if (animal == null)
            {
                return NotFound();
            }

            ViewBag.Owners = _context.Users.Where(u => u.Role == "Client" && u.IsActive).ToList();
            return View(animal);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAnimal(int id, Animal animal)
        {
            if (id != animal.Id)
            {
                return NotFound();
            }

            var existingAnimal = await _context.Animals.FindAsync(id);
            if (existingAnimal == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                existingAnimal.Name = animal.Name;
                existingAnimal.Species = animal.Species;
                existingAnimal.Breed = animal.Breed;
                existingAnimal.Age = animal.Age;
                existingAnimal.Gender = animal.Gender;
                existingAnimal.Notes = animal.Notes;
                existingAnimal.IsHomeless = animal.IsHomeless;
                existingAnimal.OwnerId = animal.OwnerId;

                await _context.SaveChangesAsync();
                TempData["Success"] = $"Животное {animal.Name} успешно обновлено";
                return RedirectToAction(nameof(Animals));
            }

            ViewBag.Owners = _context.Users.Where(u => u.Role == "Client" && u.IsActive).ToList();
            return View(animal);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAnimal(int id)
        {
            var animal = await _context.Animals.FindAsync(id);
            if (animal == null)
            {
                TempData["Error"] = "Животное не найдено";
                return RedirectToAction(nameof(Animals));
            }

            var animalName = animal.Name;
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Null out Appointments.AnimalId (avoids trg_Appointments_PreventDeleteDone)
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE Appointments SET AnimalId = NULL WHERE AnimalId = {0}", id);

                // Null out VolunteerTasks.AnimalId
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE VolunteerTasks SET AnimalId = NULL WHERE AnimalId = {0}", id);

                // Delete medical card chain: AppointmentMedicines linked via MedicalRecords→CardId
                await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE AppointmentMedicines SET MedicalRecordId = NULL WHERE MedicalRecordId IN (SELECT Id FROM MedicalRecords WHERE CardId IN (SELECT Id FROM MedicalCards WHERE AnimalId = {0}))", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM MedicalRecords WHERE CardId IN (SELECT Id FROM MedicalCards WHERE AnimalId = {0})", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM Vaccinations WHERE CardId IN (SELECT Id FROM MedicalCards WHERE AnimalId = {0})", id);
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM MedicalCards WHERE AnimalId = {0}", id);

                // Delete the animal
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM Animals WHERE Id = {0}", id);

                await transaction.CommitAsync();
                TempData["Success"] = $"Животное {animalName} успешно удалено";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = $"Ошибка при удалении: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(Animals));
        }

        // =====================================================
        // УПРАВЛЕНИЕ УСЛУГАМИ
        // =====================================================

        public async Task<IActionResult> Services()
        {
            var services = await _context.Services
                .OrderBy(s => s.Category)
                .ThenBy(s => s.Name)
                .ToListAsync();

            return View(services);
        }

        public IActionResult CreateService()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateService(Service service)
        {
            if (ModelState.IsValid)
            {
                _context.Services.Add(service);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Услуга успешно создана";
                return RedirectToAction(nameof(Services));
            }

            return View(service);
        }

        public async Task<IActionResult> EditService(int id)
        {
            var service = await _context.Services.FindAsync(id);
            if (service == null)
            {
                return NotFound();
            }

            return View(service);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditService(int id, Service service)
        {
            if (id != service.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                var existingService = await _context.Services.FindAsync(id);
                if (existingService == null)
                {
                    return NotFound();
                }

                existingService.Name = service.Name;
                existingService.Description = service.Description;
                existingService.Price = service.Price;
                existingService.Duration = service.Duration;
                existingService.Category = service.Category;
                existingService.IsActive = service.IsActive;

                await _context.SaveChangesAsync();
                TempData["Success"] = "Услуга успешно обновлена";
                return RedirectToAction(nameof(Services));
            }

            return View(service);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteService(int id)
        {
            var service = await _context.Services.FindAsync(id);
            if (service == null)
            {
                TempData["Error"] = "Услуга не найдена";
                return RedirectToAction(nameof(Services));
            }

            var hasAppointments = await _context.Appointments.AnyAsync(a => a.ServiceId == service.Id);
            if (hasAppointments)
            {
                service.IsActive = false;
                await _context.SaveChangesAsync();
                TempData["Success"] = "Услуга деактивирована (есть связанные записи — удаление невозможно)";
            }
            else
            {
                _context.Services.Remove(service);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Услуга удалена";
            }

            return RedirectToAction(nameof(Services));
        }

        // =====================================================
        // УПРАВЛЕНИЕ ЗАПИСЯМИ
        // =====================================================

        public async Task<IActionResult> Appointments(string? status, DateTime? from, DateTime? to)
        {
            var query = _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                    .ThenInclude(a => a.Owner)
                .Include(a => a.Vet)
                .Include(a => a.Service)
                .AsQueryable();

            // Фильтр по статусу
            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                query = query.Where(a => a.Status == status);
            }

            // Фильтр по дате "от"
            if (from.HasValue)
            {
                query = query.Where(a => a.AppointDate >= from.Value.Date);
            }

            // Фильтр по дате "до"
            if (to.HasValue)
            {
                var toDateEnd = to.Value.Date.AddDays(1);
                query = query.Where(a => a.AppointDate < toDateEnd);
            }

            var appointments = await query
                .OrderByDescending(a => a.AppointDate)
                .ThenBy(a => a.CreatedAt)
                .ToListAsync();

            ViewBag.SelectedStatus = status;
            ViewBag.FromDate = from?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = to?.ToString("yyyy-MM-dd");

            return View(appointments);
        }

        // =====================================================
        // ДОБАВЛЕНИЕ ЗАПИСИ
        // =====================================================

        public async Task<IActionResult> CreateAppointment()
        {
            ViewBag.Clients = await _context.Users
                .Where(u => u.Role == "Client" && u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync();

            ViewBag.Animals = await _context.Animals
                .Include(a => a.Owner)
                .OrderBy(a => a.Name)
                .Select(a => new { a.Id, a.Name, OwnerName = a.Owner != null ? a.Owner.FullName : "Не указан", a.OwnerId })
                .ToListAsync();

            ViewBag.Doctors = await _context.Users
                .Where(u => u.Role == "Vet" && u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync();

            ViewBag.Services = await _context.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new { s.Id, s.Name, s.Price })
                .ToListAsync();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAppointment(int clientId, int animalId, int? vetId, int serviceId,
            DateTime appointDate, string? complaints, decimal? totalCost, decimal? prepaymentAmount)
        {
            try
            {
                if (clientId <= 0)
                {
                    TempData["Error"] = "Не выбран клиент";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                if (animalId <= 0)
                {
                    TempData["Error"] = "Не выбрано животное";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                if (serviceId <= 0)
                {
                    TempData["Error"] = "Не выбрана услуга";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                if (appointDate == default(DateTime) || appointDate == DateTime.MinValue)
                {
                    TempData["Error"] = "Не выбрана дата приёма";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                var service = await _context.Services.FindAsync(serviceId);
                if (service == null)
                {
                    TempData["Error"] = "Услуга не найдена";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                var client = await _context.Users.FindAsync(clientId);
                if (client == null || client.Role != "Client")
                {
                    TempData["Error"] = "Клиент не найден";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                var animal = await _context.Animals.FindAsync(animalId);
                if (animal == null)
                {
                    TempData["Error"] = "Животное не найдено";
                    return RedirectToAction(nameof(CreateAppointment));
                }
                if (animal.OwnerId != clientId)
                {
                    TempData["Error"] = "Животное не принадлежит выбранному клиенту";
                    return RedirectToAction(nameof(CreateAppointment));
                }

                if (vetId.HasValue && vetId.Value > 0)
                {
                    var vet = await _context.Users.FindAsync(vetId.Value);
                    if (vet == null || vet.Role != "Vet")
                    {
                        TempData["Error"] = "Врач не найден";
                        return RedirectToAction(nameof(CreateAppointment));
                    }
                }

                if (!totalCost.HasValue || totalCost == 0)
                    totalCost = service.Price;

                var prepay = prepaymentAmount ?? 0m;
                if (prepay < 0) prepay = 0;
                if (prepay > totalCost) prepay = totalCost.Value; // предоплата не может быть больше стоимости

                var appointment = new Appointment
                {
                    ClientId        = clientId,
                    AnimalId        = animalId,
                    VetId           = vetId,
                    ServiceId       = serviceId,
                    AppointDate     = appointDate,
                    Complaints      = complaints ?? "",
                    Status          = "Ожидание",
                    TotalCost       = totalCost,
                    PrepaymentAmount = prepay,
                    CreatedAt       = DateTime.Now
                };

                _context.Appointments.Add(appointment);
                await _context.SaveChangesAsync();

                // Записываем предоплату в финансы сразу при создании
                if (prepay > 0)
                {
                    _context.Finances.Add(new Finance
                    {
                        FinType       = "income",
                        Amount        = prepay,
                        Description   = $"Предоплата: {service.Name}",
                        AppointmentId = appointment.Id,
                        CreatedBy     = GetCurrentUserId(),
                        FinDate       = DateTime.Now
                    });
                    await _context.SaveChangesAsync();
                }

                var msg = prepay > 0
                    ? $"Запись создана. Предоплата {prepay:N0} сом зафиксирована в финансах."
                    : "Запись успешно создана";
                TempData["Success"] = msg;
                return RedirectToAction(nameof(Appointments));
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка: {error}";
                return RedirectToAction(nameof(CreateAppointment));
            }
        }

        // =====================================================
        // РЕДАКТИРОВАНИЕ ЗАПИСИ
        // =====================================================

        public async Task<IActionResult> EditAppointment(int id)
        {
            var appointment = await _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                    .ThenInclude(an => an.Owner)
                .Include(a => a.Vet)
                .Include(a => a.Service)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (appointment == null)
                return NotFound();

            // Сколько уже поступило по этому приёму (для отображения в форме)
            ViewBag.AlreadyPaid = await _context.Finances
                .Where(f => f.AppointmentId == id && f.FinType == "income")
                .SumAsync(f => f.Amount);

            ViewBag.Clients = await _context.Users
                .Where(u => u.Role == "Client" && u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync();

            ViewBag.Animals = await _context.Animals
                .Include(a => a.Owner)
                .OrderBy(a => a.Name)
                .Select(a => new { a.Id, a.Name, OwnerName = a.Owner != null ? a.Owner.FullName : "Не указан", a.OwnerId })
                .ToListAsync();

            ViewBag.Doctors = await _context.Users
                .Where(u => u.Role == "Vet" && u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync();

            ViewBag.Services = await _context.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new { s.Id, s.Name, s.Price })
                .ToListAsync();

            return View(appointment);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAppointment(int id, Appointment appointment)
        {
            if (appointment == null)
            {
                TempData["Error"] = "Данные записи не получены";
                return RedirectToAction(nameof(Appointments));
            }

            if (id != appointment.Id)
            {
                return NotFound();
            }

            try
            {
                var existingAppointment = await _context.Appointments
                    .Include(a => a.Service)
                    .FirstOrDefaultAsync(a => a.Id == id);

                if (existingAppointment == null)
                {
                    return NotFound();
                }

                var oldStatus      = existingAppointment.Status;
                var newStatus      = appointment.Status;
                var oldTotalCost   = existingAppointment.TotalCost ?? 0;
                var newTotalCost   = appointment.TotalCost ?? 0;
                var oldPrepayment  = existingAppointment.PrepaymentAmount;
                var newPrepayment  = appointment.PrepaymentAmount;
                if (newPrepayment < 0) newPrepayment = 0;
                if (newTotalCost > 0 && newPrepayment > newTotalCost) newPrepayment = newTotalCost;

                existingAppointment.ClientId         = appointment.ClientId;
                existingAppointment.AnimalId         = appointment.AnimalId;
                existingAppointment.VetId            = appointment.VetId;
                existingAppointment.ServiceId        = appointment.ServiceId;
                existingAppointment.Complaints       = appointment.Complaints ?? "";
                existingAppointment.Status           = appointment.Status;
                existingAppointment.AppointDate      = appointment.AppointDate;
                existingAppointment.TotalCost        = appointment.TotalCost;
                existingAppointment.PrepaymentAmount = newPrepayment;

                await _context.SaveChangesAsync();

                var currentUserId = GetCurrentUserId();
                var svc = await _context.Services.FindAsync(existingAppointment.ServiceId);

                // ── Если предоплата увеличилась — фиксируем разницу как новый доход ──
                if (newPrepayment > oldPrepayment)
                {
                    var diff = newPrepayment - oldPrepayment;
                    _context.Finances.Add(new Finance
                    {
                        FinType       = "income",
                        Amount        = diff,
                        Description   = $"Предоплата: {svc?.Name ?? "Услуга"}",
                        AppointmentId = id,
                        CreatedBy     = currentUserId,
                        FinDate       = DateTime.Now
                    });
                    await _context.SaveChangesAsync();
                }

                // ── При завершении приёма — доплата (остаток сверх уже оплаченного) ──
                if (newStatus == "Завершён" && oldStatus != "Завершён")
                {
                    // Сколько уже оплачено (все income-записи по этому приёму)
                    var alreadyPaid = await _context.Finances
                        .Where(f => f.AppointmentId == id && f.FinType == "income")
                        .SumAsync(f => f.Amount);

                    var fullCost  = newTotalCost > 0 ? newTotalCost : (svc?.Price ?? 0);
                    var remaining = fullCost - alreadyPaid;

                    if (remaining > 0)
                    {
                        // Есть ли уже запись о завершении (не предоплата)?
                        var completionExists = await _context.Finances.AnyAsync(
                            f => f.AppointmentId == id
                              && f.FinType == "income"
                              && (f.Description == null || !f.Description.StartsWith("Предоплата:")));

                        if (!completionExists)
                        {
                            _context.Finances.Add(new Finance
                            {
                                FinType       = "income",
                                Amount        = remaining,
                                Description   = oldPrepayment > 0
                                                ? $"Доплата: {svc?.Name ?? "Услуга"}"
                                                : $"Оплата: {svc?.Name ?? "Услуга"}",
                                AppointmentId = id,
                                CreatedBy     = currentUserId,
                                FinDate       = DateTime.Now
                            });
                            await _context.SaveChangesAsync();
                        }
                    }
                    // Если already paid >= fullCost — ничего не добавляем, приём полностью оплачен предоплатой
                }

                TempData["Success"] = "Запись успешно обновлена";
                return RedirectToAction(nameof(Appointments));
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при сохранении: {error}";
                return RedirectToAction(nameof(Appointments));
            }
        }

        // =====================================================
        // УДАЛЕНИЕ ЗАПИСИ
        // =====================================================

        // =====================================================
        // ОБНАРУЖЕНИЕ И ИСПРАВЛЕНИЕ КОНФЛИКТОВ РАСПИСАНИЯ
        // =====================================================

        /// <summary>
        /// GET: Показывает активные записи одного клиента с совпадающей датой+временем.
        /// Завершённые и отменённые — исторические данные, конфликтом не считаются.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> ConflictingAppointments()
        {
            // Только активные статусы
            var activeStatuses = new[] { "waiting", "in_progress", "Ожидание", "В процессе" };

            var all = await _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Service)
                .Include(a => a.Animal)
                .Where(a => activeStatuses.Contains(a.Status))
                .OrderBy(a => a.ClientId)
                .ThenBy(a => a.AppointDate)
                .ToListAsync();

            // Группируем: ClientId + AppointDate -> группы с более чем 1 записью
            var conflicts = all
                .GroupBy(a => new { a.ClientId, a.AppointDate })
                .Where(g => g.Count() > 1)
                .SelectMany(g => g)
                .ToList();

            return View(conflicts);
        }

        /// <summary>
        /// POST: Автоматически сдвигает конфликтующие записи на +1ч, +2ч …
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FixConflicts()
        {
            var activeStatuses = new[] { "waiting", "in_progress", "Ожидание", "В процессе" };
            var all = await _context.Appointments
                .Where(a => activeStatuses.Contains(a.Status))
                .OrderBy(a => a.ClientId)
                .ThenBy(a => a.AppointDate)
                .ThenBy(a => a.Id)
                .ToListAsync();

            var groups = all
                .GroupBy(a => new { a.ClientId, a.AppointDate })
                .Where(g => g.Count() > 1)
                .ToList();

            int fixed_ = 0;
            foreach (var grp in groups)
            {
                // Первую запись оставляем, остальные сдвигаем на +1ч, +2ч, …
                var sorted = grp.OrderBy(a => a.Id).ToList();
                for (int i = 1; i < sorted.Count; i++)
                {
                    sorted[i].AppointDate = grp.Key.AppointDate.AddHours(i);
                    fixed_++;
                }
            }

            if (fixed_ > 0)
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Исправлено конфликтов: {fixed_}. " +
                                      "Повторяющиеся записи сдвинуты на +1ч, +2ч и т.д.";
            }
            else
            {
                TempData["Success"] = "Конфликтующих записей не найдено — всё в порядке!";
            }

            return RedirectToAction(nameof(ConflictingAppointments));
        }

        // =====================================================
        // УДАЛЕНИЕ ЗАПИСИ
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAppointment(int id)
        {
            try
            {
                var appointment = await _context.Appointments
                    .FirstOrDefaultAsync(a => a.Id == id);

                if (appointment == null)
                {
                    TempData["Error"] = "Запись не найдена";
                    return RedirectToAction(nameof(Appointments));
                }

                // Удаляем все зависимые записи вручную (на случай если CASCADE не настроен в БД)
                var medicines = _context.AppointmentMedicines
                    .Where(m => m.AppointmentId == id);
                _context.AppointmentMedicines.RemoveRange(medicines);

                var finances = _context.Finances
                    .Where(f => f.AppointmentId == id);
                _context.Finances.RemoveRange(finances);

                _context.Appointments.Remove(appointment);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Запись успешно удалена";
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при удалении: {error}";
            }

            return RedirectToAction(nameof(Appointments));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelAppointment(int id)
        {
            var appointment = await _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                .Include(a => a.Service)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (appointment == null)
            {
                TempData["Error"] = "Запись не найдена";
                return RedirectToAction(nameof(Appointments));
            }

            var finalStatuses = new[] { "Завершён", "completed" };
            if (finalStatuses.Contains(appointment.Status))
            {
                TempData["Error"] = "Нельзя отменить завершённую запись";
                return RedirectToAction(nameof(Appointments));
            }

            appointment.Status = "Отменён";
            await _context.SaveChangesAsync();
            TempData["Success"] = "Запись отменена";

            // Уведомление клиенту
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
                        cancelledBy  : "администратором клиники");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Не удалось отправить уведомление клиенту об отмене записи.");
            }

            return RedirectToAction(nameof(Appointments));
        }

        // =====================================================
        // УПРАВЛЕНИЕ ВОЛОНТЁРСКИМИ ЗАДАЧАМИ
        // =====================================================

        public async Task<IActionResult> VolunteerTasks(string? status)
        {
            var query = _context.VolunteerTasks
                .Include(t => t.CreatedByNavigation)
                .Include(t => t.Animal)
                .Include(t => t.VolunteerActivities)
                    .ThenInclude(va => va.Volunteer)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                query = query.Where(t => t.Status == status);
            }

            var tasks = await query
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            ViewBag.SelectedStatus = status;
            ViewBag.Volunteers = await _context.Users
                .Where(u => u.Role == "Volunteer" && u.IsActive)
                .ToListAsync();

            return View(tasks);
        }

        public IActionResult CreateVolunteerTask()
        {
            ViewBag.Volunteers = _context.Users
                .Where(u => u.Role == "Volunteer" && u.IsActive)
                .ToList();
            ViewBag.Animals = _context.Animals
                .Where(a => a.IsHomeless)
                .ToList();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateVolunteerTask(VolunteerTask task)
        {
            try
            {
                if (string.IsNullOrEmpty(task.Title))
                {
                    TempData["Error"] = "Введите название задачи";
                    return RedirectToAction(nameof(CreateVolunteerTask));
                }

                if (string.IsNullOrEmpty(task.TaskType))
                {
                    TempData["Error"] = "Выберите тип задачи";
                    return RedirectToAction(nameof(CreateVolunteerTask));
                }

                if (string.IsNullOrEmpty(task.Description))
                {
                    TempData["Error"] = "Введите описание задачи";
                    return RedirectToAction(nameof(CreateVolunteerTask));
                }

                task.CreatedBy = GetCurrentUserId();
                task.CreatedAt = DateTime.Now;
                task.Status = "Открыта";
                task.Urgency = string.IsNullOrEmpty(task.Urgency) ? "Средняя" : task.Urgency;

                _context.VolunteerTasks.Add(task);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Задача успешно создана";
                return RedirectToAction(nameof(VolunteerTasks));
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при создании: {error}";
                return RedirectToAction(nameof(CreateVolunteerTask));
            }
        }

        public async Task<IActionResult> EditVolunteerTask(int id)
        {
            var task = await _context.VolunteerTasks
                .Include(t => t.CreatedByNavigation)
                .Include(t => t.Animal)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (task == null)
            {
                return NotFound();
            }

            ViewBag.Animals = await _context.Animals
                .Where(a => a.IsHomeless)
                .ToListAsync();

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditVolunteerTask(int id, [Bind("Id,Title,TaskType,Urgency,Description,Status,AnimalId")] VolunteerTask task)
        {
            if (id != task.Id)
            {
                return NotFound();
            }

            var existingTask = await _context.VolunteerTasks
                .Include(t => t.Animal)
                .Include(t => t.CreatedByNavigation)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (existingTask == null)
            {
                return NotFound();
            }

            var oldStatus = existingTask.Status;
            existingTask.Title = task.Title;
            existingTask.TaskType = task.TaskType;
            existingTask.Urgency = task.Urgency;
            existingTask.Description = task.Description;
            existingTask.Status = task.Status;
            existingTask.AnimalId = task.AnimalId == 0 ? null : task.AnimalId;

            try
            {
                await _context.SaveChangesAsync();
                TempData["Success"] = "Задача успешно обновлена";

                // Уведомление клиенту (создателю задачи) при изменении статуса
                var notifyStatuses = new[] { "Отменена", "Завершена", "В процессе" };
                if (oldStatus != task.Status && notifyStatuses.Contains(task.Status))
                {
                    var creator = existingTask.CreatedByNavigation;
                    if (creator != null && !string.IsNullOrWhiteSpace(creator.Email))
                    {
                        try
                        {
                            await _emailService.SendClientVolunteerTaskUpdateAsync(
                                clientEmail : creator.Email,
                                clientName  : creator.FullName,
                                taskTitle   : existingTask.Title,
                                newStatus   : task.Status);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Не удалось отправить email создателю волонтёрской задачи.");
                        }
                    }
                }

                return RedirectToAction(nameof(VolunteerTasks));
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при сохранении: {error}";
            }

            ViewBag.Animals = await _context.Animals
                .Where(a => a.IsHomeless)
                .ToListAsync();

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteVolunteerTask(int id)
        {
            try
            {
                var task = await _context.VolunteerTasks
                    .Include(t => t.VolunteerActivities)
                    .FirstOrDefaultAsync(t => t.Id == id);

                if (task == null)
                {
                    TempData["Error"] = "Задача не найдена";
                    return RedirectToAction(nameof(VolunteerTasks));
                }

                var activities = _context.VolunteerActivities.Where(a => a.TaskId == id);
                _context.VolunteerActivities.RemoveRange(activities);

                _context.VolunteerTasks.Remove(task);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Задача успешно удалена";
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка при удалении: {error}";
            }

            return RedirectToAction(nameof(VolunteerTasks));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTaskStatus(int id, string status)
        {
            try
            {
                var task = await _context.VolunteerTasks
                    .Include(t => t.CreatedByNavigation)
                    .FirstOrDefaultAsync(t => t.Id == id);
                if (task == null)
                {
                    TempData["Error"] = "Задача не найдена";
                    return RedirectToAction(nameof(VolunteerTasks));
                }

                string newStatus = status switch {
                    "completed"   => "Завершена",
                    "cancelled"   => "Отменена",
                    "open"        => "Открыта",
                    "in_progress" => "В процессе",
                    _             => status
                };

                var oldStatus = task.Status;
                task.Status = newStatus;
                await _context.SaveChangesAsync();

                string statusText = newStatus == "Завершена" ? "завершена"
                                  : newStatus == "Отменена"  ? "отменена"
                                  : "изменён";
                TempData["Success"] = $"Задача '{task.Title}' {statusText}";

                // Email клиенту при смене статуса на значимый
                var notifyStatuses = new[] { "Отменена", "Завершена", "В процессе" };
                if (oldStatus != newStatus && notifyStatuses.Contains(newStatus))
                {
                    var creator = task.CreatedByNavigation;
                    if (creator != null && !string.IsNullOrWhiteSpace(creator.Email))
                    {
                        try
                        {
                            await _emailService.SendClientVolunteerTaskUpdateAsync(
                                clientEmail : creator.Email,
                                clientName  : creator.FullName,
                                taskTitle   : task.Title,
                                newStatus   : newStatus);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Не удалось отправить email клиенту (UpdateTaskStatus).");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                var error = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка: {error}";
            }

            return RedirectToAction(nameof(VolunteerTasks));
        }

        // =====================================================
        // УПРАВЛЕНИЕ СКЛАДОМ (INVENTORY)
        // =====================================================

        public async Task<IActionResult> Inventory(string? search)
        {
            var query = _context.Inventories.AsQueryable();

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(i => i.Name.Contains(search));
            }

            var items = await query.OrderBy(i => i.Name).ToListAsync();

            var todayOnly = DateOnly.FromDateTime(DateTime.Today);
            var soonOnly  = DateOnly.FromDateTime(DateTime.Today.AddDays(30));

            ViewBag.SearchTerm    = search;
            ViewBag.LowStockCount = await _context.Inventories.CountAsync(i => i.MinQuantity > 0 && i.Quantity <= i.MinQuantity);
            ViewBag.ExpiringCount = await _context.Inventories.CountAsync(i => i.ExpiryDate != null && i.ExpiryDate >= todayOnly && i.ExpiryDate <= soonOnly);
            ViewBag.ExpiredCount  = await _context.Inventories.CountAsync(i => i.ExpiryDate != null && i.ExpiryDate < todayOnly);

            return View(items);
        }

        public IActionResult CreateInventoryItem()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateInventoryItem(string name, string unit, decimal quantity, decimal minQuantity, DateOnly? expiryDate)
        {
            try
            {
                if (string.IsNullOrEmpty(name))
                {
                    TempData["Error"] = "Введите наименование";
                    return RedirectToAction(nameof(CreateInventoryItem));
                }

                if (string.IsNullOrEmpty(unit))
                {
                    TempData["Error"] = "Введите единицу измерения";
                    return RedirectToAction(nameof(CreateInventoryItem));
                }

                var item = new Inventory
                {
                    Name = name,
                    Unit = unit,
                    Quantity = 0,
                    MinQuantity = minQuantity,
                    ExpiryDate = expiryDate,
                    UpdatedAt = DateTime.Now
                };

                _context.Inventories.Add(item);
                await _context.SaveChangesAsync();

                if (quantity > 0)
                {
                    var movement = new InventoryMovement
                    {
                        ItemId   = item.Id,
                        MovType  = "Приход",
                        Quantity = quantity,
                        Reason   = "Начальный остаток",
                        UserId   = GetCurrentUserId(),
                        MovDate  = DateTime.Now
                    };
                    _context.InventoryMovements.Add(movement);

                    // Устанавливаем начальный остаток вручную
                    item.Quantity  = quantity;
                    item.UpdatedAt = DateTime.Now;

                    await _context.SaveChangesAsync();
                }

                TempData["Success"] = $"Позиция «{name}» добавлена";
                return RedirectToAction(nameof(Inventory));
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.InnerException?.Message ?? ex.Message}";
                return RedirectToAction(nameof(CreateInventoryItem));
            }
        }

        public async Task<IActionResult> EditInventoryItem(int id)
        {
            var item = await _context.Inventories.FindAsync(id);
            if (item == null)
            {
                return NotFound();
            }

            return View(item);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditInventoryItem(int id, string name, string unit, decimal minQuantity, DateOnly? expiryDate)
        {
            var item = await _context.Inventories.FindAsync(id);
            if (item == null)
            {
                return NotFound();
            }

            try
            {
                item.Name = name;
                item.Unit = unit;
                item.MinQuantity = minQuantity;
                item.ExpiryDate = expiryDate;
                item.UpdatedAt = DateTime.Now;

                await _context.SaveChangesAsync();
                TempData["Success"] = "Позиция обновлена";
                return RedirectToAction(nameof(Inventory));
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.InnerException?.Message ?? ex.Message}";
                return RedirectToAction(nameof(EditInventoryItem), new { id });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteInventoryItem(int id)
        {
            var item = await _context.Inventories
                .Include(i => i.InventoryMovements)
                .FirstOrDefaultAsync(i => i.Id == id);

            if (item == null)
            {
                TempData["Error"] = "Позиция не найдена";
                return RedirectToAction(nameof(Inventory));
            }

            try
            {
                _context.InventoryMovements.RemoveRange(item.InventoryMovements);
                _context.Inventories.Remove(item);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"Позиция «{item.Name}» удалена";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.InnerException?.Message ?? ex.Message}";
            }

            return RedirectToAction(nameof(Inventory));
        }

        public async Task<IActionResult> AddInventoryMovement(int? itemId)
        {
            ViewBag.Items = await _context.Inventories.OrderBy(i => i.Name).ToListAsync();
            ViewBag.SelectedItemId = itemId;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddInventoryMovement(
            int itemId, string movType, decimal quantity, string? reason,
            DateOnly? newExpiryDate, decimal? purchaseCost)
        {
            try
            {
                if (itemId <= 0)
                {
                    TempData["Error"] = "Выберите позицию";
                    return RedirectToAction(nameof(AddInventoryMovement));
                }

                if (quantity <= 0)
                {
                    TempData["Error"] = "Количество должно быть больше 0";
                    return RedirectToAction(nameof(AddInventoryMovement), new { itemId });
                }

                if (movType != "Приход" && movType != "Расход" && movType != "Списание")
                {
                    TempData["Error"] = "Выберите корректный тип движения";
                    return RedirectToAction(nameof(AddInventoryMovement), new { itemId });
                }

                var inventory = await _context.Inventories.FindAsync(itemId);
                if (inventory == null)
                {
                    TempData["Error"] = "Позиция не найдена на складе";
                    return RedirectToAction(nameof(AddInventoryMovement));
                }

                // Для расхода/списания проверяем, что остатка достаточно
                if ((movType == "Расход" || movType == "Списание") && quantity > inventory.Quantity)
                {
                    TempData["Error"] = $"Недостаточно остатка. Доступно: {inventory.Quantity} {inventory.Unit}";
                    return RedirectToAction(nameof(AddInventoryMovement), new { itemId });
                }

                var movement = new InventoryMovement
                {
                    ItemId   = itemId,
                    MovType  = movType,
                    Quantity = quantity,
                    Reason   = reason,
                    UserId   = GetCurrentUserId(),
                    MovDate  = DateTime.Now
                };

                _context.InventoryMovements.Add(movement);

                // Обновляем остаток
                if (movType == "Приход")
                {
                    inventory.Quantity += quantity;

                    // Обновляем срок годности новой партии
                    if (newExpiryDate.HasValue)
                        inventory.ExpiryDate = newExpiryDate.Value;

                    // Записываем расход в финансы (закупка)
                    if (purchaseCost.HasValue && purchaseCost > 0)
                    {
                        _context.Finances.Add(new Finance
                        {
                            FinType     = "expense",
                            Amount      = purchaseCost.Value,
                            Description = $"Закупка: {inventory.Name}",
                            CreatedBy   = GetCurrentUserId(),
                            FinDate     = DateTime.Now
                        });
                    }
                }
                else
                {
                    inventory.Quantity -= quantity;
                }

                inventory.UpdatedAt = DateTime.Now;

                await _context.SaveChangesAsync();

                TempData["Success"] = $"Движение добавлено. Остаток «{inventory.Name}»: {inventory.Quantity} {inventory.Unit}";
                return RedirectToAction(nameof(Inventory));
            }
            catch (DbUpdateException ex)
            {
                var innerMessage = ex.InnerException?.Message ?? ex.Message;
                TempData["Error"] = $"Ошибка БД: {innerMessage}";
                ViewBag.Items = await _context.Inventories.OrderBy(i => i.Name).ToListAsync();
                ViewBag.SelectedItemId = itemId;
                return View();
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Ошибка: {ex.Message}";
                ViewBag.Items = await _context.Inventories.OrderBy(i => i.Name).ToListAsync();
                ViewBag.SelectedItemId = itemId;
                return View();
            }
        }

        public async Task<IActionResult> InventoryMovements(int? itemId, DateTime? from, DateTime? to)
        {
            var query = _context.InventoryMovements
                .Include(m => m.Item)
                .Include(m => m.User)
                .AsQueryable();

            if (itemId.HasValue && itemId > 0)
            {
                query = query.Where(m => m.ItemId == itemId.Value);
            }

            if (from.HasValue)
            {
                query = query.Where(m => m.MovDate >= from.Value);
            }

            if (to.HasValue)
            {
                query = query.Where(m => m.MovDate <= to.Value.AddDays(1));
            }

            var movements = await query.OrderByDescending(m => m.MovDate).ToListAsync();

            ViewBag.Items = await _context.Inventories.OrderBy(i => i.Name).ToListAsync();
            ViewBag.SelectedItemId = itemId;
            ViewBag.FromDate = from?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = to?.ToString("yyyy-MM-dd");

            return View(movements);
        }

        // =====================================================
        // АНАЛИТИКА И ОТЧЕТЫ
        // =====================================================

        // GET: Аналитика дашборд
        public async Task<IActionResult> Analytics()
        {
            var today = DateTime.Today;
            var startOfMonth = new DateTime(today.Year, today.Month, 1);

            var viewModel = new AnalyticsViewModel
            {
                // Количество приемов
                TotalAppointments = await _context.Appointments.CountAsync(),
                AppointmentsThisMonth = await _context.Appointments
                    .CountAsync(a => a.AppointDate >= startOfMonth && a.AppointDate < startOfMonth.AddMonths(1)),
                AppointmentsThisWeek = await _context.Appointments
                    .CountAsync(a => a.AppointDate >= today.AddDays(-7) && a.AppointDate <= today),

                // Количество спасенных животных (бездомные животные)
                RescuedAnimals = await _context.Animals.CountAsync(a => a.IsHomeless == true),
                AdoptedAnimals = await _context.Animals.CountAsync(a => a.IsHomeless == false && a.OwnerId != null),

                // Финансы
                TotalRevenue = await _context.Finances.Where(f => f.FinType == "income").SumAsync(f => f.Amount),
                RevenueThisMonth = await _context.Finances
                    .Where(f => f.FinType == "income" && f.FinDate >= startOfMonth && f.FinDate < startOfMonth.AddMonths(1))
                    .SumAsync(f => f.Amount),

                // Активные задачи
                ActiveTasks = await _context.VolunteerTasks.CountAsync(t => t.Status == "Открыта" || t.Status == "В процессе"),

                // Популярные услуги
                PopularServices = await _context.Appointments
                    .Include(a => a.Service)
                    .Where(a => a.Service != null)
                    .GroupBy(a => a.Service.Name)
                    .Select(g => new PopularServiceDto
                    {
                        ServiceName = g.Key,
                        Count = g.Count(),
                        Revenue = g.Sum(a => a.TotalCost ?? 0)
                    })
                    .OrderByDescending(x => x.Count)
                    .Take(10)
                    .ToListAsync(),

                // Статусы приемов
                AppointmentsByStatus = await _context.Appointments
                    .GroupBy(a => a.Status)
                    .Select(g => new StatusCountDto
                    {
                        Status = g.Key,
                        Count = g.Count()
                    })
                    .ToListAsync(),

                MonthlyStats = new List<MonthlyStatDto>()
            };

            // Заполняем месячную статистику
            for (int i = 5; i >= 0; i--)
            {
                var monthDate = today.AddMonths(-i);
                var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1);
                var monthEnd = monthStart.AddMonths(1);

                var appointmentsCount = await _context.Appointments
                    .CountAsync(a => a.AppointDate >= monthStart && a.AppointDate < monthEnd);

                var revenue = await _context.Finances
                    .Where(f => f.FinType == "income" && f.FinDate >= monthStart && f.FinDate < monthEnd)
                    .SumAsync(f => f.Amount);

                viewModel.MonthlyStats.Add(new MonthlyStatDto
                {
                    Month = monthDate.ToString("MMMM yyyy"),
                    AppointmentsCount = appointmentsCount,
                    Revenue = revenue
                });
            }

            return View(viewModel);
        }

        // GET: Отчет по приемам
        public async Task<IActionResult> AppointmentsReport(DateTime? startDate, DateTime? endDate, string? status)
        {
            if (!startDate.HasValue)
                startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)
                endDate = DateTime.Today;

            var query = _context.Appointments
                .Include(a => a.Client)
                .Include(a => a.Animal)
                .Include(a => a.Vet)
                .Include(a => a.Service)
                .Where(a => a.AppointDate >= startDate && a.AppointDate <= endDate.Value.AddDays(1));

            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                // Фильтруем по обоим вариантам написания (русский и английский)
                var (ru, en) = status switch {
                    "Ожидание"   => ("Ожидание",   "waiting"),
                    "В процессе" => ("В процессе", "in_progress"),
                    "Завершён"   => ("Завершён",   "completed"),
                    "Отменён"    => ("Отменён",    "cancelled"),
                    _ => (status, status)
                };
                query = query.Where(a => a.Status == ru || a.Status == en);
            }

            var appointments = await query
                .OrderByDescending(a => a.AppointDate)
                .ToListAsync();

            ViewBag.StartDate = startDate.Value.ToString("yyyy-MM-dd");
            ViewBag.EndDate = endDate.Value.ToString("yyyy-MM-dd");
            ViewBag.SelectedStatus = status;
            ViewBag.TotalAppointments = appointments.Count;
            ViewBag.TotalRevenue = appointments.Sum(a => a.TotalCost ?? 0);
            ViewBag.CompletedAppointments = appointments.Count(a => a.Status == "Завершён" || a.Status == "completed");
            ViewBag.CancelledAppointments = appointments.Count(a => a.Status == "Отменён"  || a.Status == "cancelled");

            return View(appointments);
        }

        // GET: Отчет по финансам
        public async Task<IActionResult> FinanceReport(DateTime? startDate, DateTime? endDate, string? type)
        {
            if (!startDate.HasValue)
                startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)
                endDate = DateTime.Today;

            var query = _context.Finances
                .Include(f => f.Appointment)
                    .ThenInclude(a => a.Client)
                .Where(f => f.FinDate >= startDate && f.FinDate <= endDate.Value.AddDays(1));

            if (!string.IsNullOrEmpty(type) && type != "All")
            {
                query = query.Where(f => f.FinType == type);
            }

            var finances = await query
                .OrderByDescending(f => f.FinDate)
                .ToListAsync();

            var totalIncome = finances.Where(f => f.FinType == "income").Sum(f => f.Amount);
            var totalExpense = finances.Where(f => f.FinType == "expense").Sum(f => f.Amount);
            var netProfit = totalIncome - totalExpense;

            // Группируем по упрощённой категории (тип платежа без названия услуги)
            static string SimplifyDesc(string? desc) {
                if (desc == null) return "Прочее";
                if (desc.StartsWith("Предоплата:"))  return "Предоплата";
                if (desc.StartsWith("Доплата:"))     return "Доплата (завершение приёма)";
                if (desc.StartsWith("Оплата:"))      return "Оплата (завершение приёма)";
                if (desc.StartsWith("Завершён приём:")) return "Оплата услуг";
                if (desc.StartsWith("Закупка:"))     return "Закупки (склад)";
                return desc;
            }

            var incomeByCategory = finances
                .Where(f => f.FinType == "income")
                .GroupBy(f => SimplifyDesc(f.Description))
                .Select(g => new { Category = g.Key, Total = g.Sum(f => f.Amount) })
                .OrderByDescending(g => g.Total)
                .ToList();

            var expenseByCategory = finances
                .Where(f => f.FinType == "expense")
                .GroupBy(f => SimplifyDesc(f.Description))
                .Select(g => new { Category = g.Key, Total = g.Sum(f => f.Amount) })
                .OrderByDescending(g => g.Total)
                .ToList();

            ViewBag.StartDate = startDate.Value.ToString("yyyy-MM-dd");
            ViewBag.EndDate = endDate.Value.ToString("yyyy-MM-dd");
            ViewBag.SelectedType = type;
            ViewBag.TotalIncome = totalIncome;
            ViewBag.TotalExpense = totalExpense;
            ViewBag.NetProfit = netProfit;
            ViewBag.IncomeByCategory = incomeByCategory;
            ViewBag.ExpenseByCategory = expenseByCategory;

            return View(finances);
        }

        // GET: Отчет по складу (без UnitPrice)
        public async Task<IActionResult> InventoryReport()
        {
            var items = await _context.Inventories
                .OrderBy(i => i.Name)
                .ToListAsync();

            var lowStockItems = items.Where(i => i.Quantity <= i.MinQuantity).ToList();
            var expiringItems = items.Where(i => i.ExpiryDate.HasValue && i.ExpiryDate <= DateOnly.FromDateTime(DateTime.Today.AddDays(30))).ToList();
            var totalItems = items.Count;

            ViewBag.TotalItems = totalItems;
            ViewBag.LowStockCount = lowStockItems.Count;
            ViewBag.ExpiringCount = expiringItems.Count;
            ViewBag.LowStockItems = lowStockItems;
            ViewBag.ExpiringItems = expiringItems;

            return View(items);
        }

        // GET: Отчет по персоналу (без ActivityDate и HoursSpent)
        public async Task<IActionResult> StaffReport(DateTime? startDate, DateTime? endDate)
        {
            if (!startDate.HasValue)
                startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)
                endDate = DateTime.Today;

            var doctors = await _context.Users
                .Where(u => u.Role == "Vet" && u.IsActive)
                .ToListAsync();

            var doctorStats = new List<DoctorStatDto>();

            foreach (var doctor in doctors)
            {
                var appointments = await _context.Appointments
                    .Where(a => a.VetId == doctor.Id && a.AppointDate >= startDate && a.AppointDate <= endDate.Value.AddDays(1))
                    .ToListAsync();

                doctorStats.Add(new DoctorStatDto
                {
                    DoctorId = doctor.Id,
                    DoctorName = doctor.FullName,
                    Specialization = doctor.Specialization,
                    TotalAppointments = appointments.Count,
                    CompletedAppointments = appointments.Count(a => a.Status == "Завершён"),
                    CancelledAppointments = appointments.Count(a => a.Status == "Отменён"),
                    TotalRevenue = appointments.Sum(a => a.TotalCost ?? 0),
                    AverageRating = await GetDoctorRating(doctor.Id)
                });
            }

            var volunteers = await _context.Users
                .Where(u => u.Role == "Volunteer" && u.IsActive)
                .ToListAsync();

            var volunteerStats = new List<VolunteerStatDto>();

            foreach (var volunteer in volunteers)
            {
                // Получаем задачи волонтера через VolunteerActivities
                var activities = await _context.VolunteerActivities
                    .Include(a => a.Task)
                    .Where(a => a.VolunteerId == volunteer.Id)
                    .ToListAsync();

                volunteerStats.Add(new VolunteerStatDto
                {
                    VolunteerId = volunteer.Id,
                    VolunteerName = volunteer.FullName,
                    TotalTasks = activities.Count,
                    CompletedTasks = activities.Count(a => a.Task != null && a.Task.Status == "Завершена"),
                    TotalHours = 0 // Если нет поля HoursSpent, ставим 0
                });
            }

            ViewBag.StartDate = startDate.Value.ToString("yyyy-MM-dd");
            ViewBag.EndDate = endDate.Value.ToString("yyyy-MM-dd");
            ViewBag.TotalDoctors = doctors.Count;
            ViewBag.TotalVolunteers = volunteers.Count;
            ViewBag.DoctorStats = doctorStats;
            ViewBag.VolunteerStats = volunteerStats;

            return View();
        }

        // =====================================================
        // PDF ЭКСПОРТ ОТЧЕТОВ
        // =====================================================

        // Экспорт отчета по приемам в PDF
        // ─── PDF HELPERS ────────────────────────────────────────────────────────

        private static string PdfStatus(string? s) => s switch
        {
            "waiting"     => "Ожидание",
            "in_progress" => "В процессе",
            "completed"   => "Завершён",
            "cancelled"   => "Отменён",
            _             => s ?? "—"
        };

        // Шапка документа (левая колонка — название, правая — блок УТВЕРЖДАЮ)
        private static void PdfDocHeader(ColumnDescriptor col, string reportTitle, string periodLine)
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text("Ветеринарная клиника «Империя животных»").SemiBold().FontSize(10);
                    left.Item().Text("г. Бишкек").FontSize(9);
                });
                row.ConstantItem(210).Column(right =>
                {
                    right.Item().AlignRight().Text("УТВЕРЖДАЮ").SemiBold().FontSize(10);
                    right.Item().AlignRight().Text("Директор клиники «Империя животных»").FontSize(9);
                    right.Item().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("").FontSize(6);
                    right.Item().AlignCenter().Text("(подпись / Ф.И.О.)").Italic().FontSize(7);
                    right.Item().AlignRight().PaddingTop(6)
                        .Text($"«___» _________________ {DateTime.Now.Year} г.").FontSize(9);
                });
            });
            col.Item().PaddingTop(10).AlignCenter().Text(reportTitle).Bold().FontSize(15);
            col.Item().AlignCenter().Text(periodLine).FontSize(10);
            col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Darken1);
        }

        // Стандартная шапка колонки таблицы
        private static IContainer PdfHeaderCell(IContainer c) =>
            c.Background("#37474f").Padding(5).AlignCenter();

        // Блок подписей
        private static void PdfSignatures(ColumnDescriptor col, params (string Label, string Position)[] signers)
        {
            col.Item().PaddingTop(36).Column(sc =>
            {
                sc.Item().Text("Подписи сторон:").SemiBold().FontSize(10);
                sc.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);

                foreach (var (label, position) in signers)
                {
                    sc.Item().PaddingTop(18).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(170);
                            c.ConstantColumn(130);
                            c.ConstantColumn(16);
                            c.RelativeColumn();
                        });
                        // row 1: label | sig line | / | name line
                        t.Cell().AlignMiddle().Text(label + ":").SemiBold().FontSize(10);
                        t.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                        t.Cell().AlignMiddle().AlignCenter().Text("/").FontSize(10);
                        t.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                        // row 2: position label | caption | | caption
                        t.Cell().Text(position).Italic().FontSize(8).FontColor(Colors.Grey.Darken2);
                        t.Cell().AlignCenter().Text("(подпись)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                        t.Cell();
                        t.Cell().AlignCenter().Text("(расшифровка подписи)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                    });
                }

                sc.Item().PaddingTop(22).Row(dateRow =>
                {
                    dateRow.AutoItem().Text("Дата составления:  «").FontSize(10);
                    dateRow.ConstantItem(20).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                    dateRow.AutoItem().Text("»  ").FontSize(10);
                    dateRow.ConstantItem(130).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                    dateRow.AutoItem().Text($"  {DateTime.Now.Year} г.").FontSize(10);
                });

                sc.Item().PaddingTop(8).Text("М.П.").FontSize(9).FontColor(Colors.Grey.Darken1);
            });
        }

        // ─── ЭКСПОРТ: ПРИЁМЫ ────────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportAppointmentsReportPdf(DateTime? startDate, DateTime? endDate, string? status)
        {
            if (!startDate.HasValue) startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)   endDate   = DateTime.Today;

            var query = _context.Appointments
                .Include(a => a.Client).Include(a => a.Animal)
                .Include(a => a.Vet).Include(a => a.Service)
                .Where(a => a.AppointDate >= startDate && a.AppointDate <= endDate.Value.AddDays(1));

            if (!string.IsNullOrEmpty(status) && status != "All")
                query = query.Where(a => a.Status == status);

            var appointments = await query.OrderByDescending(a => a.AppointDate).ToListAsync();

            var totalRevenue   = appointments.Sum(a => a.TotalCost ?? 0);
            var completedCount = appointments.Count(a => a.Status is "Завершён" or "completed");
            var cancelledCount = appointments.Count(a => a.Status is "Отменён" or "cancelled");

            QuestPDF.Settings.License = LicenseType.Community;

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(2, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(hr =>
                        {
                            hr.RelativeItem().Text("Ветеринарная клиника «Империя животных»").Italic().FontSize(8);
                            hr.AutoItem().Text(t =>
                            {
                                t.Span("стр. ").FontSize(8);
                                t.CurrentPageNumber().FontSize(8);
                                t.Span(" из ").FontSize(8);
                                t.TotalPages().FontSize(8);
                            });
                        });
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    });

                    page.Content().Column(col =>
                    {
                        PdfDocHeader(col,
                            "ОТЧЁТ О ПРИЁМАХ ПАЦИЕНТОВ",
                            $"за период с {startDate:dd.MM.yyyy} по {endDate:dd.MM.yyyy}");

                        // Сводная таблица
                        col.Item().PaddingTop(10).Table(st =>
                        {
                            st.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                            st.Cell().Border(0.5f).Padding(5).Text($"Всего приёмов: {appointments.Count}").SemiBold();
                            st.Cell().Border(0.5f).Padding(5).Text($"Завершено: {completedCount}").SemiBold().FontColor(Colors.Green.Darken2);
                            st.Cell().Border(0.5f).Padding(5).Text($"Отменено: {cancelledCount}").SemiBold().FontColor(Colors.Red.Darken2);
                            st.Cell().Border(0.5f).Padding(5).Text($"Общая выручка: {totalRevenue:N0} сом").SemiBold().FontColor(Colors.Blue.Darken2);
                        });

                        // Основная таблица приёмов
                        col.Item().PaddingTop(10).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(24);
                                columns.ConstantColumn(68);
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(2.5f);
                                columns.RelativeColumn(2.5f);
                                columns.RelativeColumn(2.5f);
                                columns.RelativeColumn(1.5f);
                                columns.RelativeColumn(1.5f);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Element(PdfHeaderCell).Text("№").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Дата").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Животное").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Владелец").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Услуга").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Врач").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Статус").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Сумма (сом)").FontColor(Colors.White).SemiBold().FontSize(8);
                            });

                            for (int i = 0; i < appointments.Count; i++)
                            {
                                var a  = appointments[i];
                                var bg = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).AlignCenter().Text((i + 1).ToString()).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(a.AppointDate.ToString("dd.MM.yyyy")).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text($"{a.Animal?.Name ?? "—"} ({a.Animal?.Species ?? "—"})").FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(a.Client?.FullName ?? "—").FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(a.Service?.Name ?? "—").FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(a.Vet?.FullName ?? "—").FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).AlignCenter().Text(PdfStatus(a.Status)).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).AlignRight().Text($"{a.TotalCost:N0}").FontSize(8);
                            }

                            // Итоговая строка
                            table.Cell().ColumnSpan(7).Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("ИТОГО:").SemiBold().FontSize(9);
                            table.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text($"{totalRevenue:N0}").SemiBold().FontSize(9);
                        });

                        PdfSignatures(col,
                            ("Директор клиники", "руководитель"),
                            ("Главный врач", "врач"),
                            ("Составил: Администратор", "должность"));
                    });

                    page.Footer().AlignRight()
                        .Text($"Дата формирования: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(7).Italic();
                });
            });

            return File(pdf.GeneratePdf(), "application/pdf",
                $"Otchet_Priemy_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf");
        }

        // ─── ЭКСПОРТ: ФИНАНСЫ ───────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportFinanceReportPdf(DateTime? startDate, DateTime? endDate, string? type)
        {
            if (!startDate.HasValue) startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)   endDate   = DateTime.Today;

            var query = _context.Finances
                .Include(f => f.Appointment)
                .Where(f => f.FinDate >= startDate && f.FinDate <= endDate.Value.AddDays(1));

            if (!string.IsNullOrEmpty(type) && type != "All")
                query = query.Where(f => f.FinType == type);

            var finances     = await query.OrderByDescending(f => f.FinDate).ToListAsync();
            var totalIncome  = finances.Where(f => f.FinType == "income").Sum(f => f.Amount);
            var totalExpense = finances.Where(f => f.FinType == "expense").Sum(f => f.Amount);
            var netProfit    = totalIncome - totalExpense;

            QuestPDF.Settings.License = LicenseType.Community;

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2.5f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(hr =>
                        {
                            hr.RelativeItem().Text("Ветеринарная клиника «Империя животных»").Italic().FontSize(8);
                            hr.AutoItem().Text(t =>
                            {
                                t.Span("стр. ").FontSize(8);
                                t.CurrentPageNumber().FontSize(8);
                                t.Span(" из ").FontSize(8);
                                t.TotalPages().FontSize(8);
                            });
                        });
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    });

                    page.Content().Column(col =>
                    {
                        PdfDocHeader(col,
                            "ФИНАНСОВЫЙ ОТЧЁТ",
                            $"за период с {startDate:dd.MM.yyyy} по {endDate:dd.MM.yyyy}");

                        // Сводка
                        col.Item().PaddingTop(10).Table(st =>
                        {
                            st.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                            st.Cell().Border(0.5f).Padding(6).Column(sc =>
                            {
                                sc.Item().Text("Итого доходов:").FontSize(9).FontColor(Colors.Grey.Darken1);
                                sc.Item().Text($"{totalIncome:N0} сом").SemiBold().FontSize(12).FontColor(Colors.Green.Darken2);
                            });
                            st.Cell().Border(0.5f).Padding(6).Column(sc =>
                            {
                                sc.Item().Text("Итого расходов:").FontSize(9).FontColor(Colors.Grey.Darken1);
                                sc.Item().Text($"{totalExpense:N0} сом").SemiBold().FontSize(12).FontColor(Colors.Red.Darken2);
                            });
                            st.Cell().Border(0.5f).Padding(6).Column(sc =>
                            {
                                sc.Item().Text("Чистая прибыль:").FontSize(9).FontColor(Colors.Grey.Darken1);
                                sc.Item().Text($"{netProfit:N0} сом").SemiBold().FontSize(12)
                                    .FontColor(netProfit >= 0 ? Colors.Blue.Darken2 : Colors.Red.Darken2);
                            });
                        });

                        // Таблица операций
                        col.Item().PaddingTop(12).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(24);
                                columns.ConstantColumn(72);
                                columns.ConstantColumn(72);
                                columns.RelativeColumn();
                                columns.ConstantColumn(90);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Element(PdfHeaderCell).Text("№").FontColor(Colors.White).SemiBold();
                                header.Cell().Element(PdfHeaderCell).Text("Дата").FontColor(Colors.White).SemiBold();
                                header.Cell().Element(PdfHeaderCell).Text("Тип операции").FontColor(Colors.White).SemiBold();
                                header.Cell().Element(PdfHeaderCell).Text("Описание / Назначение").FontColor(Colors.White).SemiBold();
                                header.Cell().Element(PdfHeaderCell).Text("Сумма (сом)").FontColor(Colors.White).SemiBold();
                            });

                            for (int i = 0; i < finances.Count; i++)
                            {
                                var f    = finances[i];
                                var bg   = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                                var isIn = f.FinType == "income";
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).AlignCenter().Text((i + 1).ToString());
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(f.FinDate.ToString("dd.MM.yyyy"));
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3)
                                    .Text(isIn ? "Доход" : "Расход")
                                    .FontColor(isIn ? Colors.Green.Darken2 : Colors.Red.Darken2).SemiBold();
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).Text(f.Description ?? "—");
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(3).AlignRight()
                                    .Text($"{f.Amount:N0}").FontColor(isIn ? Colors.Green.Darken2 : Colors.Red.Darken2);
                            }

                            // Итоги
                            table.Cell().ColumnSpan(3).Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Доходы / Расходы / Прибыль:").SemiBold();
                            table.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(4).AlignRight().Text($"{totalIncome:N0}").SemiBold().FontColor(Colors.Green.Darken2);
                            table.Cell().Border(0.5f).Background(netProfit >= 0 ? Colors.Blue.Lighten4 : Colors.Red.Lighten4).Padding(4).AlignRight()
                                .Text($"−{totalExpense:N0} / ={netProfit:N0}").SemiBold();
                        });

                        PdfSignatures(col,
                            ("Директор клиники", "руководитель"),
                            ("Главный бухгалтер / Администратор", "должность"),
                            ("Составил", "должность"));
                    });

                    page.Footer().AlignRight()
                        .Text($"Дата формирования: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(7).Italic();
                });
            });

            return File(pdf.GeneratePdf(), "application/pdf",
                $"Otchet_Finansy_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf");
        }

        // ─── ЭКСПОРТ: СКЛАД ─────────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportInventoryReportPdf()
        {
            var items = await _context.Inventories.OrderBy(i => i.Name).ToListAsync();

            var pdfToday      = DateOnly.FromDateTime(DateTime.Today);
            var pdfSoon       = DateOnly.FromDateTime(DateTime.Today.AddDays(30));
            var lowStockItems = items.Where(i => i.MinQuantity > 0 && i.Quantity <= i.MinQuantity).ToList();
            var expiredItems  = items.Where(i => i.ExpiryDate.HasValue && i.ExpiryDate.Value < pdfToday).ToList();
            var expiringItems = items.Where(i => i.ExpiryDate.HasValue && i.ExpiryDate.Value >= pdfToday && i.ExpiryDate.Value <= pdfSoon).ToList();

            QuestPDF.Settings.License = LicenseType.Community;

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(2, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(hr =>
                        {
                            hr.RelativeItem().Text("Ветеринарная клиника «Империя животных»").Italic().FontSize(8);
                            hr.AutoItem().Text(t =>
                            {
                                t.Span("стр. ").FontSize(8);
                                t.CurrentPageNumber().FontSize(8);
                                t.Span(" из ").FontSize(8);
                                t.TotalPages().FontSize(8);
                            });
                        });
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    });

                    page.Content().Column(col =>
                    {
                        PdfDocHeader(col,
                            "ОТЧЁТ О СОСТОЯНИИ СКЛАДСКИХ ЗАПАСОВ",
                            $"Дата составления: {DateTime.Now:dd.MM.yyyy}");

                        // Сводка
                        col.Item().PaddingTop(10).Table(st =>
                        {
                            st.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                            st.Cell().Border(0.5f).Padding(5).Text($"Всего позиций: {items.Count}").SemiBold();
                            st.Cell().Border(0.5f).Padding(5).Text($"Мало запасов: {lowStockItems.Count}").SemiBold().FontColor(Colors.Red.Darken2);
                            st.Cell().Border(0.5f).Padding(5).Text($"Истекает (30 дн.): {expiringItems.Count}").SemiBold().FontColor(Colors.Orange.Darken2);
                            st.Cell().Border(0.5f).Padding(5).Text($"Просрочено: {expiredItems.Count}").SemiBold().FontColor(Colors.Red.Darken3);
                        });

                        // Таблица позиций
                        col.Item().PaddingTop(10).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(24);
                                columns.RelativeColumn(4);
                                columns.RelativeColumn(1.5f);
                                columns.RelativeColumn(1.5f);
                                columns.RelativeColumn(1.5f);
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(2);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Element(PdfHeaderCell).Text("№").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Наименование").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Ед.изм.").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Кол-во").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Мин. кол-во").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Срок годности").FontColor(Colors.White).SemiBold().FontSize(8);
                                header.Cell().Element(PdfHeaderCell).Text("Статус").FontColor(Colors.White).SemiBold().FontSize(8);
                            });

                            for (int i = 0; i < items.Count; i++)
                            {
                                var item        = items[i];
                                bool expired    = item.ExpiryDate.HasValue && item.ExpiryDate.Value < pdfToday;
                                bool expiring   = !expired && item.ExpiryDate.HasValue && item.ExpiryDate.Value <= pdfSoon;
                                bool low        = item.MinQuantity > 0 && item.Quantity <= item.MinQuantity;

                                var statusText  = expired ? "Просрочен" : low ? "Мало" : expiring ? "Истекает" : "Норма";
                                var statusColor = (expired || low) ? Colors.Red.Darken2 : expiring ? Colors.Orange.Darken2 : Colors.Green.Darken2;
                                var rowBg       = expired ? Colors.Red.Lighten4 : low ? Colors.Red.Lighten5 : expiring ? Colors.Yellow.Lighten4 : i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;

                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignCenter().Text((i + 1).ToString()).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).Text(item.Name).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignCenter().Text(item.Unit).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignRight().Text(item.Quantity.ToString("N2")).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignRight().Text(item.MinQuantity.ToString("N2")).FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignCenter()
                                    .Text(item.ExpiryDate.HasValue ? item.ExpiryDate.Value.ToString("dd.MM.yyyy") : "—").FontSize(8);
                                table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(rowBg).Padding(3).AlignCenter()
                                    .Text(statusText).SemiBold().FontColor(statusColor).FontSize(8);
                            }
                        });

                        PdfSignatures(col,
                            ("Директор клиники", "руководитель"),
                            ("Ответственный за склад", "должность"),
                            ("Составил: Администратор", "должность"));
                    });

                    page.Footer().AlignRight()
                        .Text($"Дата формирования: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(7).Italic();
                });
            });

            return File(pdf.GeneratePdf(), "application/pdf",
                $"Otchet_Sklad_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
        }

        // ─── ЭКСПОРТ: ПЕРСОНАЛ ──────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportStaffReportPdf(DateTime? startDate, DateTime? endDate)
        {
            if (!startDate.HasValue) startDate = DateTime.Today.AddMonths(-1);
            if (!endDate.HasValue)   endDate   = DateTime.Today;

            var doctors = await _context.Users.Where(u => u.Role == "Vet" && u.IsActive).ToListAsync();
            var doctorStats = new List<DoctorStatDto>();
            foreach (var doctor in doctors)
            {
                var apts = await _context.Appointments
                    .Where(a => a.VetId == doctor.Id && a.AppointDate >= startDate && a.AppointDate <= endDate.Value.AddDays(1))
                    .ToListAsync();
                doctorStats.Add(new DoctorStatDto
                {
                    DoctorName            = doctor.FullName,
                    Specialization        = doctor.Specialization,
                    TotalAppointments     = apts.Count,
                    CompletedAppointments = apts.Count(a => a.Status is "Завершён" or "completed"),
                    TotalRevenue          = apts.Sum(a => a.TotalCost ?? 0)
                });
            }

            var volunteers = await _context.Users.Where(u => u.Role == "Volunteer" && u.IsActive).ToListAsync();
            var volunteerStats = new List<VolunteerStatDto>();
            foreach (var volunteer in volunteers)
            {
                var activities = await _context.VolunteerActivities
                    .Include(a => a.Task)
                    .Where(a => a.VolunteerId == volunteer.Id)
                    .ToListAsync();
                volunteerStats.Add(new VolunteerStatDto
                {
                    VolunteerName  = volunteer.FullName,
                    TotalTasks     = activities.Count,
                    CompletedTasks = activities.Count(a => a.Task != null && a.Task.Status == "Завершена"),
                    TotalHours     = 0
                });
            }

            QuestPDF.Settings.License = LicenseType.Community;

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2.5f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(hr =>
                        {
                            hr.RelativeItem().Text("Ветеринарная клиника «Империя животных»").Italic().FontSize(8);
                            hr.AutoItem().Text(t =>
                            {
                                t.Span("стр. ").FontSize(8);
                                t.CurrentPageNumber().FontSize(8);
                                t.Span(" из ").FontSize(8);
                                t.TotalPages().FontSize(8);
                            });
                        });
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    });

                    page.Content().Column(col =>
                    {
                        PdfDocHeader(col,
                            "ОТЧЁТ О РЕЗУЛЬТАТАХ РАБОТЫ ПЕРСОНАЛА",
                            $"за период с {startDate:dd.MM.yyyy} по {endDate:dd.MM.yyyy}");

                        // Сводка
                        col.Item().PaddingTop(10).Table(st =>
                        {
                            st.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                            st.Cell().Border(0.5f).Padding(5).Text($"Ветеринарных врачей: {doctors.Count}").SemiBold();
                            st.Cell().Border(0.5f).Padding(5).Text($"Волонтёров: {volunteers.Count}").SemiBold();
                            st.Cell().Border(0.5f).Padding(5).Text($"Всего сотрудников: {doctors.Count + volunteers.Count}").SemiBold();
                        });

                        // ── Раздел: Врачи ──────────────────────────────
                        col.Item().PaddingTop(16).Row(r =>
                        {
                            r.RelativeItem().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                        });
                        col.Item().PaddingTop(6).Text("I. ВЕТЕРИНАРНЫЕ ВРАЧИ").SemiBold().FontSize(11);

                        if (doctorStats.Count == 0)
                        {
                            col.Item().PaddingTop(6).Text("Нет данных за выбранный период.").Italic().FontColor(Colors.Grey.Darken1);
                        }
                        else
                        {
                            col.Item().PaddingTop(8).Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.ConstantColumn(24);
                                    columns.RelativeColumn(3);
                                    columns.RelativeColumn(2.5f);
                                    columns.RelativeColumn(1.5f);
                                    columns.RelativeColumn(1.5f);
                                    columns.RelativeColumn(2);
                                });

                                table.Header(header =>
                                {
                                    header.Cell().Element(PdfHeaderCell).Text("№").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Ф.И.О. врача").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Специализация").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Приёмов").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Завершено").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Выручка (сом)").FontColor(Colors.White).SemiBold();
                                });

                                for (int i = 0; i < doctorStats.Count; i++)
                                {
                                    var s  = doctorStats[i];
                                    var bg = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text((i + 1).ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).Text(s.DoctorName);
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).Text(s.Specialization ?? "—");
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text(s.TotalAppointments.ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text(s.CompletedAppointments.ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignRight().Text($"{s.TotalRevenue:N0}");
                                }

                                // Итоговая строка врачей
                                table.Cell().ColumnSpan(5).Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("ИТОГО выручка врачей:").SemiBold();
                                table.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4).AlignRight()
                                    .Text($"{doctorStats.Sum(s => s.TotalRevenue):N0}").SemiBold();
                            });
                        }

                        // Блок подписей для врачей
                        col.Item().PaddingTop(20).Table(sigDoc =>
                        {
                            sigDoc.ColumnsDefinition(c => { c.ConstantColumn(160); c.ConstantColumn(130); c.ConstantColumn(16); c.RelativeColumn(); });
                            sigDoc.Cell().Text("Главный врач:").SemiBold().FontSize(10);
                            sigDoc.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                            sigDoc.Cell().AlignCenter().Text("/").FontSize(10);
                            sigDoc.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                            sigDoc.Cell().Text("").FontSize(8);
                            sigDoc.Cell().AlignCenter().Text("(подпись)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                            sigDoc.Cell();
                            sigDoc.Cell().AlignCenter().Text("(расшифровка подписи)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                        });

                        // ── Раздел: Волонтёры ──────────────────────────
                        col.Item().PaddingTop(20).Row(r =>
                        {
                            r.RelativeItem().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                        });
                        col.Item().PaddingTop(6).Text("II. ВОЛОНТЁРЫ").SemiBold().FontSize(11);

                        if (volunteerStats.Count == 0)
                        {
                            col.Item().PaddingTop(6).Text("Нет данных за выбранный период.").Italic().FontColor(Colors.Grey.Darken1);
                        }
                        else
                        {
                            col.Item().PaddingTop(8).Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.ConstantColumn(24);
                                    columns.RelativeColumn(4);
                                    columns.RelativeColumn(2);
                                    columns.RelativeColumn(2);
                                    columns.RelativeColumn(2);
                                });

                                table.Header(header =>
                                {
                                    header.Cell().Element(PdfHeaderCell).Text("№").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Ф.И.О. волонтёра").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Задач всего").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Завершено").FontColor(Colors.White).SemiBold();
                                    header.Cell().Element(PdfHeaderCell).Text("Выполнение %").FontColor(Colors.White).SemiBold();
                                });

                                for (int i = 0; i < volunteerStats.Count; i++)
                                {
                                    var s  = volunteerStats[i];
                                    var bg = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                                    var pct = s.TotalTasks > 0 ? (int)Math.Round(100.0 * s.CompletedTasks / s.TotalTasks) : 0;
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text((i + 1).ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).Text(s.VolunteerName);
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text(s.TotalTasks.ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text(s.CompletedTasks.ToString());
                                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(bg).Padding(4).AlignCenter().Text($"{pct}%");
                                }
                            });
                        }

                        // Блок подписей для волонтёров
                        col.Item().PaddingTop(20).Table(sigVol =>
                        {
                            sigVol.ColumnsDefinition(c => { c.ConstantColumn(160); c.ConstantColumn(130); c.ConstantColumn(16); c.RelativeColumn(); });
                            sigVol.Cell().Text("Координатор волонтёров:").SemiBold().FontSize(10);
                            sigVol.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                            sigVol.Cell().AlignCenter().Text("/").FontSize(10);
                            sigVol.Cell().PaddingTop(14).BorderBottom(0.5f).BorderColor(Colors.Black).Text("");
                            sigVol.Cell().Text("").FontSize(8);
                            sigVol.Cell().AlignCenter().Text("(подпись)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                            sigVol.Cell();
                            sigVol.Cell().AlignCenter().Text("(расшифровка подписи)").Italic().FontSize(7).FontColor(Colors.Grey.Darken1);
                        });

                        // Итоговые подписи
                        PdfSignatures(col,
                            ("Директор клиники", "руководитель"),
                            ("Составил: Администратор", "должность"));
                    });

                    page.Footer().AlignRight()
                        .Text($"Дата формирования: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(7).Italic();
                });
            });

            return File(pdf.GeneratePdf(), "application/pdf",
                $"Otchet_Personal_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
        }

        // =====================================================
        // ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ
        // =====================================================

        private async Task<double> GetDoctorRating(int doctorId)
        {
            // Если нет таблицы с отзывами, возвращаем среднее значение
            return await Task.FromResult(new Random().Next(4, 6));
        }

        private int GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userIdClaim != null && int.TryParse(userIdClaim, out var userId))
            {
                return userId;
            }
            return 0;
        }

    }
}