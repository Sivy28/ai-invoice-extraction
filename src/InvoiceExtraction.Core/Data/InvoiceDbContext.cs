using Microsoft.EntityFrameworkCore;

namespace InvoiceExtraction.Core.Data;

public enum DocumentStatus { NeedsReview, Approved, Rejected, Failed }

/// <summary>One uploaded document and what happened to it.</summary>
public class InvoiceDocument
{
    public int Id { get; set; }
    public required string FileName { get; set; }
    public required byte[] Content { get; set; }
    public DocumentStatus Status { get; set; }
    /// <summary>The model's raw extraction, kept for audit.</summary>
    public string? ExtractedJson { get; set; }
    /// <summary>Validation issues and low-confidence fields, as JSON.</summary>
    public string? AssessmentJson { get; set; }
    public string? Error { get; set; }
    public string? ModelUsed { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public bool AutoApproved { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public PostedInvoice? Posted { get; set; }
}

/// <summary>An approved invoice, written in the shape an accounts payable table would hold it.</summary>
public class PostedInvoice
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public InvoiceDocument? Document { get; set; }
    public required string SupplierName { get; set; }
    public string? SupplierVatNumber { get; set; }
    public required string InvoiceNumber { get; set; }
    public DateOnly InvoiceDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? PurchaseOrderNumber { get; set; }
    public required string Currency { get; set; }
    public decimal NetTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrossTotal { get; set; }
    public List<PostedInvoiceLine> Lines { get; set; } = [];
    public DateTime PostedAt { get; set; }
}

public class PostedInvoiceLine
{
    public int Id { get; set; }
    public int PostedInvoiceId { get; set; }
    public int LineNumber { get; set; }
    public required string Description { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal VatRate { get; set; }
    public decimal NetAmount { get; set; }
}

public class InvoiceDbContext(DbContextOptions<InvoiceDbContext> options) : DbContext(options)
{
    public DbSet<InvoiceDocument> Documents => Set<InvoiceDocument>();
    public DbSet<PostedInvoice> PostedInvoices => Set<PostedInvoice>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<InvoiceDocument>().Property(d => d.Status).HasConversion<string>();
        b.Entity<InvoiceDocument>().HasOne(d => d.Posted).WithOne(p => p.Document).HasForeignKey<PostedInvoice>(p => p.DocumentId);
        // A supplier should never be paid twice for the same invoice number.
        b.Entity<PostedInvoice>().HasIndex(p => new { p.SupplierName, p.InvoiceNumber }).IsUnique();
        foreach (var e in new[] { typeof(PostedInvoice), typeof(PostedInvoiceLine) })
            foreach (var p in b.Entity(e).Metadata.GetProperties().Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
                p.SetColumnType("decimal(18,2)");
    }
}
