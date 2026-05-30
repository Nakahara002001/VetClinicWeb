namespace VetClinicWeb.Models.ViewModels
{
    public class AdminDashboardViewModel
    {
        public int TotalUsers { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalVolunteers { get; set; }
        public int TotalAnimals { get; set; }
        public int TotalAppointments { get; set; }
        public int TotalAppointmentsToday { get; set; }
        public int TotalServices { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal TodayRevenue { get; set; }
        public int ActiveVolunteerTasks { get; set; }
        public int CompletedVolunteerTasks { get; set; }
        public int LowStockItems { get; set; }
        public int ExpiringItems { get; set; }

        public List<MonthlyAppointmentStat> MonthlyStats { get; set; } = new();
        public List<PopularServiceStat> PopularServices { get; set; } = new();
        public List<RecentAppointment> RecentAppointments { get; set; } = new();
        public List<VetWorkloadStat> VetWorkload { get; set; } = new();
    }

    public class MonthlyAppointmentStat
    {
        public string Month { get; set; }
        public int Count { get; set; }
        public decimal Revenue { get; set; }
    }

    public class PopularServiceStat
    {
        public string ServiceName { get; set; }
        public int Count { get; set; }
        public decimal Revenue { get; set; }
    }

    public class RecentAppointment
    {
        public int Id { get; set; }
        public string AnimalName { get; set; }
        public string OwnerName { get; set; }
        public string DoctorName { get; set; }
        public DateTime AppointmentDate { get; set; }
        public string Status { get; set; }
        public decimal TotalCost { get; set; }
        // IsPaid удалён
    }

    public class VetWorkloadStat
    {
        public string DoctorName { get; set; }
        public int AppointmentsCount { get; set; }
        public decimal TotalRevenue { get; set; }
    }
}