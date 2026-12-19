using InvoiceExtraction.Core;
using InvoiceExtraction.Core.Data;
using InvoiceExtraction.Core.Extraction;
using InvoiceExtraction.Core.Model;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InvoiceExtraction.Tests;

public sealed class PipelineTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly InvoiceDbContext _db;

    public PipelineTests()
    {
        _conn.Open();
        _db = new InvoiceDbContext(new DbContextOptionsBuilder<InvoiceDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    private sealed class StubExtractor(Func<ExtractedInvoice> make) : IInvoiceExtractor
    {
        public Task<ExtractionResult> ExtractAsync(byte[] document, string fileName, CancellationToken ct = default) =>
            Task.FromResult(new ExtractionResult(make(), "stub", 100, 50, TimeSpan.Zero));
    }

    private sealed class FailingExtractor : IInvoiceExtractor
    {
        public Task<ExtractionResult> ExtractAsync(byte[] document, string fileName, CancellationToken ct = default) =>
            throw new ExtractionFailedException("boom");
    }

    private static ExtractedInvoice Clean(string number = "INV-1") => new()
    {
        SupplierName = "Example Supplies Ltd", SupplierVatNumber = "GB123456789", InvoiceNumber = number, InvoiceDate = "2026-04-03", Currency = "GBP",
        Lines = [new() { Description = "Paper", Quantity = 2, UnitPrice = 10m, VatRate = 20, NetAmount = 20m }],
        NetTotal = 20m, VatTotal = 4m, GrossTotal = 24m,
        Confidence = new() { SupplierName = 1, SupplierVatNumber = 1, InvoiceNumber = 1, InvoiceDate = 1, Totals = 1, Lines = 1 },
    };

    [Fact]
    public async Task Clean_invoice_is_posted_with_its_lines()
    {
        var doc = await new InvoicePipeline(_db, new StubExtractor(() => Clean())).ProcessAsync("a.pdf", [1]);
        Assert.Equal(DocumentStatus.Approved, doc.Status);
        Assert.True(doc.AutoApproved);
        var posted = await _db.PostedInvoices.Include(p => p.Lines).SingleAsync();
        Assert.Equal(24m, posted.GrossTotal);
        Assert.Single(posted.Lines);
    }

    [Fact]
    public async Task Doubtful_invoice_waits_and_can_be_corrected_then_approved()
    {
        var bad = Clean(); bad.GrossTotal = 25m;
        var pipeline = new InvoicePipeline(_db, new StubExtractor(() => bad));
        var doc = await pipeline.ProcessAsync("b.pdf", [1]);
        Assert.Equal(DocumentStatus.NeedsReview, doc.Status);
        Assert.Empty(_db.PostedInvoices);

        var stillBad = await pipeline.ApproveAsync(doc.Id, bad);
        Assert.NotEmpty(stillBad);

        bad.GrossTotal = 24m;
        Assert.Empty(await pipeline.ApproveAsync(doc.Id, bad));
        Assert.Equal(1, await _db.PostedInvoices.CountAsync());
    }

    [Fact]
    public async Task Same_supplier_invoice_number_is_never_posted_twice()
    {
        var pipeline = new InvoicePipeline(_db, new StubExtractor(() => Clean("DUP-1")));
        await pipeline.ProcessAsync("first.pdf", [1]);
        var second = await pipeline.ProcessAsync("second.pdf", [1]);
        Assert.Equal(DocumentStatus.NeedsReview, second.Status);
        var errors = await pipeline.ApproveAsync(second.Id, Clean("DUP-1"));
        Assert.Contains(errors, e => e.Message.Contains("already been posted"));
    }

    [Fact]
    public async Task Extraction_failure_is_recorded_not_thrown()
    {
        var doc = await new InvoicePipeline(_db, new FailingExtractor()).ProcessAsync("c.pdf", [1]);
        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal("boom", doc.Error);
    }
}
