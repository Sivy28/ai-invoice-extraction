# Evaluation results

Re-scored 2026-12-19 17:23 · model `claude-opus-5-5` · effort `high` · confidence threshold 0.9 · 30 invoices

| Measure | Result |
|---|---|
| Invoices fully correct (every field and every line) | 30 of 30 (100.0%) |
| Sent straight through (auto-approved) | 27 of 30 (90.0%) |
| Auto-approved but wrong (the number that must stay at zero) | 0 |
| Wrong extractions caught by the review queue | 0 of 0 |
| Failed calls | 0 |
| Average time per invoice | not recorded |
| API cost of the original run | $1.13 (≈ $0.038 per invoice) |

## Field accuracy

| Field | Correct |
|---|---|
| SupplierName | 30/30 (100.0%) |
| SupplierVatNumber | 30/30 (100.0%) |
| InvoiceNumber | 30/30 (100.0%) |
| InvoiceDate | 30/30 (100.0%) |
| DueDate | 30/30 (100.0%) |
| PurchaseOrderNumber | 30/30 (100.0%) |
| NetTotal | 30/30 (100.0%) |
| VatTotal | 30/30 (100.0%) |
| GrossTotal | 30/30 (100.0%) |
| Lines | 30/30 (100.0%) |

## Per invoice

| Invoice | Result | Routed to | Wrong fields | Why it was routed to review |
|---|---|---|---|---|
| invoice-01-classic.pdf | correct | auto |  |  |
| invoice-02-modern.pdf | correct | auto |  |  |
| invoice-03-minimal.pdf | correct | auto |  |  |
| invoice-04-letterhead.pdf | correct | auto |  |  |
| invoice-05-compact.pdf | correct | auto |  |  |
| invoice-06-classic-scan.jpg | correct | auto |  |  |
| invoice-07-modern-scan.jpg | correct | auto |  |  |
| invoice-08-minimal.pdf | correct | auto |  |  |
| invoice-09-letterhead.pdf | correct | review |  | SupplierVatNumber: VAT is charged but no supplier VAT number is shown, so the VAT may not be reclaimable.; flagged: The supplier's VAT registration number is not printed, although the document is headed 'TAX INVOICE' and charges VAT. The VAT may not be reclaimable without a valid VAT number. |
| invoice-10-compact-multipage.pdf | correct | auto |  |  |
| invoice-11-classic.pdf | correct | auto |  |  |
| invoice-12-modern-scan.jpg | correct | auto |  |  |
| invoice-13-minimal.pdf | correct | auto |  |  |
| invoice-14-letterhead-scan.jpg | correct | auto |  |  |
| invoice-15-compact.pdf | correct | auto |  |  |
| invoice-16-classic.pdf | correct | auto |  |  |
| invoice-17-modern.pdf | correct | auto |  |  |
| invoice-18-minimal-scan.jpg | correct | review |  | SupplierVatNumber: VAT is charged but no supplier VAT number is shown, so the VAT may not be reclaimable.; flagged: The invoice charges VAT but does not show the supplier's VAT registration number. |
| invoice-19-letterhead.pdf | correct | auto |  |  |
| invoice-20-compact-multipage.pdf | correct | auto |  |  |
| invoice-21-classic-scan.jpg | correct | auto |  |  |
| invoice-22-modern.pdf | correct | auto |  |  |
| invoice-23-minimal.pdf | correct | auto |  |  |
| invoice-24-letterhead-scan.jpg | correct | auto |  |  |
| invoice-25-compact.pdf | correct | auto |  |  |
| invoice-26-classic.pdf | correct | auto |  |  |
| invoice-27-modern.pdf | correct | review |  | SupplierVatNumber: VAT is charged but no supplier VAT number is shown, so the VAT may not be reclaimable. |
| invoice-28-minimal-scan.jpg | correct | auto |  |  |
| invoice-29-letterhead.pdf | correct | auto |  |  |
| invoice-30-compact-multipage.pdf | correct | auto |  |  |
