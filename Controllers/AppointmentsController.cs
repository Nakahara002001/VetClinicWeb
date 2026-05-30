using Microsoft.AspNetCore.Mvc;

namespace VetClinicWeb.Controllers
{
    public class AppointmentsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
