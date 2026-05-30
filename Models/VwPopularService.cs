using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class VwPopularService
{
    public int Id { get; set; }

    public string ServiceName { get; set; } = null!;

    public string? Category { get; set; }

    public decimal CurrentPrice { get; set; }

    public int? TimesOrdered { get; set; }

    public decimal TotalRevenue { get; set; }

    public decimal AvgRevenue { get; set; }
}
