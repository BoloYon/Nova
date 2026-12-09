using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Nova.Data;
using Nova.Data.Models;
using Nova.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace Nova.Views
{
    
    public sealed partial class CustomerPage : Page
    {
        Company? _selectedCompany = null;
        Part? _selectedPart = null;
        PartCompany? _selectedPartCompany = null;

        public CustomerPage()
        {
            InitializeComponent();
            LoadParts();
        }

        private void CustomerSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadSearchList(CustomerSearchResults, context.Companies, CustomerSearchBar.Text, SearchHelper.CompanyFilter.Customer);
        }

        private void CustomerSearchResult_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            ListView list = (ListView)sender;
            ListViewItem? item = list.SelectedItem as ListViewItem;

            if (item == null || item.Tag as Company == null)
            {
                return;
            }

            _selectedCompany = (Company)item.Tag;
            DeleteRecordButton.IsEnabled = _selectedCompany is { Id: > 0 };

            PopulateCompanyFields();

            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulatePartField();
            }

        }

        private void CustomerPartSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadSearchList(CustomerPartList, context.Parts, CustomerPartSearchBar.Text, hideOnEmpty: false);
        }

        private async void SaveCustomerPartNumber_Click(object sender, RoutedEventArgs args)
        {
            ContentDialog d = DialogHelper.CreateDialog("TEMPORARY", "", "Okay", this.XamlRoot);
            TextBlock msg = new TextBlock();
            d.Content = msg;

            //Safety
            if (_selectedPart == null || _selectedCompany == null)
            {
                d.Title = "ERROR";
                msg.Text = "Customer and Part must BOTH be selected.";
                await d.ShowAsync();
                return;
            }

            PartCompany? pc = LinkHelper.FindExistingLink(_selectedPart, _selectedCompany);
            bool success;

            //Delegate Tasks
            if (pc == null)
            {
                pc = await LinkHelper.CreateNewLink(this.XamlRoot, CustomerPartNumberText.Text, _selectedCompany.Id, _selectedPart.Id, "Customer");

                success = (pc != null);
            }
            else
            {
                success = await LinkHelper.UpdateLink(this.XamlRoot, CustomerPartNumberText.Text, pc, "Customer", LinkHelper.PageType.Company);
            }
            
            //Update selected on save success
            if (success)
            {
                _selectedPartCompany = pc;
            }

        }

        private async void AddCustomerQuote_Click(object sender, RoutedEventArgs args)
        {
            if (_selectedCompany == null || _selectedPart == null)
            {
                return;
            }
            else if (_selectedPartCompany != null)
            {
                await PriceHelper.CreatePriceEntry(CustomerQuoteHistoryList, LatestCustomerQuoteText, _selectedPartCompany.Id, this.XamlRoot);
            }
        }

        private void CustomerPartList_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            ListView list = (ListView)sender;
            ListViewItem? item = list.SelectedItem as ListViewItem;

            if (item == null || item.Tag as Part == null)
            {
                return;
            }

            _selectedPart = item.Tag as Part;

            SelectedCustomerPartText.Text = $"{_selectedPart!.PrimaryPartNumber} - {_selectedPart!.PartName}";

            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulatePartField();
            }

        }

        private async void SaveCustomer_Click(object sender, RoutedEventArgs e)
        {
            //Create the company obj
            Company? c = _selectedCompany;

            //Create context
            using NovaDbContext context = new NovaDbContext();

            bool isNewCustomer = (c == null);

            //Create dialog Title and message will change depending on success/ error
            ContentDialog saveDialog = DialogHelper.CreateDialog("Temporary", "", "Okay", this.XamlRoot);

            TextBlock message = new TextBlock();
            message.Text = "";
            String updatedOrSaved = "";

            saveDialog.Content = message;

            //Validate name field

            if (string.IsNullOrWhiteSpace(CustomerNameText.Text))
            {
                message.Text = "Customer's name cannot be empty.";
            }

            //Error occured if message is not empty
            if (message.Text != "")
            {
                saveDialog.Title = "ERROR";
                await saveDialog.ShowAsync();
                return;
            }

            //Create new customer if new
            if (isNewCustomer)
            {
                c = new Company();
            }

            c!.Name = CustomerNameText.Text.Trim();
            c.ContactName = ContactNameText.Text.Trim();
            c.Phone = CustomerPhoneText.Text.Trim();
            c.Email = CustomerEmailText.Text.Trim();
            c.Address = CustomerAddressText.Text.Trim();
            c.Notes = CustomerNotesText.Text.Trim();
            c.IsCustomer = true;

            //Distinguish between add/ update
            if (isNewCustomer)
            {
                context.Companies.Add(c);
                updatedOrSaved = "saved";
            }
            else
            {
                context.Companies.Update(c);
                updatedOrSaved = "updated";
            }

            try
            {
                context.SaveChanges();
                saveDialog.Title = "SUCCESS";
                message.Text = $"'{c.Name}' was {updatedOrSaved}.";
                _selectedCompany = c;
                DeleteRecordButton.IsEnabled = _selectedCompany is { Id: > 0 };
            }
            catch (DbUpdateException)
            {
                saveDialog.Title = "ERROR";
                message.Text = $"'{c.Name}' was not {updatedOrSaved}.";
            }

            await saveDialog.ShowAsync();
        }

        private async void DeleteRecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCompany is not { Id: > 0 } selected)
            {
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();

                Company? customer = context.Companies.AsNoTracking()
                        .FirstOrDefault(c => c.Id == selected.Id && c.IsCustomer);

                if (customer == null)
                {
                    await DialogHelper.ShowDeleteError(this.XamlRoot, "This customer is no longer active.");
                    return;
                }

                bool keepVendor = customer.IsVendor;
                bool hasDocuments = HasSavedDocuments(context, customer.Id);
                string action = keepVendor ? "Remove customer role" : hasDocuments ? "Archive customer" : "Delete customer";

                ContentDialog dialog = DialogHelper.CreateDialog($"{action} for {customer.Name}?", action, "Cancel", this.XamlRoot);
                dialog.DefaultButton = ContentDialogButton.Close;

                if (keepVendor)
                {
                    dialog.Content = "Customer-only part links and their pricing will be removed. Vendor links, shared pricing, and saved documents will stay.";
                }
                else if (hasDocuments)
                {
                    dialog.Content = "This customer will be hidden from customer searches. Saved invoices, Pro Formas, and pricing history will stay.";
                }
                else
                {
                    dialog.Content = "The customer, its part links, and its pricing history will be deleted. The parts will stay.";
                }

                if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                using (var transaction = context.Database.BeginTransaction())
                {
                    //Check again in case the customer changed while the dialog was open
                    customer = context.Companies.FirstOrDefault(c => c.Id == selected.Id && c.IsCustomer);

                    if (customer == null || customer.IsVendor != keepVendor ||
                        HasSavedDocuments(context, customer.Id) != hasDocuments)
                    {
                        throw new InvalidOperationException("This customer changed. Select it again and retry.");
                    }

                    if (keepVendor || !hasDocuments)
                    {
                        List<PartCompany> links = context.PartCompanies
                                .Include(link => link.PriceHistory)
                                .Where(link => link.CompanyId == customer.Id)
                                .ToList();

                        foreach (PartCompany link in links)
                        {
                            if (!keepVendor || link.RelationshipType == "Customer")
                            {
                                context.PartCompanies.Remove(link);
                            }
                            else if (link.RelationshipType == "Both")
                            {
                                link.RelationshipType = "Vendor";
                            }
                        }
                    }

                    if (keepVendor || hasDocuments)
                    {
                        //Keep the company available to its vendor role or saved documents
                        customer.IsCustomer = false;
                    }
                    else
                    {
                        context.Companies.Remove(customer);
                    }

                    context.SaveChanges();
                    transaction.Commit();
                }

                ClearAllFields();
            }
            catch (Exception ex)
            {
                await DialogHelper.ShowDeleteError(this.XamlRoot, ex.InnerException?.Message ?? ex.Message);
            }
        }

        private bool HasSavedDocuments(NovaDbContext context, int customerId)
        {
            return context.Invoices.Any(i => i.CustomerId == customerId) ||
                    context.ProFormas.Any(p => p.CustomerId == customerId);
        }

        private async void NewCustomer_Click(object sender, RoutedEventArgs args)
        {
            if (await DialogHelper.ConfirmClearAsync(this.XamlRoot, "customer")) {
                ClearAllFields();
            }
        }


        //HELPERS:

        //Fills all customer fields with saved data
        private void PopulateCompanyFields()
        {
            Company c = _selectedCompany!;

            CustomerNameText.Text = c.Name;
            ContactNameText.Text = c.ContactName;
            CustomerPhoneText.Text = c.Phone;
            CustomerEmailText.Text = c.Email;
            CustomerAddressText.Text = c.Address;
            CustomerNotesText.Text = c.Notes;
        }

        //Fills the customer part number box
        private void PopulatePartField()
        {
            PartCompany? pc = LinkHelper.FindExistingLink(_selectedPart!, _selectedCompany!);

            if (pc == null)
            {
                CustomerPartNumberText.Text = "";
                LatestCustomerQuoteText.Text = "$0.00";
                CustomerQuoteHistoryList.Items.Clear();
                _selectedPartCompany = null;
                return;
            }
            else
            {
                CustomerPartNumberText.Text = pc.CompanyPartNumber;

                PriceHelper.ReloadPriceHistory(CustomerQuoteHistoryList, LatestCustomerQuoteText, pc.Id, this.XamlRoot);

                _selectedPartCompany = pc;
            }

        }

        //Resets all the fields on the customer page
        private void ClearAllFields()
        {
            CustomerSearchBar.Text = "";
            CustomerSearchResults.Items.Clear();

            CustomerNameText.Text = "";
            ContactNameText.Text = "";
            CustomerPhoneText.Text = "";
            CustomerEmailText.Text = "";
            CustomerAddressText.Text = "";
            CustomerNotesText.Text = "";

            CustomerPartSearchBar.Text = "";
            CustomerPartList.Items.Clear();
            LoadParts();

            SelectedCustomerPartText.Text = "No Selected Part";
            CustomerPartNumberText.Text = "";
            LatestCustomerQuoteText.Text = "$0.00";
            CustomerQuoteHistoryList.Items.Clear();

            _selectedCompany = null;
            DeleteRecordButton.IsEnabled = false;
            _selectedPart = null;
            _selectedPartCompany = null;
        }

        //Populates part list upon opening and clearing page
        private void LoadParts()
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadSearchList(CustomerPartList, context.Parts, "", hideOnEmpty: false);
        }
    }
}
