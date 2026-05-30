using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VolunteerTask
{
    public int Id { get; set; }

    public string Title { get; set; } = null!;

    public string TaskType { get; set; } = null!;

    public string Urgency { get; set; } = null!;

    public string? Description { get; set; }

    public string Status { get; set; } = null!;

    public int? AnimalId { get; set; }

    public int CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Animal? Animal { get; set; }

    public virtual User CreatedByNavigation { get; set; } = null!;

    public virtual ICollection<VolunteerActivity> VolunteerActivities { get; set; } = new List<VolunteerActivity>();
}
