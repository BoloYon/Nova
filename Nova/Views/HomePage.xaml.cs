using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Nova.Data.Models;
using Nova.Data;
using Nova.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Nova.Views
{

    public sealed partial class HomePage : Page
    {
        public HomePage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            PopulateRecentInvoiceList();
            PopulateRecentProFormaList();
            PopulateFollowUpInvoiceList();
            PopulateDraftInvoiceList();
        }

        //STATE VARIABLES
        private bool _showAllFollowUpInvoices = false;

        //EVENT HANDLERS

        private void HomeLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool wide = e.NewSize.Width >= 780;

            //Use the space available beside the sidebar
            RecentColumn.Width = wide ? new GridLength(340) : new GridLength(1, GridUnitType.Star);
            FollowUpColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetRow(FollowUpPanel, wide ? 1 : 2);
            Grid.SetColumn(FollowUpPanel, wide ? 1 : 0);
            Grid.SetRow(NewInvoiceShortcut, wide ? 0 : 1);
            Grid.SetColumn(NewInvoiceShortcut, wide ? 1 : 0);
            FollowUpPanel.Margin = wide ? new Thickness(18, 0, 0, 0) : new Thickness(0, 18, 0, 0);
        }

        private void OpenPage_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;

            Type? page = (button.Tag as string) switch
            {
                "CustomerPage" => typeof(CustomerPage),
                "VendorsPage" => typeof(VendorsPage),
                "PartsPage" => typeof(PartsPage),
                "ProFormaPage" => typeof(ProFormaPage),
                "InvoicesPage" => typeof(InvoicesPage),
                _ => null
            };

            if (page != null)
            {
                Frame.Navigate(page);
            }
        }

        private void ShowAllFollowUpButton_Click(object sender, RoutedEventArgs e)
        {
            _showAllFollowUpInvoices = !_showAllFollowUpInvoices;
            PopulateFollowUpInvoiceList();
        }

        private void OpenInvoice_ItemClick(object sender, ItemClickEventArgs e)
        {
            Invoice? inv = (e.ClickedItem as HomeInvoiceRow)?.Invoice ?? e.ClickedItem as Invoice;

            if (inv != null)
            {
                Frame.Navigate(typeof(InvoicesPage), inv);
            }
        }


        private void RecentProFormasList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if(e.ClickedItem is ProForma pf)
            {
                Frame.Navigate(typeof(ProFormaPage), pf);
            }
        }


        //HELPER FUNCTIONS
        private void PopulateRecentInvoiceList()
        {

            //Get context
            using NovaDbContext context = new NovaDbContext();

            //Order and take 5 latest non-draft invoices
            List<Invoice> invoices = context.Invoices
                    .Include(i => i.Customer)
                    .Where(i => i.Status != "Draft")
                    .OrderByDescending(i => i.Id)
                    .Take(5)
                    .ToList();

            //Hide no invoices text
            NoRecentInvoicesText.Visibility = invoices.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

            RecentInvoicesList.ItemsSource = invoices.Select(i => new HomeInvoiceRow(i)).ToList();

        }

        private void PopulateRecentProFormaList()
        {

            //Get context
            using NovaDbContext context = new NovaDbContext();

            //Order and take 5 latest pro formas in the database
            List<ProForma> proFormas = context.ProFormas
                    .Include(pf => pf.Customer)
                    .OrderByDescending(pf => pf.Id)
                    .Take(5)
                    .ToList();

            //Hide no pro formas text
            NoRecentProFormasText.Visibility = proFormas.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

            RecentProFormasList.ItemsSource = proFormas;

        }

        private void PopulateFollowUpInvoiceList()
        {
            //Get context
            using NovaDbContext context = new NovaDbContext();

            var followUpInvoices = context.Invoices
                    .Where(i => i.Status == "Overdue" || i.Status == "Sent");

            DateTime today = DateTime.Today;
            var overdueIds = followUpInvoices.Where(InvoiceFollowUpHelper.OverdueOn(today)).Select(i => i.Id);
            int overdueCount = overdueIds.Count();
            int total = followUpInvoices.Count();
            int sentCount = total - overdueCount;

            //Show overdue invoices first, starting with the oldest invoice date
            var invoices = followUpInvoices
                    .Include(i => i.Customer)
                    .Include(i => i.Items)
                    .OrderByDescending(i => overdueIds.Contains(i.Id))
                    .ThenBy(i => i.Date)
                    .ThenBy(i => i.Id);

            var displayedInvoices = _showAllFollowUpInvoices ? invoices : invoices.Take(5);

            FollowUpInvoicesList.ItemsSource = displayedInvoices
                    .AsEnumerable()
                    .Select(i => new HomeInvoiceRow(i))
                    .ToList();

            //Update the follow-up summary and empty state
            FollowUpCountsText.Text = $"{overdueCount} overdue  |  {sentCount} sent";
            FollowUpCountsText.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            NoFollowUpInvoicesText.Visibility = total > 0 ? Visibility.Collapsed : Visibility.Visible;
            ShowAllFollowUpButton.Visibility = total > 5 ? Visibility.Visible : Visibility.Collapsed;
            ShowAllFollowUpButton.Content = _showAllFollowUpInvoices ? "Show fewer" : $"View all {total}";
        }

        private void PopulateDraftInvoiceList()
        {
            using NovaDbContext context = new NovaDbContext();

            //Show the five most recently created drafts
            List<Invoice> invoices = context.Invoices
                    .Include(i => i.Customer)
                    .Where(i => i.Status == "Draft")
                    .OrderByDescending(i => i.Id)
                    .Take(5)
                    .ToList();

            DraftInvoicesList.ItemsSource = invoices.Select(i => new HomeInvoiceRow(i)).ToList();
            NoDraftInvoicesText.Visibility = invoices.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public sealed class HomeInvoiceRow
    {
        public HomeInvoiceRow(Invoice invoice)
        {
            Invoice = invoice;

            //Use the same total as the invoice page
            decimal subtotal = invoice.Items.Sum(i => i.Quantity * i.UnitPrice);
            AmountText = (subtotal + (subtotal * (invoice.SalesTaxRate / 100)) + invoice.ShippingCost).ToString("C");
        }

        public Invoice Invoice { get; }
        public string AmountText { get; }
        public string DateText => Invoice.Date.ToShortDateString();
        public string StatusText => InvoiceFollowUpHelper.EffectiveStatus(Invoice, DateTime.Today);
        public string DueText => InvoiceFollowUpHelper.DueText(Invoice, DateTime.Today);
        public string FollowUpText => InvoiceFollowUpHelper.LastFollowUpText(Invoice.LastFollowUpDate);
    }
}
