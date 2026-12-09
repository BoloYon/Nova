using Nova.Data.Models;
using System;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace Nova.Helpers
{
    internal static class InvoiceFollowUpHelper
    {
        public static DateTime? SuggestDueDate(DateTime invoiceDate, string terms)
        {
            Match net = Regex.Match(terms.Trim(), @"^Net\s+(\d{1,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (net.Success && int.TryParse(net.Groups[1].Value, out int days) &&
                invoiceDate.Date <= DateTime.MaxValue.Date.AddDays(-days))
            {
                return invoiceDate.Date.AddDays(days);
            }

            return null;
        }

        public static bool IsAutomaticallyOverdue(string status, DateTime? dueDate, DateTime today)
        {
            return status == "Sent" && dueDate.HasValue && dueDate.Value < today.Date;
        }

        public static string EffectiveStatus(Invoice invoice, DateTime today)
        {
            return IsAutomaticallyOverdue(invoice.Status, invoice.DueDate, today) ? "Overdue" : invoice.Status;
        }

        //Use the same cutoff in the database query for the Home preview
        public static Expression<Func<Invoice, bool>> OverdueOn(DateTime today)
        {
            DateTime cutoff = today.Date;
            return i => i.Status == "Overdue" || (i.Status == "Sent" && i.DueDate < cutoff);
        }

        public static string DueText(Invoice invoice, DateTime today)
        {
            if (invoice.DueDate is not DateTime due)
            {
                return "No due date";
            }

            int daysLate = (today.Date - due.Date).Days;
            if (daysLate > 0 && (invoice.Status == "Sent" || invoice.Status == "Overdue"))
            {
                return $"Due {due:d} · {daysLate} {(daysLate == 1 ? "day" : "days")} late";
            }

            return $"Due {due:d}";
        }

        public static string LastFollowUpText(DateTime? date)
        {
            return date.HasValue ? $"Last follow-up: {date.Value:d}" : "No follow-up logged";
        }
    }
}
