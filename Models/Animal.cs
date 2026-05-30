using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class Animal
{
    public int Id { get; set; }

    public int? OwnerId { get; set; }

    public string Name { get; set; } = null!;

    public string Species { get; set; } = null!;

    public string? Breed { get; set; }

    public int? Age { get; set; }

    public string? Gender { get; set; }

    public string? Notes { get; set; }

    public bool IsHomeless { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public virtual MedicalCard? MedicalCard { get; set; }

    public virtual User? Owner { get; set; }

    public virtual ICollection<VolunteerTask> VolunteerTasks { get; set; } = new List<VolunteerTask>();
}
