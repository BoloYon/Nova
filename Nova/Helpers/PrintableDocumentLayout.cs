using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace Nova.Helpers
{
    internal sealed record DocumentCompany(string Name, string Address, string Phone, string Email, string Contact = "");
    internal sealed record DocumentLine(string PartNumber, string Description, int Quantity, decimal UnitPrice);

    internal sealed record PrintableDocument(
        string Kind, string Number, DateTime Date, DateTime? DueDate, string Terms,
        DocumentCompany Business, DocumentCompany Customer, string ShipTo, string Notes,
        decimal Shipping, decimal TaxRate, List<DocumentLine> Lines)
    {
        public string Title => $"{Kind} {Number}".Trim();
    }

    internal static class PrintableDocumentLayout
    {
        public static string Build(PrintableDocument document)
        {
            decimal subtotal = document.Lines.Sum(line => line.Quantity * line.UnitPrice);
            decimal tax = subtotal * (document.TaxRate / 100);
            decimal total = subtotal + tax + document.Shipping;

            StringBuilder html = new StringBuilder();
            html.Append($$"""
                <!doctype html>
                <html lang="en">
                <head>
                    <meta charset="utf-8">
                    <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
                    <title>{{Text(document.Title)}}</title>
                    <style>
                        @page { size: letter; margin: 0.55in; }
                        * { box-sizing: border-box; }
                        body { margin: 0; color: #20242b; background: white; font: 10pt/1.35 "Segoe UI", Arial, sans-serif; }
                        main { max-width: 8in; margin: 0 auto; }
                        header { display: grid; grid-template-columns: 3fr 2fr; gap: 24px; border-bottom: 2px solid #33435b; padding-bottom: 15px; }
                        h1, h2, p, dl, dd { margin: 0; }
                        h1 { font-size: 26pt; line-height: 1.1; color: #202c3e; overflow-wrap: anywhere; }
                        h2 { font-size: 10pt; color: #33435b; margin-bottom: 4px; }
                        .business { font-size: 15pt; font-weight: 650; margin-bottom: 4px; }
                        .multiline { white-space: pre-wrap; overflow-wrap: anywhere; }
                        .metadata { margin-top: 7px; }
                        .metadata div { display: flex; justify-content: space-between; gap: 8px; }
                        .metadata dd { text-align: right; overflow-wrap: anywhere; }
                        .contacts { display: grid; grid-template-columns: 1fr 1fr; gap: 20px; margin: 15px 0; }
                        .contacts section { border: 1px solid #cbd2dc; padding: 9px 11px; }
                        table { width: 100%; border-collapse: collapse; table-layout: fixed; }
                        thead { display: table-header-group; }
                        th, td { padding: 5px 6px; text-align: left; border-bottom: 1px solid #cbd2dc; overflow-wrap: anywhere; }
                        th { background: #e9edf3; color: #26364a; font-size: 10pt; }
                        tr { break-inside: avoid; }
                        .number { text-align: right; font-variant-numeric: tabular-nums; }
                        .totals { width: 43%; min-width: 200px; margin: 16px 0 0 auto; break-inside: avoid; }
                        .totals div { display: flex; justify-content: space-between; gap: 10px; padding: 4px 0; }
                        .total { border-top: 2px solid #33435b; margin-top: 4px; font-weight: 700; }
                        .closing { break-inside: avoid; }
                        .notes { border-top: 1px solid #cbd2dc; margin-top: 18px; padding-top: 8px; }
                        @media screen { main { padding: 28px; } }
                        @media print { body { print-color-adjust: exact; -webkit-print-color-adjust: exact; } }
                    </style>
                </head>
                <body><main>
                    <header>
                        <div>
                            <p class="business multiline">{{Text(document.Business.Name)}}</p>
                            {{Contact(document.Business)}}
                        </div>
                        <div>
                            <h1>{{Text(document.Kind)}}</h1>
                            <dl class="metadata">
                                {{Detail("Number", document.Number)}}
                                {{Detail("Date", document.Date.ToString("d"))}}
                                {{Detail("Due date", document.DueDate?.ToString("d"))}}
                                {{Detail("Terms", document.Terms)}}
                            </dl>
                        </div>
                    </header>
                    <div class="contacts">
                        <section><h2>Bill to</h2><strong class="multiline">{{Text(document.Customer.Name)}}</strong>{{Contact(document.Customer)}}</section>
                        <section><h2>Ship to</h2><p class="multiline">{{Text(document.ShipTo)}}</p></section>
                    </div>
                    <table aria-label="Line items">
                        <colgroup><col style="width:18%"><col style="width:36%"><col style="width:10%"><col style="width:18%"><col style="width:18%"></colgroup>
                        <thead><tr><th scope="col">Part</th><th scope="col">Description</th><th scope="col" class="number">Qty</th><th scope="col" class="number">Unit price</th><th scope="col" class="number">Amount</th></tr></thead>
                        <tbody>
                """);

            foreach (DocumentLine line in document.Lines)
            {
                html.Append($$"""
                    <tr><td>{{Text(line.PartNumber)}}</td><td class="multiline">{{Text(line.Description)}}</td>
                    <td class="number">{{Text(line.Quantity.ToString())}}</td>
                    <td class="number">{{Text(line.UnitPrice.ToString("C"))}}</td>
                    <td class="number">{{Text((line.Quantity * line.UnitPrice).ToString("C"))}}</td></tr>
                    """);
            }

            html.Append($$"""
                        </tbody>
                    </table>
                    <div class="closing"><dl class="totals">
                        {{Detail("Subtotal", subtotal.ToString("C"))}}
                        {{Detail("Shipping", document.Shipping.ToString("C"))}}
                        {{Detail($"Sales tax ({document.TaxRate:0.##}%)", tax.ToString("C"))}}
                        <div class="total"><dt>Total</dt><dd>{{Text(total.ToString("C"))}}</dd></div>
                    </dl>
                """);

            if (!string.IsNullOrWhiteSpace(document.Notes))
            {
                html.Append($"""<section class="notes"><h2>Notes</h2><p class="multiline">{Text(document.Notes)}</p></section>""");
            }

            return html.Append("</div></main></body></html>").ToString();
        }

        private static string Contact(DocumentCompany company)
        {
            string details = string.Join("\n", new[] { company.Contact, company.Address, company.Phone, company.Email }
                .Where(value => !string.IsNullOrWhiteSpace(value)));

            return $"<p class=\"multiline\">{Text(details)}</p>";
        }

        private static string Detail(string label, string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? "" : $"<div><dt>{Text(label)}</dt><dd>{Text(value)}</dd></div>";
        }

        private static string Text(string value)
        {
            return WebUtility.HtmlEncode(value);
        }
    }
}
