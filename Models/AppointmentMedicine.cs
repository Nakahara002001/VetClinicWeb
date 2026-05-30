namespace VetClinicWeb.Models;

/// <summary>
/// Препараты, списанные со склада в рамках конкретного приёма.
/// MedicalRecordId — запись медкарты, к которой привязан препарат (null = добавлен без записи).
/// </summary>
public class AppointmentMedicine
{
    public int Id { get; set; }

    public int AppointmentId { get; set; }

    public int InventoryItemId { get; set; }

    /// <summary>Привязка к конкретной записи медкарты.</summary>
    public int? MedicalRecordId { get; set; }

    public decimal Quantity { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.Now;

    // Навигационные свойства
    public virtual Appointment?    Appointment    { get; set; }
    public virtual Inventory?      InventoryItem  { get; set; }
    public virtual MedicalRecord?  MedicalRecord  { get; set; }
}
