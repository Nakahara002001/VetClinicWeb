using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwFinanceReport
{
    public string? Period { get; set; }

    public string? PeriodLabel { get; set; }

    public string FinType { get; set; } = null!;

    public int? OperationsCount { get; set; }

    public decimal? TotalAmount { get; set; }

    public decimal? AvgAmount { get; set; }
}
