using System.ComponentModel;

namespace InvoiceExtraction.Core.Model;

/// <summary>
/// The structured result Claude returns for one supplier invoice.
/// This class is also the JSON schema sent to the API (structured outputs),
/// so property names and descriptions are part of the prompt.
/// </summary>
public class ExtractedInvoice
{
    [Description("Legal or trading name of the supplier that issued the invoice.")]
    public string? SupplierName { get; set; }

    [Description("Supplier VAT registration number exactly as printed, e.g. 'GB123456789'. Null if not shown.")]
    public string? SupplierVatNumber { get; set; }

    [Description("Invoice number exactly as printed.")]
    public string? InvoiceNumber { get; set; }

    [Description("Invoice (tax point) date in ISO format yyyy-MM-dd.")]
    public string? InvoiceDate { get; set; }

    [Description("Payment due date in ISO format yyyy-MM-dd. Null if not shown.")]
    public string? DueDate { get; set; }

    [Description("Customer's purchase order number if printed on the invoice, otherwise null.")]
    public string? PurchaseOrderNumber { get; set; }

    [Description("ISO 4217 currency code, e.g. 'GBP'.")]
    public string? Currency { get; set; }

    [Description("Every line item, in the order printed. Include all pages.")]
    public List<ExtractedLine> Lines { get; set; } = [];

    [Description("Total before VAT as printed on the invoice.")]
    public decimal? NetTotal { get; set; }

    [Description("Total VAT as printed on the invoice.")]
    public decimal? VatTotal { get; set; }

    [Description("Total including VAT (amount payable) as printed on the invoice.")]
    public decimal? GrossTotal { get; set; }

    [Description("Your confidence (0 to 1) that each header field above was read correctly from the document.")]
    public FieldConfidences Confidence { get; set; } = new();

    [Description("Problems a person must check before this invoice is posted. Empty when the document was read without doubt.")]
    public List<string> ReviewReasons { get; set; } = [];

    [Description("Optional remarks for the reviewer that do not need action.")]
    public List<string> Notes { get; set; } = [];
}

public class ExtractedLine
{
    [Description("Line description as printed.")]
    public string? Description { get; set; }

    [Description("Quantity. Null if not shown.")]
    public decimal? Quantity { get; set; }

    [Description("Unit price before VAT. Null if not shown.")]
    public decimal? UnitPrice { get; set; }

    [Description("VAT rate as a percentage, e.g. 20 for 20%. 0 for zero-rated or exempt.")]
    public decimal? VatRate { get; set; }

    [Description("Line total before VAT as printed.")]
    public decimal? NetAmount { get; set; }
}

public class FieldConfidences
{
    public double SupplierName { get; set; }
    public double SupplierVatNumber { get; set; }
    public double InvoiceNumber { get; set; }
    public double InvoiceDate { get; set; }
    public double DueDate { get; set; }
    public double PurchaseOrderNumber { get; set; }
    public double Totals { get; set; }
    public double Lines { get; set; }
}
