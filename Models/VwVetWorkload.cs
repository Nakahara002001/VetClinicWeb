using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwVetWorkload
{
    public int VetId { get; set; }

    public string VetName { get; set; } = null!;

    public string? Specialization { get; set; }

    public int? TotalAppointments { get; set; }

    public int? Done { get; set; }

    public int? Cancelled { get; set; }

    public decimal TotalRevenue { get; set; }

    public decimal AvgCost { get; set; }
}
