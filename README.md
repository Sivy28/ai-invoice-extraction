# AI supplier-invoice extraction with a human review queue

Reads supplier invoices (PDFs and scanned images), extracts the header and every line item with Claude, checks the result with rules that don't trust the model, and either posts the invoice to an accounts payable table automatically or puts it in a review queue for a person to check.

It is built the way the job is built for a real finance team: nothing questionable reaches the ledger without someone looking at it, the same invoice can't be posted twice, and every decision is recorded.

![Review screen: a scanned invoice beside its extracted fields, with the reasons it needs a person](docs/screenshots/review-screen.png)

## Results

All 30 sample invoices, Claude Opus 5.5 at high effort, confidence threshold 0.9 ([full results](results/results.md)):

| Measure | Result |
|---|---|
| Invoices extracted fully correctly (every header field and every line) | **30 of 30** |
| Posted automatically | 27 of 30 |
| Posted automatically but wrong (the number that must stay at zero) | **0** |
| Sent to review | 3, the invoices that charge VAT without showing the supplier's VAT number |
| Average time per invoice | 8.5 s |
| API cost | $1.13 for all 30 (about 3p per invoice) |

These are synthetic invoices, so treat the figures as a demonstration of the method rather than a promise for any particular supplier's paperwork. The evaluator exists so the same measurement can be run on a sample of real invoices before anything goes live.

## What it does

```mermaid
flowchart LR
    A[PDF or scan] --> B[Claude reads the document<br/>structured output: header, lines, per-field confidence]
    B --> C{Checks}
    C -->|arithmetic, dates, VAT number,<br/>required fields, duplicates| D{Any error, any field<br/>under 0.9 confidence,<br/>or a model note?}
    D -->|no| E[Posted automatically]
    D -->|yes| F[Review queue]
    F -->|person corrects and approves| E
    F -->|rejected| G[Rejected]
    E --> H[(Accounts payable tables<br/>invoice header + lines)]
```

**Extraction.** One Claude API call per document with [structured outputs](https://platform.claude.com/docs/en/build-with-claude/structured-outputs), so the reply always matches the C# `ExtractedInvoice` class. Claude reads scanned pages directly, so there is no separate OCR step. Model: Claude Opus 5.5 at high effort, configurable.

**Checks the model can't talk its way past** (`InvoiceValidator`):

- net + VAT = gross, to the penny
- the line totals add up to the net total
- quantity × unit price = line total, on every line
- VAT recalculated from the lines per rate band matches the VAT shown
- dates are real dates; the due date isn't before the invoice date
- the VAT number has a valid UK format, and is present whenever VAT is charged
- supplier, invoice number, date and totals are present
- the same supplier invoice number has not already been posted

**Routing.** An invoice is posted automatically only if every check passes, the model is at least 90% confident of every field it found, and the model left no notes. Everything else goes to the review queue, with the reasons listed and the doubtful fields highlighted next to the original document.

## Running it

Requirements: .NET 10 SDK, and a Claude API account. Sign in once with the Anthropic CLI (`ant auth login`), or set `ANTHROPIC_API_KEY`.

```bash
# 1. Generate the 30 synthetic sample invoices (already in samples/, so this step is optional)
dotnet run --project tools/SampleGenerator -- samples 30 2027

# 2. Measure accuracy against the ground truth (one API call per invoice)
dotnet run --project tools/Evaluate                 # all 30, writes results/results.md
dotnet run --project tools/Evaluate -- --limit 3    # quick check
dotnet run --project tools/Evaluate -- --rescore    # re-check the last run after changing the rules (free)

# 3. Run the review app, then open http://localhost:5184
dotnet run --project src/InvoiceExtraction.Web

# Unit and pipeline tests (no API calls)
dotnet test
```

In the app, choose "Load the 30 sample invoices", or upload your own PDFs, PNGs or JPEGs.

## The sample set

`samples/invoices` holds 30 synthetic UK supplier invoices made by `tools/SampleGenerator`. They use five layouts with different date formats and labels ("Your ref" vs "Purchase order", "Subtotal" vs "Total net"), mixed 20%, 5% and 0% VAT, unit prices to four decimal places, and missing VAT numbers and due dates. Three run to two pages or more, with 40 to 55 lines. Six are skewed, speckled, compressed JPEG "scans". `samples/ground-truth` holds the correct answer for each one.

Every company, address, VAT number and bank detail is randomly generated. None belongs to a real business.

## Project layout

| Path | What it is |
|---|---|
| `src/InvoiceExtraction.Core` | Extraction (`ClaudeInvoiceExtractor`), checks and routing (`InvoiceValidator`), the pipeline, EF Core storage (SQLite here; SQL Server works the same) |
| `src/InvoiceExtraction.Web` | Blazor Server review app: inbox, side-by-side review and correction, posted-invoice ledger |
| `tools/SampleGenerator` | Builds the synthetic invoices and their ground truth |
| `tools/Evaluate` | Scores every extraction field by field and reports how many wrong extractions would have been auto-posted |
| `tests` | Validator, scorer and pipeline tests |

## Adapting it for a real system

- **Destination.** `InvoicePipeline.ToPosted` writes to two SQL tables. For Xero or QuickBooks, replace that step with an API call that creates a draft bill. The review queue stays the same.
- **Threshold.** `Pipeline:ConfidenceThreshold` in `appsettings.json` trades automation against review effort. Tune it on a sample of the client's own invoices with `tools/Evaluate --threshold`.
- **Supplier rules.** Matching suppliers to a supplier master, PO matching and approval limits slot in as extra checks in `InvoiceValidator`.
- **Cost.** `tools/Evaluate` reports the API cost per invoice for the chosen model and effort.
