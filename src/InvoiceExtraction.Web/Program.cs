using Anthropic;
using InvoiceExtraction.Core;
using InvoiceExtraction.Core.Data;
using InvoiceExtraction.Core.Extraction;
using InvoiceExtraction.Web.Components;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();

builder.Services.AddDbContextFactory<InvoiceDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Invoices") ?? "Data Source=invoices.db"));

// The client reads credentials from ANTHROPIC_API_KEY or an `ant auth login` profile.
builder.Services.AddSingleton(_ => new AnthropicClient());
builder.Services.AddSingleton(builder.Configuration.GetSection("Extraction").Get<ExtractionOptions>() ?? new());
builder.Services.AddSingleton(builder.Configuration.GetSection("Pipeline").Get<PipelineOptions>() ?? new());
builder.Services.AddSingleton<IInvoiceExtractor, ClaudeInvoiceExtractor>();

var app = builder.Build();

await using (var db = await app.Services.GetRequiredService<IDbContextFactory<InvoiceDbContext>>().CreateDbContextAsync())
    await db.Database.EnsureCreatedAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAntiforgery();

// Serves the original document for the side-by-side review view.
app.MapGet("/documents/{id:int}/file", async (int id, IDbContextFactory<InvoiceDbContext> f) =>
{
    await using var db = await f.CreateDbContextAsync();
    var d = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
    if (d is null) return Results.NotFound();
    var type = Path.GetExtension(d.FileName).ToLowerInvariant() switch { ".pdf" => "application/pdf", ".png" => "image/png", _ => "image/jpeg" };
    return Results.File(d.Content, type);
});

app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
