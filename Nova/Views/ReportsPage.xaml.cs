using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Nova.Data;
using Nova.Data.Models;
using Nova.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nova.Views
{
    public sealed partial class ReportsPage : Page
    {
        private enum ReportType
        {
            InvoiceActivity,
            OpenInvoices,
            PartCosts
        }

        private ReportType _selectedReport = ReportType.InvoiceActivity;
        private bool _pageReady;

        private readonly SolidColorBrush _muted = NovaAppearance.Brush("Muted");
        private readonly SolidColorBrush _lavender = NovaAppearance.Brush("AccentText");
        private readonly SolidColorBrush _line = NovaAppearance.Brush("Border");

        public ReportsPage()
        {
            InitializeComponent();
            NovaReportRange range = NovaAppearance.Preferences.DefaultReportRange;
            DateRangeComboBox.SelectedIndex = Enum.IsDefined(range) ? (int)range : 0;
        }

        //EVENT HANDLERS
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _pageReady = true;
            ShowReport();
        }

        private void DateRange_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pageReady)
            {
                ShowReport();
            }
        }

        private void ReportTab_Click(object sender, RoutedEventArgs e)
        {
            Button tab = (Button)sender;
            _selectedReport = tab == CostsTab ? ReportType.PartCosts
                : tab == OpenTab ? ReportType.OpenInvoices
                : ReportType.InvoiceActivity;

            ShowReport();
        }

        //HELPER FUNCTIONS
        private void ShowReport()
        {
            SetReportTab(ActivityTab, _selectedReport == ReportType.InvoiceActivity);
            SetReportTab(OpenTab, _selectedReport == ReportType.OpenInvoices);
            SetReportTab(CostsTab, _selectedReport == ReportType.PartCosts);

            ReportRows.Children.Clear();
            ReportSummary.Children.Clear();
            ReportSummary.ColumnDefinitions.Clear();
            ReportEmptyText.Visibility = Visibility.Collapsed;

            DateTime today = DateTime.Today;
            ComboBoxItem? range = DateRangeComboBox.SelectedItem as ComboBoxItem;
            DateTime? start = int.TryParse(range?.Tag?.ToString(), out int days) ? today.AddDays(1 - days) : null;
            DateTime? end = start.HasValue ? today.AddDays(1) : null;

            try
            {
                using NovaDbContext context = new NovaDbContext();

                //Open the existing database in read-only mode for reports
                SqliteConnectionStringBuilder connection = new SqliteConnectionStringBuilder(context.Database.GetConnectionString()!)
                {
                    Mode = SqliteOpenMode.ReadOnly
                };
                context.Database.SetConnectionString(connection.ToString());

                if (_selectedReport == ReportType.PartCosts)
                {
                    ShowPartCosts(context, start, end);
                }
                else
                {
                    ShowInvoices(context, start, end);
                }

                if (ReportRows.Children.Count == 0)
                {
                    ReportEmptyText.Text = "No records in this date range.";
                    ReportEmptyText.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex) when (ex is SqliteException || ex is InvalidOperationException)
            {
                ReportTitle.Text = "Report unavailable";
                ReportDescription.Text = "";
                ReportColumns.Children.Clear();
                ReportEmptyText.Text = "Nova could not load this report.";
                ReportEmptyText.Visibility = Visibility.Visible;
            }
        }

        private void ShowInvoices(NovaDbContext context, DateTime? start, DateTime? end)
        {
            IQueryable<Invoice> query = context.Invoices.AsNoTracking()
                    .Where(i => i.Status == "Sent" || i.Status == "Overdue" || i.Status == "Paid");

            if (start.HasValue && end.HasValue)
            {
                query = query.Where(i => i.Date >= start.Value && i.Date < end.Value);
            }

            //Calculate money in decimal using the same formula as the invoice page
            DateTime today = DateTime.Today;
            var invoices = query.Include(i => i.Customer).Include(i => i.Items)
                    .ToList()
                    .Select(i => new { Invoice = i, Total = GetInvoiceTotal(i), Status = InvoiceFollowUpHelper.EffectiveStatus(i, today) })
                    .ToList();

            var open = invoices.Where(i => i.Status != "Paid").ToList();
            decimal openTotal = open.Sum(i => i.Total);

            if (_selectedReport == ReportType.OpenInvoices)
            {
                SetReportHeader("Open invoices", "Overdue invoices first. Date range uses the invoice date.", "Invoice", "Status and follow-up", "Amount");
                AddSummary("Open balance", openTotal.ToString("C"));
                AddSummary("Overdue balance", open.Where(i => i.Status == "Overdue").Sum(i => i.Total).ToString("C"));
                AddSummary("Open invoices", open.Count.ToString());

                foreach (var row in open.OrderByDescending(i => i.Status == "Overdue")
                        .ThenBy(i => i.Invoice.Date).ThenBy(i => i.Invoice.Id))
                {
                    AddReportRow(row.Invoice.InvoiceNumber, FormatCustomerContact(row.Invoice.Customer.Name, row.Invoice.Customer.Phone),
                        row.Status, InvoiceFollowUpHelper.DueText(row.Invoice, today) + "\n" +
                        InvoiceFollowUpHelper.LastFollowUpText(row.Invoice.LastFollowUpDate), row.Total.ToString("C"),
                        row.Status == "Overdue");
                }

                return;
            }

            SetReportHeader("Invoices by customer", "Saved invoices with a status of Sent, Overdue, or Paid", "Customer", "Invoices", "Invoiced");
            AddSummary("Invoiced", invoices.Sum(i => i.Total).ToString("C"));
            AddSummary("Marked paid", invoices.Where(i => i.Status == "Paid").Sum(i => i.Total).ToString("C"));
            AddSummary("Open balance", openTotal.ToString("C"));

            var customers = invoices.GroupBy(i => new { i.Invoice.CustomerId, i.Invoice.Customer.Name })
                    .Select(g => new { g.Key.Name, Count = g.Count(), Total = g.Sum(i => i.Total) })
                    .OrderByDescending(g => g.Total).ThenBy(g => g.Name);

            foreach (var customer in customers)
            {
                AddReportRow(customer.Name, "", customer.Count.ToString(), "", customer.Total.ToString("C"));
            }
        }

        private void ShowPartCosts(NovaDbContext context, DateTime? start, DateTime? end)
        {
            IQueryable<Price> query = context.Prices.AsNoTracking()
                    .Where(p => p.PartCompany.RelationshipType == "Vendor" || p.PartCompany.RelationshipType == "Both");

            if (start.HasValue && end.HasValue)
            {
                DateTime firstMonth = new DateTime(start.Value.Year, start.Value.Month, 1);
                query = query.Where(p => p.Date < end.Value &&
                    (p.Date >= start.Value || (!p.HasExactDate && p.Date >= firstMonth)));
            }

            List<Price> prices = query.Include(p => p.PartCompany).ThenInclude(link => link.Part)
                    .Include(p => p.PartCompany).ThenInclude(link => link.Company)
                    .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
                    .ToList();

            SetReportHeader("Vendor cost history", "Recorded unit prices on vendor and shared customer/vendor links", "Part", "Vendor", "Unit cost");
            AddSummary("Total cost entries", prices.Count.ToString());
            AddSummary("Unique parts", prices.Select(p => p.PartCompany.PartId).Distinct().Count().ToString());

            foreach (Price price in prices)
            {
                PartCompany link = price.PartCompany;
                string date = price.HasExactDate ? price.Date.ToShortDateString() : price.Date.ToString("MMM yyyy");
                AddReportRow(link.Part.PartName, link.Part.PrimaryPartNumber,
                    link.Company.Name, date, price.Amount.ToString("C"));
            }
        }

        private static string FormatCustomerContact(string name, string phone)
        {
            return string.IsNullOrWhiteSpace(phone) ? name : $"{name} · {phone.Trim()}";
        }

        private static decimal GetInvoiceTotal(Invoice inv)
        {
            decimal subtotal = inv.Items.Sum(i => i.Quantity * i.UnitPrice);
            return subtotal + (subtotal * (inv.SalesTaxRate / 100)) + inv.ShippingCost;
        }

        private void SetReportTab(Button tab, bool selected)
        {
            tab.Background = selected ? NovaAppearance.Brush("Hover") : new SolidColorBrush(Colors.Transparent);
            tab.BorderBrush = selected ? _lavender : new SolidColorBrush(Colors.Transparent);
            tab.Foreground = selected ? _lavender : _muted;
        }

        private void SetReportHeader(string title, string description, string first, string second, string third)
        {
            ReportTitle.Text = title;
            ReportDescription.Text = description;
            ReportColumns.Children.Clear();
            FillReportGrid(ReportColumns, MakeText(first, _muted), MakeText(second, _muted), MakeText(third, _muted));
        }

        private void AddSummary(string label, string value)
        {
            int column = ReportSummary.ColumnDefinitions.Count;
            ReportSummary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock amount = MakeText(value);
            amount.FontSize = NovaAppearance.TextSize(21);
            amount.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

            Border card = new Border
            {
                Background = NovaAppearance.Brush("Surface"),
                BorderBrush = _line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12),
                Child = new StackPanel { Spacing = 4, Children = { MakeText(label, _muted), amount } }
            };

            Grid.SetColumn(card, column);
            ReportSummary.Children.Add(card);
        }

        private void AddReportRow(string first, string firstDetail, string second, string secondDetail, string total, bool overdue = false)
        {
            Grid row = new Grid { Padding = new Thickness(12, 10, 12, 10) };
            TextBlock amount = MakeText(total);
            amount.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

            Brush? statusColor = overdue ? NovaAppearance.Brush("Danger") : null;
            FillReportGrid(row, MakeCell(first, firstDetail), MakeCell(second, secondDetail, statusColor), amount);

            ReportRows.Children.Add(new Border
            {
                BorderBrush = _line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = row
            });
        }

        private static void FillReportGrid(Grid grid, FrameworkElement first, FrameworkElement second, TextBlock third)
        {
            grid.ColumnDefinitions.Clear();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
            grid.ColumnSpacing = 8;

            third.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(second, 1);
            Grid.SetColumn(third, 2);
            grid.Children.Add(first);
            grid.Children.Add(second);
            grid.Children.Add(third);
        }

        private StackPanel MakeCell(string text, string detail, Brush? foreground = null)
        {
            StackPanel cell = new StackPanel { Spacing = 3 };
            cell.Children.Add(MakeText(text, foreground));

            if (!string.IsNullOrWhiteSpace(detail))
            {
                TextBlock secondary = MakeText(detail, _muted);
                secondary.FontSize = NovaAppearance.TextSize(12);
                cell.Children.Add(secondary);
            }

            return cell;
        }

        private static TextBlock MakeText(string text, Brush? foreground = null)
        {
            TextBlock label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };

            if (foreground != null)
            {
                label.Foreground = foreground;
            }

            return label;
        }
    }
}
