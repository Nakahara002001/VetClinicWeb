namespace VetClinicWeb.Models.ViewModels
{
    public class AnalyticsViewModel
    {
        public int TotalAppointments { get; set; }
        public int AppointmentsThisMonth { get; set; }
        public int AppointmentsThisWeek { get; set; }

        public int RescuedAnimals { get; set; }
        public int AdoptedAnimals { get; set; }

        public decimal TotalRevenue { get; set; }
        public decimal RevenueThisMonth { get; set; }

        public int ActiveTasks { get; set; }

        public List<PopularServiceDto> PopularServices { get; set; } = new();
        public List<StatusCountDto> AppointmentsByStatus { get; set; } = new();
        public List<MonthlyStatDto> MonthlyStats { get; set; } = new();
    }

    public class PopularServiceDto
    {
        public string ServiceName { get; set; } = "";
        public int Count { get; set; }
        public decimal Revenue { get; set; }
    }

    public class StatusCountDto
    {
        public string Status { get; set; } = "";
        public int Count { get; set; }
    }

    public class MonthlyStatDto
    {
        public string Month { get; set; } = "";
        public int AppointmentsCount { get; set; }
        public decimal Revenue { get; set; }
    }

    public class DoctorStatDto
    {
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = "";
        public string? Specialization { get; set; }
        public int TotalAppointments { get; set; }
        public int CompletedAppointments { get; set; }
        public int CancelledAppointments { get; set; }
        public decimal TotalRevenue { get; set; }
        public double AverageRating { get; set; }
    }

    public class VolunteerStatDto
    {
        public int VolunteerId { get; set; }
        public string VolunteerName { get; set; } = "";
        public int TotalTasks { get; set; }
        public int CompletedTasks { get; set; }
        public decimal TotalHours { get; set; }
    }
}