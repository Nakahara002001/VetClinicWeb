using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwMedicalCardFull
{
    public int AnimalId { get; set; }

    public string AnimalName { get; set; } = null!;

    public string Species { get; set; } = null!;

    public string? Breed { get; set; }

    public int? Age { get; set; }

    public string? Gender { get; set; }

    public string? AnimalNotes { get; set; }

    public string? OwnerName { get; set; }

    public string? OwnerPhone { get; set; }

    public int? RecordId { get; set; }

    public DateTime? RecordDate { get; set; }

    public string? Diagnosis { get; set; }

    public string? Treatment { get; set; }

    public string? RecordNotes { get; set; }

    public string? VetName { get; set; }

    public string? VetSpec { get; set; }
}
