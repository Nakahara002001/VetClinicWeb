using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class Inventory
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string Unit { get; set; } = null!;

    public decimal Quantity { get; set; }

    public decimal MinQuantity { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual ICollection<InventoryMovement> InventoryMovements { get; set; } = new List<InventoryMovement>();
}
