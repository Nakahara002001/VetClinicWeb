using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwInventoryStatus
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string Unit { get; set; } = null!;

    public decimal Quantity { get; set; }

    public decimal MinQuantity { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public DateTime UpdatedAt { get; set; }

    public decimal TotalIncome { get; set; }

    public decimal TotalExpense { get; set; }

    public string WarningStatus { get; set; } = null!;
}
