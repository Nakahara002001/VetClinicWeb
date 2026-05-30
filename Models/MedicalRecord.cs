using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class MedicalRecord
{
    public int Id { get; set; }

    public int CardId { get; set; }

    public int? VetId { get; set; }

    public DateTime RecordDate { get; set; }

    public string? Diagnosis { get; set; }

    public string? Treatment { get; set; }

    public string? Notes { get; set; }

    public virtual MedicalCard Card { get; set; } = null!;

    public virtual User? Vet { get; set; }
}
