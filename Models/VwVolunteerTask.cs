using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwVolunteerTask
{
    public int Id { get; set; }

    public string Title { get; set; } = null!;

    public string TaskType { get; set; } = null!;

    public string Urgency { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? AnimalName { get; set; }

    public string? AnimalSpecies { get; set; }

    public string? CreatedByName { get; set; }

    public int? VolunteerId { get; set; }

    public string? VolunteerName { get; set; }

    public string? VolunteerPhone { get; set; }

    public DateTime? TakenAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public int UrgencyOrder { get; set; }
}
