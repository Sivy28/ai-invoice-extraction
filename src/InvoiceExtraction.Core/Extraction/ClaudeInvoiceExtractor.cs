using Anthropic;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;
using InvoiceExtraction.Core.Model;

namespace InvoiceExtraction.Core.Extraction;

public record ExtractionOptions
{
    public string Model { get; init; } = "claude-opus-5-5";
    /// <summary>low | medium | high. Claude Opus 5.5 defaults to medium; invoices reward a careful read.</summary>
    public string Effort { get; init; } = "high";
    public int MaxTokens { get; init; } = 16000;
}

public record ExtractionResult(ExtractedInvoice Invoice, string ModelUsed, long InputTokens, long OutputTokens, TimeSpan Duration);

public class ExtractionFailedException(string message) : Exception(message);

public interface IInvoiceExtractor
{
    Task<ExtractionResult> ExtractAsync(byte[] document, string fileName, CancellationToken ct = default);
}

/// <summary>
/// Sends one document (PDF, PNG or JPEG) to Claude and gets back an <see cref="ExtractedInvoice"/>
/// using structured outputs, so the reply always matches the schema.
/// Claude reads scanned pages directly, so no separate OCR step is needed.
/// </summary>
public class ClaudeInvoiceExtractor(AnthropicClient client, ExtractionOptions? options = null) : IInvoiceExtractor
{
    private readonly ExtractionOptions _options = options ?? new();

    private const string Instructions = """
        You extract data from a supplier invoice for an accounts payable system.

        Fields:
        - supplierName: the supplier that issued the invoice (not the customer it is addressed to).
        - supplierVatNumber: the supplier's VAT registration number exactly as printed, e.g. GB123456789.
        - invoiceNumber, purchaseOrderNumber: exactly as printed. A "your ref" or "PO" value is the purchase order number.
        - lines: every line item in printed order, with quantity, unit price, VAT rate as a percentage (20 for 20%)
          and the line's net amount.
        - netTotal, vatTotal, grossTotal: the totals printed on the invoice.
        - currency: ISO 4217 code, e.g. GBP.

        Rules:
        - Copy values exactly as printed. Do not correct, guess or calculate values that are not on the document;
          leave a field out when the document does not show it.
        - Dates must be ISO yyyy-MM-dd. UK invoices write dates day-first (03/04/2026 is 3 April 2026).
        - Amounts are plain numbers without currency symbols or thousands separators.
        - Include every line item from every page. Do not include subtotal, VAT or total rows as line items.
        - Confidence is how sure you are that you read each field correctly from the document: 0.95 or above for
          clear printed text, lower for blurred, handwritten, ambiguous or partly hidden values.
        - reviewReasons: only problems that mean the extracted data might be wrong or the invoice should not be
          paid without a person checking it. For example: text you could not read with certainty, a handwritten
          or crossed-out amount, printed totals that do not reconcile with the lines, a value you had to infer,
          conflicting values, a missing page, or a document that is not an invoice (a credit note, statement or
          quote). Leave it empty when every value was read clearly, even if the invoice has unusual but valid
          content such as 0% VAT lines or repeated descriptions.
        - notes: optional, brief remarks that need no action. Do not confirm that totals reconcile; that is
          checked separately.
        """;

    public async Task<ExtractionResult> ExtractAsync(byte[] document, string fileName, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var parameters = new MessageCreateParams
        {
            Model = _options.Model,
            MaxTokens = _options.MaxTokens,
            Betas = ["server-side-fallback-2026-07-01"],
            // If a safety classifier declines, the API retries on its recommended fallback model in the same call.
            Fallbacks = new Default(),
            OutputConfig = new BetaOutputConfig
            {
                Effort = _options.Effort switch { "low" => Effort.Low, "medium" => Effort.Medium, _ => Effort.High },
                Format = StructuredOutput.CreateBetaJsonFormat<ExtractedInvoice>(),
            },
            Messages =
            [
                new BetaUserMessageParam
                {
                    Content = new List<BetaContentBlockParam>
                    {
                        DocumentBlock(document, fileName),
                        new BetaTextBlockParam { Text = Instructions },
                    },
                },
            ],
        };

        BetaMessage response = await client.Beta.Messages.Create(parameters, ct);

        if (response.StopReason != "end_turn")
            throw new ExtractionFailedException($"Extraction stopped early ({response.StopReason?.Raw()}) for {fileName}.");

        var text = string.Concat(response.Content.Select(b => b.TryPickText(out var t) ? t!.Text : ""));
        ExtractedInvoice invoice = StructuredOutput.Parse<ExtractedInvoice>(text)
            ?? throw new ExtractionFailedException($"Could not parse the model's reply for {fileName}.");

        return new ExtractionResult(invoice, response.Model.Raw(), response.Usage.InputTokens, response.Usage.OutputTokens, DateTime.UtcNow - started);
    }

    private static BetaContentBlockParam DocumentBlock(byte[] bytes, string fileName)
    {
        var data = Convert.ToBase64String(bytes);
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => new BetaRequestDocumentBlock { Source = new BetaBase64PdfSource { Data = data } },
            ".png" => new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = data, MediaType = MediaType.ImagePng } },
            ".jpg" or ".jpeg" => new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = data, MediaType = MediaType.ImageJpeg } },
            var ext => throw new NotSupportedException($"Unsupported file type '{ext}'. Use PDF, PNG or JPEG."),
        };
    }
}
