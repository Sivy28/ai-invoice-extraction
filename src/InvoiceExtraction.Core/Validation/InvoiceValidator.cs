using System.Globalization;
using System.Text.RegularExpressions;
using InvoiceExtraction.Core.Model;

namespace InvoiceExtraction.Core.Validation;

/// <summary>Warning: shown to the reviewer. Review: always sends the invoice to a person, who may still approve it. Error: blocks posting until corrected.</summary>
public enum Severity { Warning, Review, Error }

public record ValidationIssue(string Field, string Message, Severity Severity);

public enum ReviewDecision { AutoApprove, NeedsReview }

public record ReviewAssessment(ReviewDecision Decision, IReadOnlyList<ValidationIssue> Issues, IReadOnlyList<string> LowConfidenceFields);

/// <summary>
/// Deterministic checks that do not trust the model: arithmetic, formats and required fields.
/// Combined with the model's own field confidence, this decides whether an invoice
/// can be posted automatically or must go to a person.
/// </summary>
public static partial class InvoiceValidator
{
    /// <summary>Rounding tolerance for money comparisons (pence).</summary>
    public const decimal Tolerance = 0.02m;

    public static IReadOnlyList<ValidationIssue> Validate(ExtractedInvoice inv)
    {
        var issues = new List<ValidationIssue>();

        void Require(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
                issues.Add(new(field, "Missing required field.", Severity.Error));
        }

        Require(inv.SupplierName, nameof(inv.SupplierName));
        Require(inv.InvoiceNumber, nameof(inv.InvoiceNumber));
        Require(inv.InvoiceDate, nameof(inv.InvoiceDate));

        if (inv.VatTotal > 0 && string.IsNullOrWhiteSpace(inv.SupplierVatNumber))
            issues.Add(new(nameof(inv.SupplierVatNumber),
                "VAT is charged but no supplier VAT number is shown, so the VAT may not be reclaimable.", Severity.Review));

        if (!string.IsNullOrWhiteSpace(inv.InvoiceDate) && !IsIsoDate(inv.InvoiceDate))
            issues.Add(new(nameof(inv.InvoiceDate), $"'{inv.InvoiceDate}' is not a valid yyyy-MM-dd date.", Severity.Error));

        if (!string.IsNullOrWhiteSpace(inv.DueDate))
        {
            if (!IsIsoDate(inv.DueDate))
                issues.Add(new(nameof(inv.DueDate), $"'{inv.DueDate}' is not a valid yyyy-MM-dd date.", Severity.Error));
            else if (IsIsoDate(inv.InvoiceDate) && string.CompareOrdinal(inv.DueDate, inv.InvoiceDate) < 0)
                issues.Add(new(nameof(inv.DueDate), "Due date is before the invoice date.", Severity.Warning));
        }

        if (!string.IsNullOrWhiteSpace(inv.SupplierVatNumber) && !UkVatRegex().IsMatch(inv.SupplierVatNumber.Replace(" ", "")))
            issues.Add(new(nameof(inv.SupplierVatNumber), $"'{inv.SupplierVatNumber}' does not look like a UK VAT number.", Severity.Warning));

        if (inv.NetTotal is null || inv.VatTotal is null || inv.GrossTotal is null)
            issues.Add(new("Totals", "Net, VAT or gross total is missing.", Severity.Error));
        else
        {
            if (Math.Abs(inv.NetTotal.Value + inv.VatTotal.Value - inv.GrossTotal.Value) > Tolerance)
                issues.Add(new("Totals", $"Net {inv.NetTotal:0.00} + VAT {inv.VatTotal:0.00} does not equal gross {inv.GrossTotal:0.00}.", Severity.Error));
        }

        if (inv.Lines.Count == 0)
            issues.Add(new("Lines", "No line items extracted.", Severity.Error));
        else
        {
            for (int i = 0; i < inv.Lines.Count; i++)
            {
                var l = inv.Lines[i];
                if (l.NetAmount is null)
                {
                    issues.Add(new($"Lines[{i}]", "Line net amount missing.", Severity.Error));
                    continue;
                }
                if (l.Quantity is { } q && l.UnitPrice is { } p && Math.Abs(Math.Round(q * p, 2) - l.NetAmount.Value) > Tolerance)
                    issues.Add(new($"Lines[{i}]", $"Quantity {q} x unit price {p:0.00} does not equal line total {l.NetAmount:0.00}.", Severity.Error));
            }

            var lineSum = inv.Lines.Sum(l => l.NetAmount ?? 0);
            if (inv.NetTotal is { } net && Math.Abs(lineSum - net) > Tolerance)
                issues.Add(new("Lines", $"Line totals add up to {lineSum:0.00} but the invoice net total is {net:0.00}.", Severity.Error));

            if (inv.VatTotal is { } vat && inv.Lines.All(l => l.VatRate is not null && l.NetAmount is not null))
            {
                var expectedVat = inv.Lines.GroupBy(l => l.VatRate!.Value)
                    .Sum(g => Math.Round(g.Sum(l => l.NetAmount!.Value) * g.Key / 100m, 2, MidpointRounding.AwayFromZero));
                // VAT can be rounded per line or per rate band; allow a few pence of difference.
                if (Math.Abs(expectedVat - vat) > 0.05m)
                    issues.Add(new("Totals", $"VAT calculated from the lines is {expectedVat:0.00} but the invoice shows {vat:0.00}.", Severity.Warning));
            }
        }

        return issues;
    }

    public static ReviewAssessment Assess(ExtractedInvoice inv, double confidenceThreshold)
    {
        var issues = Validate(inv);
        var c = inv.Confidence;
        var low = new (string Field, double Value, bool Present)[]
        {
            (nameof(c.SupplierName), c.SupplierName, true),
            (nameof(c.InvoiceNumber), c.InvoiceNumber, true),
            (nameof(c.InvoiceDate), c.InvoiceDate, true),
            (nameof(c.SupplierVatNumber), c.SupplierVatNumber, inv.SupplierVatNumber is not null),
            (nameof(c.DueDate), c.DueDate, inv.DueDate is not null),
            (nameof(c.PurchaseOrderNumber), c.PurchaseOrderNumber, inv.PurchaseOrderNumber is not null),
            (nameof(c.Totals), c.Totals, true),
            (nameof(c.Lines), c.Lines, true),
        }.Where(x => x.Present && x.Value < confidenceThreshold).Select(x => x.Field).ToList();

        var needsReview = issues.Any(i => i.Severity is Severity.Error or Severity.Review) || low.Count > 0 || inv.ReviewReasons.Count > 0;
        return new(needsReview ? ReviewDecision.NeedsReview : ReviewDecision.AutoApprove, issues, low);
    }

    private static bool IsIsoDate(string? s) =>
        s is not null && DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex(@"^GB(\d{9}|\d{12}|GD\d{3}|HA\d{3})$")]
    private static partial Regex UkVatRegex();
}
