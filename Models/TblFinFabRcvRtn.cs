using System;
using System.Collections.Generic;

namespace ReportHub_V2.Models;

public partial class TblFinFabRcvRtn
{
    public int Ffrrid { get; set; }

    public string? BatchNo { get; set; }

    public string? CompanyName { get; set; }

    public string? StoreName { get; set; }

    public decimal? ProdId { get; set; }

    public string? ItemDescription { get; set; }

    public string? BarcodeNo { get; set; }
    public string? RrType { get; set; }

    public double? AvailableQnty { get; set; }

    public DateTime? CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}
