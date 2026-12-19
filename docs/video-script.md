# Demo video script (about 2 minutes)

**Audience:** a finance manager or business owner on Upwork who has a pile of supplier invoices and is weighing up whether to hire you. They care about three things: does it save time, can it be trusted with money, and does this person know what they're doing. Talk to them, not to developers.

**Before you record**
- Run the real evaluation first, so the inbox holds real results and the numbers you quote are true.
- Start the app with an empty database (delete `src/InvoiceExtraction.Web/invoices.db`), then press "Load the 30 sample invoices" and let it finish *before* recording, or record it and speed that part up.
- Have the **Gross total** error ready: pick a "Needs review" invoice whose reason is a total that doesn't add up. If none came out that way, use one flagged for low confidence and show that instead.
- Browser zoom at 110–125%, notifications off, other tabs closed.
- Tools: Windows Snipping Tool (screen recording) or OBS, plus any USB headset microphone. Speak slower than feels natural.
- Fill in the bracketed numbers from `results/results.md`.

---

## 0:00–0:15 · The problem (inbox page, empty or just loaded)

> "If your team types supplier invoices into Xero, QuickBooks or your own system, this is for you. I'll show you how I automate that safely: the AI reads the invoice, and anything it isn't sure of goes to a person before it touches your accounts."

## 0:15–0:40 · It runs (press "Load the 30 sample invoices", or show the finished inbox)

> "Here are 30 supplier invoices: five different layouts, some running to several pages with fifty lines, and six that are poor-quality scans. Claude reads each one: supplier, VAT number, dates, PO number and every line item."

Point at the four figures at the top.

> "[X] were posted automatically. [Y] are waiting for a person, and each one says why."

## 0:40–1:15 · Review queue (open the invoice with the wrong total)

> "This is the important part. Every invoice is checked with plain arithmetic, not AI: do the lines add up to the net, does net plus VAT equal the gross, is the VAT right for each rate, has this invoice already been posted. Here the totals don't add up, so it can't post."

Click **Approve and post** and show it refusing.

> "It won't let anything post until the numbers reconcile. The original document is on the left, so the reviewer checks it, corrects the figure…"

Correct the field and approve.

> "…and it's posted."

## 1:15–1:30 · The result (Posted to ledger page)

> "This is what reaches your accounts system: one header and the line items for every invoice. Here it's a SQL table. For a client, this step creates draft bills in Xero or QuickBooks, or writes to your own database."

## 1:30–1:50 · Proof (README results table on GitHub, or `results/results.md`)

> "I measured it against the correct answers for all 30 invoices. [Z] of 30 were extracted perfectly, and the number of wrong invoices that would have been posted without a human seeing them is [zero]. That second number is the one I design for. Each invoice cost about [N] pence to read."

## 1:50–2:00 · Close (back to the inbox, or your Upwork profile)

> "If you'd like this on your own invoices, send me a few samples and I'll tell you what accuracy to expect before you commit to anything."

---

**Keep it honest:** quote only numbers from your own evaluation run, and say the sample invoices are synthetic if anyone asks. Clients trust a measured 27 out of 30 more than a vague "99% accurate".
