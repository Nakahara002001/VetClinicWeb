using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class Vaccination
{
    public int Id { get; set; }

    public int CardId { get; set; }

    public string VaccineName { get; set; } = null!;

    public DateTime VaccinatedAt { get; set; }

    public DateTime? NextDueDate { get; set; }

    public string? Notes { get; set; }

    public virtual MedicalCard Card { get; set; } = null!;
}
