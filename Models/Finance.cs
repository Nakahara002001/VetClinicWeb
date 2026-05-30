using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class Finance
{
    public int Id { get; set; }

    public string FinType { get; set; } = null!;

    public decimal Amount { get; set; }

    public string? Description { get; set; }

    public int? AppointmentId { get; set; }

    public int? CreatedBy { get; set; }

    public DateTime FinDate { get; set; }

    public virtual Appointment? Appointment { get; set; }

    public virtual User? CreatedByNavigation { get; set; }
}
