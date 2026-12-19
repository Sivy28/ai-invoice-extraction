using InvoiceExtraction.Core.Model;

namespace InvoiceExtraction.Core.Evaluation;

public record FieldScore(string Field, bool Correct, string? Expected, string? Actual);

public record DocumentScore(string FileName, IReadOnlyList<FieldScore> Fields)
{
    public bool AllCorrect => Fields.All(f => f.Correct);
}

/// <summary>Compares an extraction with the known-correct answer, field by field.</summary>
public static class Scorer
{
    public static DocumentScore Score(string fileName, ExtractedInvoice expected, ExtractedInvoice actual)
    {
        var f = new List<FieldScore>
        {
            Text("SupplierName", expected.SupplierName, actual.SupplierName),
            Text("SupplierVatNumber", expected.SupplierVatNumber, actual.SupplierVatNumber),
            Text("InvoiceNumber", expected.InvoiceNumber, actual.InvoiceNumber),
            Text("InvoiceDate", expected.InvoiceDate, actual.InvoiceDate),
            Text("DueDate", expected.DueDate, actual.DueDate),
            Text("PurchaseOrderNumber", expected.PurchaseOrderNumber, actual.PurchaseOrderNumber),
            Money("NetTotal", expected.NetTotal, actual.NetTotal),
            Money("VatTotal", expected.VatTotal, actual.VatTotal),
            Money("GrossTotal", expected.GrossTotal, actual.GrossTotal),
            Lines(expected.Lines, actual.Lines),
        };
        return new DocumentScore(fileName, f);
    }

    private static string? Norm(string? s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static FieldScore Text(string field, string? e, string? a)
    {
        var en = Norm(e); var an = Norm(a);
        if (field == "SupplierVatNumber") { en = en?.Replace(" ", ""); an = an?.Replace(" ", ""); }
        return new(field, en == an, e, a);
    }

    private static FieldScore Money(string field, decimal? e, decimal? a) =>
        new(field, e == a, e?.ToString("0.00"), a?.ToString("0.00"));

    /// <summary>Correct only when every line matches: same count, description, quantity, price, VAT rate and net.</summary>
    private static FieldScore Lines(List<ExtractedLine> e, List<ExtractedLine> a)
    {
        bool ok = e.Count == a.Count && e.Zip(a).All(p =>
            Norm(p.First.Description) == Norm(p.Second.Description) &&
            p.First.Quantity == p.Second.Quantity &&
            p.First.UnitPrice == p.Second.UnitPrice &&
            p.First.VatRate == p.Second.VatRate &&
            p.First.NetAmount == p.Second.NetAmount);
        string? firstDiff = null;
        if (!ok)
        {
            if (e.Count != a.Count) firstDiff = $"{a.Count} lines (expected {e.Count})";
            else
            {
                var i = e.Zip(a).Select((p, i) => (p, i)).First(x =>
                    Norm(x.p.First.Description) != Norm(x.p.Second.Description) || x.p.First.Quantity != x.p.Second.Quantity ||
                    x.p.First.UnitPrice != x.p.Second.UnitPrice || x.p.First.VatRate != x.p.Second.VatRate || x.p.First.NetAmount != x.p.Second.NetAmount).i;
                firstDiff = $"line {i + 1}: '{a[i].Description}' {a[i].Quantity} x {a[i].UnitPrice} @{a[i].VatRate}% = {a[i].NetAmount}";
            }
        }
        return new("Lines", ok, $"{e.Count} lines", ok ? $"{a.Count} lines" : firstDiff);
    }
}
