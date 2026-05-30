using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinicWeb.Data;
using VetClinicWeb.Models;

namespace VetClinicWeb.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly ApplicationDbContext _context;

        public HomeController(ILogger<HomeController> logger, ApplicationDbContext context)
        {
            _logger = logger;
            _context = context;
        }

        public IActionResult Index()
        {
            // Зарегистрированные пользователи с панелью — сразу на неё
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin"))     return RedirectToAction("Dashboard", "Admin");
                if (User.IsInRole("Vet"))       return RedirectToAction("Dashboard", "Vet");
                if (User.IsInRole("Volunteer")) return RedirectToAction("Dashboard", "Volunteer");
                if (User.IsInRole("Client"))    return RedirectToAction("Dashboard", "Client");
            }
            // Гости (незарегистрированные) — обычная главная страница
            return View();
        }

        public async Task<IActionResult> Services()
        {
            var services = await _context.Services
                .Where(s => s.IsActive)
                .OrderBy(s => s.Category).ThenBy(s => s.Name)
                .ToListAsync();
            return View(services);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
