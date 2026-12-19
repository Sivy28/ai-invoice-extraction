// Generates synthetic UK supplier invoices plus a ground-truth JSON file for each.
// Every company, address and number is randomly generated; none is a real business.
//
//   dotnet run --project tools/SampleGenerator -- [outputDir] [count] [seed]

using System.Globalization;
using System.Text.Json;
using Bogus;
using InvoiceExtraction.Core.Model;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.UseSystemFonts = true; // Arial and Calibri vary the layouts; this tool only runs on a dev machine

var outDir = args.Length > 0 ? args[0] : "samples";
var count = args.Length > 1 ? int.Parse(args[1]) : 30;
var seed = args.Length > 2 ? int.Parse(args[2]) : 2027;

Randomizer.Seed = new Random(seed);
var rng = new Random(seed);
var faker = new Faker("en_GB");
var uk = CultureInfo.GetCultureInfo("en-GB");

Directory.CreateDirectory(Path.Combine(outDir, "invoices"));
Directory.CreateDirectory(Path.Combine(outDir, "ground-truth"));

var catalogue = new (string Item, decimal Min, decimal Max, decimal Vat)[]
{
    ("A4 copier paper, 80gsm (box of 5 reams)", 18, 32, 20), ("Toner cartridge, black", 45, 120, 20),
    ("Hourly IT support", 45, 95, 20), ("Monthly cloud backup licence", 12, 60, 20), ("Office chair, mesh back", 89, 240, 20),
    ("Pallet delivery charge", 35, 85, 20), ("Cleaning services, weekly", 120, 360, 20), ("Hi-vis vest, size L", 3, 9, 20),
    ("Printed leaflets, A5 (1,000)", 60, 180, 20), ("Children's car seat", 70, 160, 5), ("Domestic fuel (kWh)", 0.18m, 0.32m, 5),
    ("Training course: manual handling", 95, 250, 0), ("Postage and packing", 4, 25, 0), ("Books: technical reference", 15, 60, 0),
    ("Steel fixings, M8 (box of 100)", 7, 22, 20), ("Timber, 47x100mm, 4.8m length", 6, 14, 20), ("Catering: working lunch per head", 8, 16, 20),
    ("Software subscription, per user per month", 6, 35, 20), ("Van hire, per day", 55, 110, 20), ("Waste collection, 1100L bin", 18, 45, 20),
};

string[] streets = ["High Street", "Station Road", "Mill Lane", "Church Street", "Victoria Road", "Park Avenue", "Bridge Street", "Queens Road", "Kings Way", "Market Place", "Riverside Business Park", "Enterprise Way", "Unit 4, Brook Industrial Estate", "Albert Street", "London Road"];
(string Town, string Area)[] towns = [("Northampton", "NN"), ("Leicester", "LE"), ("Coventry", "CV"), ("Gloucester", "GL"), ("Milton Keynes", "MK"), ("Nottingham", "NG"), ("Derby", "DE"), ("Peterborough", "PE"), ("Reading", "RG"), ("Swindon", "SN"), ("Bristol", "BS"), ("Leeds", "LS"), ("Manchester", "M"), ("Sheffield", "S"), ("Norwich", "NR")];
string UkAddress()
{
    var t = towns[rng.Next(towns.Length)];
    var unit = streets[rng.Next(streets.Length)];
    var no = unit.StartsWith("Unit") ? "" : $"{rng.Next(1, 220)} ";
    const string letters = "ABDEFGHJLNPQRSTUWXYZ";
    return $"{no}{unit}\n{t.Town}\n{t.Area}{rng.Next(1, 30)} {rng.Next(1, 9)}{letters[rng.Next(letters.Length)]}{letters[rng.Next(letters.Length)]}";
}

string[] layouts = ["classic", "modern", "minimal", "letterhead", "compact"];
var manifest = new List<object>();

for (int n = 1; n <= count; n++)
{
    var layout = layouts[(n - 1) % layouts.Length];
    bool multiPage = n % 10 == 0;                 // 3 long invoices
    bool scanned = !multiPage && (n % 6 == 0 || n % 7 == 0); // 6 single-page "scans"
    var lineCount = multiPage ? rng.Next(38, 55) : rng.Next(1, 9);

    var supplier = new
    {
        Name = $"{faker.Name.LastName()} {faker.PickRandom("Supplies", "Services", "Trading", "Logistics", "Facilities", "Print", "Office")} {faker.PickRandom("Ltd", "Limited", "LLP", "Ltd")}",
        Address = UkAddress(),
        Vat = n % 9 == 0 ? null : $"GB{rng.Next(100, 999)}{rng.Next(1000, 9999)}{rng.Next(10, 99)}",
        Phone = faker.Phone.PhoneNumber("01### ######"),
    };
    var customer = $"Acme Demo Holdings Ltd\n{UkAddress()}";

    var invoiceDate = new DateOnly(2026, 1, 1).AddDays(rng.Next(0, 330));
    DateOnly? due = n % 8 == 0 ? null : invoiceDate.AddDays(faker.PickRandom(14, 30, 30, 45, 60));
    var invoiceNo = faker.PickRandom(
        $"INV-{rng.Next(10000, 99999)}", $"{rng.Next(100000, 999999)}", $"SI/{invoiceDate:yy}/{rng.Next(1000, 9999)}", $"{faker.Random.String2(3, "ABCDEFGHJKLMNPRSTUVWXYZ")}{rng.Next(1000, 9999)}");
    var po = rng.NextDouble() < 0.6 ? $"PO{rng.Next(100000, 999999)}" : null;

    var lines = Enumerable.Range(0, lineCount).Select(_ =>
    {
        var c = faker.PickRandom(catalogue);
        var qty = c.Max < 1 ? rng.Next(800, 4000) : rng.Next(1, c.Max > 100 ? 4 : 25);
        var price = Math.Round(c.Min + (decimal)rng.NextDouble() * (c.Max - c.Min), c.Max < 1 ? 4 : 2);
        return new ExtractedLine { Description = c.Item, Quantity = qty, UnitPrice = price, VatRate = c.Vat, NetAmount = Math.Round(qty * price, 2, MidpointRounding.AwayFromZero) };
    }).ToList();

    var net = lines.Sum(l => l.NetAmount!.Value);
    var vat = lines.GroupBy(l => l.VatRate!.Value).Sum(g => Math.Round(g.Sum(l => l.NetAmount!.Value) * g.Key / 100m, 2, MidpointRounding.AwayFromZero));
    var truth = new ExtractedInvoice
    {
        SupplierName = supplier.Name, SupplierVatNumber = supplier.Vat, InvoiceNumber = invoiceNo,
        InvoiceDate = invoiceDate.ToString("yyyy-MM-dd"), DueDate = due?.ToString("yyyy-MM-dd"), PurchaseOrderNumber = po,
        Currency = "GBP", Lines = lines, NetTotal = net, VatTotal = vat, GrossTotal = net + vat,
    };

    // Each layout prints dates differently, as real suppliers do.
    string Date(DateOnly d) => layout switch
    {
        "modern" => d.ToString("d MMMM yyyy", uk),
        "minimal" => d.ToString("dd-MMM-yyyy", uk),
        "compact" => d.ToString("dd.MM.yy", uk),
        _ => d.ToString("dd/MM/yyyy", uk),
    };
    string Money(decimal v) => v.ToString("£#,##0.00", uk);

    var pdf = Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(layout == "compact" ? 24 : 40);
        page.DefaultTextStyle(t => t.FontSize(layout == "compact" ? 8.5f : 10).FontFamily(layout == "modern" ? "Calibri" : "Arial"));

        page.Header().Column(h =>
        {
            if (layout == "letterhead")
            {
                h.Item().AlignRight().Text(supplier.Name).FontSize(18).Bold();
                h.Item().AlignRight().Text(supplier.Address.Replace("\n", ", "));
                h.Item().PaddingTop(10).LineHorizontal(1);
                h.Item().PaddingTop(10).Text("TAX INVOICE").FontSize(14).Bold();
            }
            else if (layout == "modern")
            {
                h.Item().Background(Colors.Blue.Darken3).Padding(14).Row(r =>
                {
                    r.RelativeItem().Text(supplier.Name).FontColor(Colors.White).FontSize(16).Bold();
                    r.AutoItem().AlignMiddle().Text("Invoice").FontColor(Colors.White).FontSize(20);
                });
            }
            else
            {
                h.Item().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(supplier.Name).FontSize(layout == "minimal" ? 12 : 16).Bold();
                        c.Item().Text(supplier.Address);
                        c.Item().Text($"Tel: {supplier.Phone}");
                    });
                    r.AutoItem().Text("INVOICE").FontSize(22).Bold();
                });
            }
        });

        page.Content().PaddingVertical(16).Column(col =>
        {
            col.Spacing(10);
            col.Item().Row(r =>
            {
                r.RelativeItem().Column(c =>
                {
                    c.Item().Text(layout == "minimal" ? "To:" : "Invoice to:").Bold();
                    c.Item().Text(customer);
                });
                r.RelativeItem().Column(c =>
                {
                    void Kv(string k, string? v) { if (v is not null) c.Item().AlignRight().Text(t => { t.Span($"{k}: ").Bold(); t.Span(v); }); }
                    Kv(layout == "compact" ? "Inv No" : "Invoice number", invoiceNo);
                    Kv(layout == "modern" ? "Date" : "Invoice date", Date(invoiceDate));
                    Kv("Due date", due is null ? null : Date(due.Value));
                    Kv(layout == "minimal" ? "Your ref" : "Purchase order", po);
                    if (layout != "letterhead") Kv("VAT reg no", supplier.Vat);
                });
            });

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(5); c.RelativeColumn(1.2f); c.RelativeColumn(1.6f); c.RelativeColumn(1.1f); c.RelativeColumn(1.8f); });
                t.Header(hd =>
                {
                    foreach (var x in new[] { "Description", "Qty", "Unit price", "VAT %", "Net" })
                        {
                        var cell = hd.Cell().Background(layout == "modern" ? Colors.Blue.Lighten4 : Colors.Grey.Lighten3).Padding(4);
                        (x == "Description" ? cell : cell.AlignRight()).Text(x).Bold();
                    }
                });
                foreach (var l in lines)
                {
                    t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(l.Description);
                    t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(l.Quantity!.Value.ToString("0.##", uk));
                    t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(l.UnitPrice!.Value < 1 ? l.UnitPrice.Value.ToString("£0.0000", uk) : Money(l.UnitPrice.Value));
                    t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text($"{l.VatRate:0}%");
                    t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(Money(l.NetAmount!.Value));
                }
            });

            col.Item().AlignRight().Width(220).Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); });
                void Row(string k, decimal v, bool bold = false)
                {
                    t.Cell().Padding(3).Text(k).Bold();
                    var cell = t.Cell().Padding(3).AlignRight().Text(Money(v));
                    if (bold) cell.Bold().FontSize(12);
                }
                Row(layout == "minimal" ? "Subtotal" : "Total net", net);
                Row("VAT", vat);
                Row(layout == "modern" ? "Amount due" : "Total", net + vat, bold: true);
            });

            if (layout == "letterhead" && supplier.Vat is not null)
                col.Item().Text($"VAT registration number {supplier.Vat}").Italic();
            col.Item().PaddingTop(8).Text($"Payment by BACS. Sort code {rng.Next(10, 99)}-{rng.Next(10, 99)}-{rng.Next(10, 99)}, account {rng.Next(10000000, 99999999)}. Please quote the invoice number.").FontSize(8);
        });

        page.Footer().Row(r =>
        {
            r.RelativeItem().Text("Synthetic sample invoice generated for a software demonstration.").FontSize(7).FontColor(Colors.Grey.Medium);
            r.AutoItem().Text(t => { t.Span("Page ").FontSize(7); t.CurrentPageNumber().FontSize(7); t.Span(" of ").FontSize(7); t.TotalPages().FontSize(7); });
        });
    }));

    var baseName = $"invoice-{n:00}-{layout}{(multiPage ? "-multipage" : "")}";
    string fileName;
    if (scanned)
    {
        // Render the first page as a slightly skewed, noisy, compressed "scan".
        var png = pdf.GenerateImages(new ImageGenerationSettings { RasterDpi = 110 }).First();
        fileName = baseName + "-scan.jpg";
        File.WriteAllBytes(Path.Combine(outDir, "invoices", fileName), Scanify(png, rng));
    }
    else
    {
        fileName = baseName + ".pdf";
        pdf.GeneratePdf(Path.Combine(outDir, "invoices", fileName));
    }

    File.WriteAllText(Path.Combine(outDir, "ground-truth", Path.ChangeExtension(fileName, ".json")),
        JsonSerializer.Serialize(truth, new JsonSerializerOptions { WriteIndented = true }));
    manifest.Add(new { file = fileName, layout, multiPage, scanned, lines = truth.Lines.Count });
    Console.WriteLine($"{fileName,-45} {truth.Lines.Count,3} lines  {Money(truth.GrossTotal!.Value),12}");
}

File.WriteAllText(Path.Combine(outDir, "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Wrote {count} invoices to {Path.GetFullPath(outDir)}");

static byte[] Scanify(byte[] png, Random rng)
{
    using var src = SKBitmap.Decode(png);
    var info = new SKImageInfo(src.Width, src.Height);
    using var surface = SKSurface.Create(info);
    var canvas = surface.Canvas;
    canvas.Clear(new SKColor(246, 244, 238));
    canvas.Translate(src.Width / 2f, src.Height / 2f);
    canvas.RotateDegrees((float)(rng.NextDouble() * 2.4 - 1.2));
    canvas.Translate(-src.Width / 2f, -src.Height / 2f);
    using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(0.6f, 0.6f) })
        canvas.DrawBitmap(src, 0, 0, paint);
    using (var speck = new SKPaint { Color = new SKColor(60, 60, 60, 90) })
        for (int i = 0; i < 900; i++)
            canvas.DrawCircle(rng.Next(src.Width), rng.Next(src.Height), (float)rng.NextDouble() * 1.2f, speck);
    using var img = surface.Snapshot();
    using var data = img.Encode(SKEncodedImageFormat.Jpeg, 62);
    return data.ToArray();
}

