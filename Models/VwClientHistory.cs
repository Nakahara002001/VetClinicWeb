using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwClientHistory
{
    public int ClientId { get; set; }

    public int AppointmentId { get; set; }

    public DateTime AppointDate { get; set; }

    public string Status { get; set; } = null!;

    public decimal? TotalCost { get; set; }

    public string? Complaints { get; set; }

    public string AnimalName { get; set; } = null!;

    public string Species { get; set; } = null!;

    public string ServiceName { get; set; } = null!;

    public string? VetName { get; set; }

    public string? Diagnosis { get; set; }

    public string? Treatment { get; set; }
}
