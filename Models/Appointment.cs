using System;
using System.Collections.Generic;

namespace VetClinicWeb.Models;

public partial class Appointment
{
    public int Id { get; set; }

    public int ClientId { get; set; }

    public int AnimalId { get; set; }

    public int? VetId { get; set; }

    public int ServiceId { get; set; }

    public DateTime AppointDate { get; set; }

    public string Status { get; set; } = null!;

    public string? Complaints { get; set; }

    public decimal? TotalCost { get; set; }

    /// <summary>Сумма предоплаты, внесённой при записи</summary>
    public decimal PrepaymentAmount { get; set; }

    /// <summary>Способ оплаты: "card" — картой онлайн, "cash" — наличными в клинике</summary>
    public string? PaymentMethod { get; set; }

    /// <summary>Номер квитанции, генерируется при оплате картой</summary>
    public string? ReceiptNumber { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Animal Animal { get; set; } = null!;

    public virtual User Client { get; set; } = null!;

    public virtual ICollection<Finance> Finances { get; set; } = new List<Finance>();

    public virtual Service Service { get; set; } = null!;

    public virtual User? Vet { get; set; }
}
