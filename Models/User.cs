using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class User
{
    public int Id { get; set; }

    public string FullName { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string? Phone { get; set; }

    public string PasswordHash { get; set; } = null!;

    public string Role { get; set; } = null!;

    public string? Specialization { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual ICollection<Animal> Animals { get; set; } = new List<Animal>();

    public virtual ICollection<Appointment> AppointmentClients { get; set; } = new List<Appointment>();

    public virtual ICollection<Appointment> AppointmentVets { get; set; } = new List<Appointment>();

    public virtual ICollection<Finance> Finances { get; set; } = new List<Finance>();

    public virtual ICollection<InventoryMovement> InventoryMovements { get; set; } = new List<InventoryMovement>();

    public virtual ICollection<MedicalRecord> MedicalRecords { get; set; } = new List<MedicalRecord>();

    public virtual ICollection<VolunteerActivity> VolunteerActivities { get; set; } = new List<VolunteerActivity>();

    public virtual ICollection<VolunteerTask> VolunteerTasks { get; set; } = new List<VolunteerTask>();
}
