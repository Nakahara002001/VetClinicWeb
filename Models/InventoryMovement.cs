using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class InventoryMovement
{
    public int Id { get; set; }

    public int ItemId { get; set; }

    public string MovType { get; set; } = null!;

    public decimal Quantity { get; set; }

    public string? Reason { get; set; }

    public int? UserId { get; set; }

    public DateTime MovDate { get; set; }

    public virtual Inventory Item { get; set; } = null!;

    public virtual User? User { get; set; }
}
