using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using System.Text.RegularExpressions;
using VetClinicWeb.Data;
using VetClinicWeb.Models;
using VetClinicWeb.Services;

namespace VetClinicWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EmailService _emailService;
        private readonly IMemoryCache _cache;

        // Константы для блокировки
        private const int MAX_FAILED_ATTEMPTS = 5;
        private const int LOCKOUT_DURATION_HOURS = 24;
        private const int ATTEMPTS_WINDOW_MINUTES = 15;

        public AccountController(ApplicationDbContext context, EmailService emailService, IMemoryCache cache)
        {
            _context = context;
            _emailService = emailService;
            _cache = cache;
        }

        // =====================================================
        // ВХОД
        // =====================================================

        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Login(string email, string password, bool rememberMe = false)
        {
            // Валидация входных данных
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ViewBag.Error = "Введите email и пароль";
                return View();
            }

            // Поиск пользователя по email
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);

            if (user == null)
            {
                ViewBag.Error = "Неверный email или пароль";
                return View();
            }

            // Проверка блокировки пользователя
            bool isLocked = await IsUserLocked(user.Id);
            if (isLocked)
            {
                var lockInfo = await GetUserLockInfo(user.Id);
                ViewBag.Error = $"Аккаунт заблокирован. Попробуйте через {lockInfo.RemainingHours} ч. {lockInfo.RemainingMinutes} мин.";
                return View();
            }

            // Проверка активности пользователя
            if (!user.IsActive)
            {
                ViewBag.Error = "Ваш аккаунт заблокирован администратором. Обратитесь к администратору.";
                return View();
            }

            // Получаем количество неудачных попыток за последние минуты
            var recentFailedAttempts = await GetRecentFailedAttempts(user.Id);
            ViewBag.RemainingAttempts = MAX_FAILED_ATTEMPTS - recentFailedAttempts;

            // ПРОВЕРКА ПАРОЛЯ - прямое сравнение (без хеширования)
            if (password != user.PasswordHash)
            {
                // Записываем неудачную попытку
                await LogLoginAttempt(user.Id, false, GetClientIP(), Request.Headers["User-Agent"].ToString());

                var failedAttempts = await GetRecentFailedAttempts(user.Id);
                var remainingAttempts = MAX_FAILED_ATTEMPTS - failedAttempts;

                if (remainingAttempts <= 0)
                {
                    await LockUserAccount(user.Id, $"Превышено количество попыток входа ({MAX_FAILED_ATTEMPTS})");
                    ViewBag.Error = $"Аккаунт заблокирован на {LOCKOUT_DURATION_HOURS} часов.";
                }
                else
                {
                    ViewBag.Error = $"Неверный пароль. Осталось попыток: {remainingAttempts}";
                    ViewBag.RemainingAttempts = remainingAttempts;
                }
                return View();
            }

            // Успешная авторизация
            await LogLoginAttempt(user.Id, true, GetClientIP(), Request.Headers["User-Agent"].ToString());
            await UnlockUserAccount(user.Id);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("UserId", user.Id.ToString())
            };

            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
            };

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(claimsIdentity), authProperties);

            // Перенаправление в зависимости от роли
            return user.Role switch
            {
                "Admin"     => RedirectToAction("Dashboard", "Admin"),
                "Vet"       => RedirectToAction("Dashboard", "Vet"),
                "Volunteer" => RedirectToAction("Dashboard", "Volunteer"),
                "Client"    => RedirectToAction("Dashboard", "Client"),
                _           => RedirectToAction("Index", "Home")
            };
        }

        // =====================================================
        // РЕГИСТРАЦИЯ
        // =====================================================

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(User user, string password, string confirmPassword, string role = "Client")
        {
            // Валидация email
            if (await _context.Users.AnyAsync(u => u.Email == user.Email))
            {
                ViewBag.Error = "Пользователь с таким email уже существует";
                return View(user);
            }

            // Проверка ФИО
            if (string.IsNullOrWhiteSpace(user.FullName) || user.FullName.Length < 3)
            {
                ViewBag.Error = "ФИО должно содержать не менее 3 символов";
                return View(user);
            }

            // Валидация пароля
            if (string.IsNullOrEmpty(password) || password.Length < 4)
            {
                ViewBag.Error = "Пароль должен быть не менее 4 символов";
                return View(user);
            }

            // Проверка совпадения паролей
            if (password != confirmPassword)
            {
                ViewBag.Error = "Пароли не совпадают";
                return View(user);
            }

            // Разрешаем только Client и Volunteer при самостоятельной регистрации
            user.PasswordHash = password;
            user.CreatedAt = DateTime.Now;
            user.IsActive = true;
            user.Role = role == "Volunteer" ? "Volunteer" : "Client";

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            ViewBag.Success = "Регистрация прошла успешно! Теперь вы можете войти.";
            return RedirectToAction("Login");
        }

        // =====================================================
        // ВОССТАНОВЛЕНИЕ ПАРОЛЯ
        // =====================================================

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            if (string.IsNullOrEmpty(email))
            {
                TempData["Error"] = "Введите email";
                return View();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user == null)
            {
                // Для безопасности не раскрываем, есть ли такой пользователь
                TempData["Success"] = "Если аккаунт с таким email существует, код восстановления отправлен";
                return RedirectToAction("ResetPassword");
            }

            // Генерируем 6-значный код восстановления
            var resetCode = new Random().Next(100000, 999999).ToString();

            // Сохраняем код в IMemoryCache — TTL 15 минут
            var cacheKey = $"pwd_reset_{email.ToLower()}";
            _cache.Set(cacheKey, resetCode, TimeSpan.FromMinutes(15));

            // Отправляем реальный email
            try
            {
                await _emailService.SendPasswordResetCodeAsync(email, resetCode);
                TempData["Success"] = $"Код восстановления отправлен на адрес {email}";
            }
            catch
            {
                TempData["Error"] = "Не удалось отправить письмо. Проверьте настройки почты в appsettings.json";
                return View();
            }

            return RedirectToAction("ResetPassword");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword()
        {
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword(string email, string code, string newPassword, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
            {
                TempData["Error"] = "Заполните все поля";
                return View();
            }

            // Проверяем код из кэша
            var cacheKey = $"pwd_reset_{email.ToLower()}";
            if (!_cache.TryGetValue(cacheKey, out string? savedCode) || savedCode != code)
            {
                TempData["Error"] = "Неверный или устаревший код. Запросите новый.";
                return View();
            }

            // Проверка нового пароля
            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 4)
            {
                TempData["Error"] = "Пароль должен быть не менее 4 символов";
                return View();
            }

            if (newPassword != confirmPassword)
            {
                TempData["Error"] = "Пароли не совпадают";
                return View();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user == null)
            {
                TempData["Error"] = "Пользователь не найден";
                return View();
            }

            // Обновляем пароль и удаляем использованный код из кэша
            user.PasswordHash = newPassword;
            await _context.SaveChangesAsync();
            _cache.Remove(cacheKey);

            TempData["Success"] = "Пароль успешно изменён. Теперь вы можете войти.";
            return RedirectToAction("Login");
        }

        // =====================================================
        // ЛИЧНЫЙ ПРОФИЛЬ
        // =====================================================

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Profile()
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (TempData["Success"] is string msg) ViewBag.Success = msg;
            if (TempData["Error"] is string err) ViewBag.Error = err;

            return View(user);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(string fullName, string email, string? phone)
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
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

            user.FullName = fullName.Trim();
            user.Email    = email.Trim();
            user.Phone    = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

            await _context.SaveChangesAsync();

            TempData["Success"] = "Данные профиля успешно обновлены!";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (currentPassword != user.PasswordHash)
            {
                TempData["Error"] = "Текущий пароль введён неверно";
                return RedirectToAction("Profile");
            }

            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 4)
            {
                TempData["Error"] = "Новый пароль должен содержать не менее 4 символов";
                return RedirectToAction("Profile");
            }

            if (newPassword != confirmPassword)
            {
                TempData["Error"] = "Пароли не совпадают";
                return RedirectToAction("Profile");
            }

            user.PasswordHash = newPassword;
            await _context.SaveChangesAsync();

            TempData["Success"] = "Пароль успешно изменён!";
            return RedirectToAction("Profile");
        }

        // =====================================================
        // ВЫХОД
        // =====================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }

        public IActionResult AccessDenied()
        {
            return View();
        }

        // =====================================================
        // МЕТОДЫ ДЛЯ РАБОТЫ С БЛОКИРОВКАМИ
        // =====================================================

        private async Task<bool> IsUserLocked(int userId)
        {
            var activeLock = await _context.Set<AccountLock>()
                .FirstOrDefaultAsync(l => l.UserId == userId && l.LockUntil > DateTime.Now);
            return activeLock != null;
        }

        private async Task<(int RemainingHours, int RemainingMinutes)> GetUserLockInfo(int userId)
        {
            var activeLock = await _context.Set<AccountLock>()
                .FirstOrDefaultAsync(l => l.UserId == userId && l.LockUntil > DateTime.Now);

            if (activeLock != null)
            {
                var remaining = activeLock.LockUntil - DateTime.Now;
                return ((int)remaining.TotalHours, remaining.Minutes);
            }
            return (0, 0);
        }

        private async Task<int> GetRecentFailedAttempts(int userId)
        {
            var cutoffTime = DateTime.Now.AddMinutes(-ATTEMPTS_WINDOW_MINUTES);
            return await _context.Set<LoginAttempt>()
                .CountAsync(a => a.UserId == userId && a.AttemptTime > cutoffTime && !a.IsSuccessful);
        }

        private async Task LogLoginAttempt(int userId, bool isSuccessful, string ipAddress, string userAgent)
        {
            var attempt = new LoginAttempt
            {
                UserId = userId,
                AttemptTime = DateTime.Now,
                IsSuccessful = isSuccessful,
                IPAddress = ipAddress,
                UserAgent = userAgent?.Length > 500 ? userAgent.Substring(0, 500) : userAgent
            };
            _context.Set<LoginAttempt>().Add(attempt);
            await _context.SaveChangesAsync();
        }

        private async Task LockUserAccount(int userId, string reason)
        {
            var oldLocks = await _context.Set<AccountLock>()
                .Where(l => l.UserId == userId)
                .ToListAsync();
            _context.Set<AccountLock>().RemoveRange(oldLocks);

            var lockRecord = new AccountLock
            {
                UserId = userId,
                LockUntil = DateTime.Now.AddHours(LOCKOUT_DURATION_HOURS),
                Reason = reason,
                CreatedAt = DateTime.Now
            };
            _context.Set<AccountLock>().Add(lockRecord);
            await _context.SaveChangesAsync();
        }

        private async Task UnlockUserAccount(int userId)
        {
            var activeLocks = await _context.Set<AccountLock>()
                .Where(l => l.UserId == userId)
                .ToListAsync();
            _context.Set<AccountLock>().RemoveRange(activeLocks);
            await _context.SaveChangesAsync();
        }

        private string GetClientIP()
        {
            var ip = Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (string.IsNullOrEmpty(ip))
            {
                ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            }
            return ip ?? "Unknown";
        }

        // =====================================================
        // МЕТОДЫ ДЛЯ АДМИНИСТРАТОРА (блокировки и история)
        // =====================================================

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> LockedUsers()
        {
            var lockedUsers = await _context.Set<AccountLock>()
                .Include(l => l.User)
                .Where(l => l.LockUntil > DateTime.Now)
                .Select(l => new
                {
                    l.UserId,
                    l.User.FullName,
                    l.User.Email,
                    l.LockUntil,
                    l.Reason
                })
                .ToListAsync();

            return View(lockedUsers);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> UnlockUser(int userId)
        {
            await UnlockUserAccount(userId);
            return RedirectToAction("LockedUsers");
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> LoginHistory(int userId = 0)
        {
            var query = _context.Set<LoginAttempt>()
                .Include(a => a.User)
                .OrderByDescending(a => a.AttemptTime)
                .AsQueryable();

            if (userId > 0)
            {
                query = query.Where(a => a.UserId == userId);
            }

            var history = await query.Take(100).ToListAsync();
            return View(history);
        }
    }
}