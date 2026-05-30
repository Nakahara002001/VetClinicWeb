using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VolunteerActivity
{
    public int Id { get; set; }

    public int TaskId { get; set; }

    public int VolunteerId { get; set; }

    public DateTime TakenAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? ReportText { get; set; }

    public string? ReportFilePath { get; set; }

    public virtual VolunteerTask Task { get; set; } = null!;

    public virtual User Volunteer { get; set; } = null!;
}
