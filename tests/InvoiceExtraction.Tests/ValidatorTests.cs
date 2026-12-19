using InvoiceExtraction.Core.Evaluation;
using InvoiceExtraction.Core.Model;
using InvoiceExtraction.Core.Validation;

namespace InvoiceExtraction.Tests;

public class ValidatorTests
{
    private static ExtractedInvoice Good() => new()
    {
        SupplierName = "Example Supplies Ltd",
        SupplierVatNumber = "GB123456789",
        InvoiceNumber = "INV-1001",
        InvoiceDate = "2026-04-03",
        DueDate = "2026-05-03",
        Currency = "GBP",
        Lines =
        [
            new() { Description = "Paper", Quantity = 2, UnitPrice = 10.50m, VatRate = 20, NetAmount = 21.00m },
            new() { Description = "Postage", Quantity = 1, UnitPrice = 4.00m, VatRate = 0, NetAmount = 4.00m },
        ],
        NetTotal = 25.00m, VatTotal = 4.20m, GrossTotal = 29.20m,
        Confidence = new() { SupplierName = 0.99, SupplierVatNumber = 0.99, InvoiceNumber = 0.99, InvoiceDate = 0.99, DueDate = 0.99, PurchaseOrderNumber = 0.99, Totals = 0.99, Lines = 0.99 },
    };

    [Fact]
    public void Clean_invoice_is_auto_approved()
    {
        var a = InvoiceValidator.Assess(Good(), 0.9);
        Assert.Empty(a.Issues);
        Assert.Equal(ReviewDecision.AutoApprove, a.Decision);
    }

    [Fact]
    public void Totals_that_do_not_add_up_go_to_review()
    {
        var inv = Good(); inv.GrossTotal = 30.20m;
        var a = InvoiceValidator.Assess(inv, 0.9);
        Assert.Equal(ReviewDecision.NeedsReview, a.Decision);
        Assert.Contains(a.Issues, i => i.Field == "Totals" && i.Severity == Severity.Error);
    }

    [Fact]
    public void Line_sum_must_match_net_total()
    {
        var inv = Good(); inv.Lines.RemoveAt(1);
        Assert.Contains(InvoiceValidator.Validate(inv), i => i.Field == "Lines" && i.Message.Contains("add up"));
    }

    [Fact]
    public void Quantity_times_price_must_match_line_total()
    {
        var inv = Good(); inv.Lines[0].UnitPrice = 11m;
        Assert.Contains(InvoiceValidator.Validate(inv), i => i.Field == "Lines[0]");
    }

    [Fact]
    public void Low_confidence_field_goes_to_review()
    {
        var inv = Good(); inv.Confidence.InvoiceNumber = 0.6;
        var a = InvoiceValidator.Assess(inv, 0.9);
        Assert.Equal(ReviewDecision.NeedsReview, a.Decision);
        Assert.Contains("InvoiceNumber", a.LowConfidenceFields);
    }

    [Fact]
    public void Confidence_of_absent_optional_field_is_ignored()
    {
        var inv = Good(); inv.PurchaseOrderNumber = null; inv.Confidence.PurchaseOrderNumber = 0;
        Assert.Equal(ReviewDecision.AutoApprove, InvoiceValidator.Assess(inv, 0.9).Decision);
    }

    [Theory]
    [InlineData("03/04/2026")]
    [InlineData("2026-02-30")]
    public void Invoice_date_must_be_a_real_iso_date(string date)
    {
        var inv = Good(); inv.InvoiceDate = date;
        Assert.Contains(InvoiceValidator.Validate(inv), i => i.Field == "InvoiceDate");
    }

    [Fact]
    public void Model_review_reasons_send_invoice_to_review()
    {
        var inv = Good(); inv.ReviewReasons.Add("Total partly obscured by a stamp.");
        Assert.Equal(ReviewDecision.NeedsReview, InvoiceValidator.Assess(inv, 0.9).Decision);
    }

    [Fact]
    public void Vat_charged_without_a_vat_number_goes_to_review_but_can_be_approved()
    {
        var inv = Good(); inv.SupplierVatNumber = null;
        var a = InvoiceValidator.Assess(inv, 0.9);
        Assert.Equal(ReviewDecision.NeedsReview, a.Decision);
        Assert.DoesNotContain(a.Issues, i => i.Severity == Severity.Error);
    }

    [Fact]
    public void Informational_notes_alone_do_not_block_auto_approval()
    {
        var inv = Good(); inv.Notes.Add("Training course line is zero-rated.");
        Assert.Equal(ReviewDecision.AutoApprove, InvoiceValidator.Assess(inv, 0.9).Decision);
    }

    [Fact]
    public void Scorer_flags_a_single_wrong_line()
    {
        var expected = Good(); var actual = Good(); actual.Lines[1].NetAmount = 5m;
        var s = Scorer.Score("x.pdf", expected, actual);
        Assert.False(s.AllCorrect);
        Assert.Equal(["Lines"], s.Fields.Where(f => !f.Correct).Select(f => f.Field));
    }

    [Fact]
    public void Scorer_ignores_case_and_spacing_in_text()
    {
        var expected = Good(); var actual = Good(); actual.SupplierName = "EXAMPLE  supplies ltd"; actual.SupplierVatNumber = "GB 123 4567 89";
        Assert.True(Scorer.Score("x.pdf", expected, actual).AllCorrect);
    }
}
