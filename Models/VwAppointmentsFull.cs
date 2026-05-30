using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwAppointmentsFull
{
    public int AppointmentId { get; set; }

    public DateTime AppointDate { get; set; }

    public string Status { get; set; } = null!;

    public string? Complaints { get; set; }

    public decimal? TotalCost { get; set; }

    public DateTime CreatedAt { get; set; }

    public int ClientId { get; set; }

    public string ClientName { get; set; } = null!;

    public string? ClientPhone { get; set; }

    public string ClientEmail { get; set; } = null!;

    public int AnimalId { get; set; }

    public string AnimalName { get; set; } = null!;

    public string AnimalSpecies { get; set; } = null!;

    public string? AnimalBreed { get; set; }

    public int? AnimalAge { get; set; }

    public int? VetId { get; set; }

    public string? VetName { get; set; }

    public string? VetSpec { get; set; }

    public int ServiceId { get; set; }

    public string ServiceName { get; set; } = null!;

    public string? ServiceCategory { get; set; }

    public decimal ServicePrice { get; set; }
}
