using System.Globalization;
using System.Text.Json;
using InvoiceExtraction.Core.Data;
using InvoiceExtraction.Core.Extraction;
using InvoiceExtraction.Core.Model;
using InvoiceExtraction.Core.Validation;
using Microsoft.EntityFrameworkCore;

namespace InvoiceExtraction.Core;

public record PipelineOptions
{
    /// <summary>Fields the model scores below this go to a person.</summary>
    public double ConfidenceThreshold { get; init; } = 0.9;
}

/// <summary>
/// Upload → extract → validate → either post automatically or queue for review.
/// </summary>
public class InvoicePipeline(InvoiceDbContext db, IInvoiceExtractor extractor, PipelineOptions? options = null)
{
    private readonly PipelineOptions _options = options ?? new();
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public async Task<InvoiceDocument> ProcessAsync(string fileName, byte[] content, CancellationToken ct = default)
    {
        var doc = new InvoiceDocument { FileName = fileName, Content = content, ReceivedAt = DateTime.UtcNow };
        db.Documents.Add(doc);

        try
        {
            var result = await extractor.ExtractAsync(content, fileName, ct);
            doc.ExtractedJson = JsonSerializer.Serialize(result.Invoice, Json);
            doc.ModelUsed = result.ModelUsed;
            doc.InputTokens = result.InputTokens;
            doc.OutputTokens = result.OutputTokens;

            var assessment = InvoiceValidator.Assess(result.Invoice, _options.ConfidenceThreshold);
            doc.AssessmentJson = JsonSerializer.Serialize(assessment, Json);

            if (assessment.Decision == ReviewDecision.AutoApprove && await IsDuplicateAsync(result.Invoice, ct) is false)
            {
                doc.Posted = ToPosted(result.Invoice);
                doc.Status = DocumentStatus.Approved;
                doc.AutoApproved = true;
            }
            else
            {
                doc.Status = DocumentStatus.NeedsReview;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            doc.Status = DocumentStatus.Failed;
            doc.Error = ex.Message;
        }

        await db.SaveChangesAsync(ct);
        return doc;
    }

    /// <summary>A reviewer has corrected (or accepted) the extraction and approved it.</summary>
    public async Task<IReadOnlyList<ValidationIssue>> ApproveAsync(int documentId, ExtractedInvoice corrected, CancellationToken ct = default)
    {
        var doc = await db.Documents.Include(d => d.Posted).SingleAsync(d => d.Id == documentId, ct);
        var errors = InvoiceValidator.Validate(corrected).Where(i => i.Severity == Severity.Error).ToList();
        if (await IsDuplicateAsync(corrected, ct))
            errors.Add(new("InvoiceNumber", "This supplier invoice number has already been posted.", Severity.Error));
        if (errors.Count > 0) return errors;

        doc.Posted = ToPosted(corrected);
        doc.Status = DocumentStatus.Approved;
        doc.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return [];
    }

    public async Task RejectAsync(int documentId, CancellationToken ct = default)
    {
        var doc = await db.Documents.SingleAsync(d => d.Id == documentId, ct);
        doc.Status = DocumentStatus.Rejected;
        doc.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private Task<bool> IsDuplicateAsync(ExtractedInvoice inv, CancellationToken ct) =>
        db.PostedInvoices.AnyAsync(p => p.SupplierName == inv.SupplierName && p.InvoiceNumber == inv.InvoiceNumber, ct);

    private static PostedInvoice ToPosted(ExtractedInvoice inv) => new()
    {
        SupplierName = inv.SupplierName!,
        SupplierVatNumber = inv.SupplierVatNumber,
        InvoiceNumber = inv.InvoiceNumber!,
        InvoiceDate = DateOnly.ParseExact(inv.InvoiceDate!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        DueDate = inv.DueDate is null ? null : DateOnly.ParseExact(inv.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        PurchaseOrderNumber = inv.PurchaseOrderNumber,
        Currency = inv.Currency ?? "GBP",
        NetTotal = inv.NetTotal!.Value,
        VatTotal = inv.VatTotal!.Value,
        GrossTotal = inv.GrossTotal!.Value,
        PostedAt = DateTime.UtcNow,
        Lines = inv.Lines.Select((l, i) => new PostedInvoiceLine
        {
            LineNumber = i + 1,
            Description = l.Description ?? "",
            Quantity = l.Quantity,
            UnitPrice = l.UnitPrice,
            VatRate = l.VatRate ?? 0,
            NetAmount = l.NetAmount!.Value,
        }).ToList(),
    };
}
