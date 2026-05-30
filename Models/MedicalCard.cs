using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class MedicalCard
{
    public int Id { get; set; }

    public int AnimalId { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Animal Animal { get; set; } = null!;

    public virtual ICollection<MedicalRecord> MedicalRecords { get; set; } = new List<MedicalRecord>();

    public virtual ICollection<Vaccination> Vaccinations { get; set; } = new List<Vaccination>();
}
