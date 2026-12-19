// Runs every sample invoice through the extractor and scores it against the ground truth.
//
//   dotnet run --project tools/Evaluate                       # all samples, writes results/
//   dotnet run --project tools/Evaluate -- --limit 3          # quick check on 3 invoices
//   dotnet run --project tools/Evaluate -- --schema           # print the JSON schema sent to Claude (no API call)
//   dotnet run --project tools/Evaluate -- --max-cost 2       # stop starting new calls once $2 has been spent (default $5)
//   dotnet run --project tools/Evaluate -- --rescore          # re-check and re-score the last run's extractions (no API call)
//
// Each run calls the Claude API once per invoice and is billed to your Anthropic account.

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Helpers;
using InvoiceExtraction.Core.Evaluation;
using InvoiceExtraction.Core.Extraction;
using InvoiceExtraction.Core.Model;
using InvoiceExtraction.Core.Validation;

string Arg(string name, string fallback) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }

if (args.Contains("--schema"))
{
    Console.WriteLine(JsonSerializer.Serialize(StructuredOutput.CreateBetaJsonFormat<ExtractedInvoice>(), new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}

var samples = Arg("--samples", "samples");
var outDir = Arg("--out", "results");
var limit = int.Parse(Arg("--limit", "1000"));
var threshold = double.Parse(Arg("--threshold", "0.9"));
var maxCost = decimal.Parse(Arg("--max-cost", "5"), System.Globalization.CultureInfo.InvariantCulture);
decimal spent = 0; int skipped = 0;
// Claude Opus 5.5 list price: $4 per million input tokens, $20 per million output tokens.
static decimal CostOf(long input, long output) => input / 1e6m * 4m + output / 1e6m * 20m;
var options = new ExtractionOptions { Model = Arg("--model", "claude-opus-5-5"), Effort = Arg("--effort", "high") };

if (options.Model != "claude-opus-5-5") Console.WriteLine("Note: the cost figures assume Claude Opus 5.5 prices.");
var files = Directory.GetFiles(Path.Combine(samples, "invoices")).OrderBy(f => f).Take(limit).ToList();
if (files.Count == 0) { Console.Error.WriteLine($"No invoices in {samples}/invoices. Run tools/SampleGenerator first."); return 1; }

var rescore = args.Contains("--rescore");
Dictionary<string, ExtractionResult> previous = [];
if (rescore)
{
    // Reuse the extractions saved by the last run, so changes to the checks can be measured for free.
    using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outDir, "results.json")));
    foreach (var e in doc.RootElement.EnumerateArray())
    {
        if (e.GetProperty("extracted").ValueKind == JsonValueKind.Null) continue;
        var invoice = e.GetProperty("extracted").Deserialize<ExtractedInvoice>()!;
        var seconds = e.TryGetProperty("durationSeconds", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0;
        previous[e.GetProperty("File").GetString()!] = new(invoice, e.GetProperty("model").GetString()!,
            e.GetProperty("InputTokens").GetInt64(), e.GetProperty("OutputTokens").GetInt64(), TimeSpan.FromSeconds(seconds));
    }
    files = files.Where(f => previous.ContainsKey(Path.GetFileName(f))).ToList();
    Console.WriteLine($"Re-scoring {files.Count} saved extractions; no API calls.");
}

var extractor = rescore ? null : new ClaudeInvoiceExtractor(new AnthropicClient(), options);
var rows = new List<Row>();
var gate = new SemaphoreSlim(4);
var total = Stopwatch.StartNew();

await Task.WhenAll(files.Select(async file =>
{
    await gate.WaitAsync();
    try
    {
        var name = Path.GetFileName(file);
        lock (rows)
            if (spent >= maxCost) { skipped++; Console.WriteLine($"SKIP {name}: budget of ${maxCost} reached"); return; }
        var truth = JsonSerializer.Deserialize<ExtractedInvoice>(File.ReadAllText(Path.Combine(samples, "ground-truth", Path.ChangeExtension(name, ".json"))))!;
        try
        {
            var r = rescore ? previous[name] : await extractor!.ExtractAsync(File.ReadAllBytes(file), name);
            lock (rows) spent += CostOf(r.InputTokens, r.OutputTokens);
            var score = Scorer.Score(name, truth, r.Invoice);
            var assessment = InvoiceValidator.Assess(r.Invoice, threshold);
            lock (rows) rows.Add(new Row(name, score, assessment, r, null));
            Console.WriteLine($"{(score.AllCorrect ? "OK  " : "MISS")} {assessment.Decision,-12} {name}");
        }
        catch (Exception ex)
        {
            lock (rows) rows.Add(new Row(name, null, null, null, ex.Message));
            Console.WriteLine($"FAIL {name}: {ex.Message}");
        }
    }
    finally { gate.Release(); }
}));
total.Stop();

rows = rows.OrderBy(r => r.File).ToList();
var ok = rows.Where(r => r.Score is not null).ToList();
var fields = ok.SelectMany(r => r.Score!.Fields).GroupBy(f => f.Field)
    .Select(g => (Field: g.Key, Correct: g.Count(f => f.Correct), Total: g.Count())).ToList();
int auto = ok.Count(r => r.Assessment!.Decision == ReviewDecision.AutoApprove);
int autoWrong = ok.Count(r => r.Assessment!.Decision == ReviewDecision.AutoApprove && !r.Score!.AllCorrect);
int reviewWrong = ok.Count(r => r.Assessment!.Decision == ReviewDecision.NeedsReview && !r.Score!.AllCorrect);
long inTok = ok.Sum(r => r.Result!.InputTokens), outTok = ok.Sum(r => r.Result!.OutputTokens);
var cost = CostOf(inTok, outTok);
string Pct(int a, int b) => b == 0 ? "n/a" : $"{100.0 * a / b:0.0}%";

var md = new StringBuilder();
md.AppendLine($"# Evaluation results");
md.AppendLine();
md.AppendLine($"{(rescore ? "Re-scored" : "Run")} {DateTime.Now:yyyy-MM-dd HH:mm} · model `{options.Model}` · effort `{options.Effort}` · confidence threshold {threshold} · {rows.Count} invoices");
md.AppendLine();
md.AppendLine("| Measure | Result |");
md.AppendLine("|---|---|");
md.AppendLine($"| Invoices fully correct (every field and every line) | {ok.Count(r => r.Score!.AllCorrect)} of {rows.Count} ({Pct(ok.Count(r => r.Score!.AllCorrect), rows.Count)}) |");
md.AppendLine($"| Sent straight through (auto-approved) | {auto} of {ok.Count} ({Pct(auto, ok.Count)}) |");
md.AppendLine($"| Auto-approved but wrong (the number that must stay at zero) | {autoWrong} |");
md.AppendLine($"| Wrong extractions caught by the review queue | {reviewWrong} of {reviewWrong + autoWrong} |");
md.AppendLine($"| Failed calls | {rows.Count(r => r.Error is not null)} |");
if (skipped > 0) md.AppendLine($"| Skipped: budget of ${maxCost} reached | {skipped} |");
var avgSeconds = ok.Count == 0 ? 0 : ok.Average(r => r.Result!.Duration.TotalSeconds);
md.AppendLine($"| Average time per invoice | {(avgSeconds > 0 ? $"{avgSeconds:0.0} s" : "not recorded")} |");
md.AppendLine($"| API cost{(rescore ? " of the original run" : " for the run")} | ${cost:0.00} (≈ ${(ok.Count == 0 ? 0 : cost / ok.Count):0.000} per invoice) |");
md.AppendLine();
md.AppendLine("## Field accuracy");
md.AppendLine();
md.AppendLine("| Field | Correct |");
md.AppendLine("|---|---|");
foreach (var f in fields) md.AppendLine($"| {f.Field} | {f.Correct}/{f.Total} ({Pct(f.Correct, f.Total)}) |");
md.AppendLine();
md.AppendLine("## Per invoice");
md.AppendLine();
md.AppendLine("| Invoice | Result | Routed to | Wrong fields | Why it was routed to review |");
md.AppendLine("|---|---|---|---|---|");
foreach (var r in rows)
{
    if (r.Error is not null) { md.AppendLine($"| {r.File} | failed | | | {r.Error} |"); continue; }
    var wrong = string.Join(", ", r.Score!.Fields.Where(f => !f.Correct).Select(f => $"{f.Field} (got {f.Actual ?? "null"}, expected {f.Expected ?? "null"})"));
    var why = r.Assessment!.Decision == ReviewDecision.AutoApprove ? "" :
        string.Join("; ", r.Assessment.Issues.Select(i => $"{i.Field}: {i.Message}").Concat(r.Assessment.LowConfidenceFields.Select(f => $"low confidence: {f}")).Concat(r.Result!.Invoice.ReviewReasons.Select(n => $"flagged: {n}")));
    md.AppendLine($"| {r.File} | {(r.Score.AllCorrect ? "correct" : "wrong")} | {(r.Assessment.Decision == ReviewDecision.AutoApprove ? "auto" : "review")} | {wrong.Replace("|", "/")} | {why.Replace("|", "/")} |");
}

Directory.CreateDirectory(outDir);
File.WriteAllText(Path.Combine(outDir, "results.md"), md.ToString());
File.WriteAllText(Path.Combine(outDir, "results.json"), JsonSerializer.Serialize(rows.Select(r => new
{
    r.File, r.Error, correct = r.Score?.AllCorrect, decision = r.Assessment?.Decision.ToString(),
    wrongFields = r.Score?.Fields.Where(f => !f.Correct), issues = r.Assessment?.Issues, lowConfidence = r.Assessment?.LowConfidenceFields,
    extracted = r.Result?.Invoice, model = r.Result?.ModelUsed, r.Result?.InputTokens, r.Result?.OutputTokens, durationSeconds = r.Result?.Duration.TotalSeconds,
}), new JsonSerializerOptions { WriteIndented = true }));

Console.WriteLine();
Console.WriteLine(md.ToString().Split("## Per invoice")[0]);
Console.WriteLine($"Wrote {Path.GetFullPath(Path.Combine(outDir, "results.md"))} in {total.Elapsed.TotalSeconds:0}s");
return 0;

record Row(string File, DocumentScore? Score, ReviewAssessment? Assessment, ExtractionResult? Result, string? Error);
