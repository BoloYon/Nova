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
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
            LoadParts();
        }

        private void CustomerSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            RefreshRecordList();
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
            ResetSelectedRelationship();
            SelectRecordTab(DetailsTab);
            OpenRecordEditor();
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
            SearchHelper.LoadPartSearchList(CustomerPartList, context.Parts, CustomerPartSearchBar.Text, limit: SearchHelper.PartPickerLimit);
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
                RefreshLinkedRecords();
            }

        }

        private async void AddCustomerQuote_Click(object sender, RoutedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                await PriceHelper.CreatePriceEntry(CustomerQuoteHistoryList, link.Id, this.XamlRoot, "Quote");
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
                RefreshRecordList();
                OpenRecordEditor();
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

                    if (keepVendor)
                    {
                        //Remove only the customer role
                        customer.IsCustomer = false;
                        customer.IsCustomerArchived = false;
                    }
                    else if (hasDocuments)
                    {
                        customer.IsCustomerArchived = true;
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
                OpenRecordEditor();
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
                _selectedPartCompany = null;
                return;
            }
            else
            {
                CustomerPartNumberText.Text = pc.CompanyPartNumber;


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
            CustomerQuoteHistoryList.Items.Clear();

            _selectedCompany = null;
            DeleteRecordButton.IsEnabled = false;
            _selectedPart = null;
            _selectedPartCompany = null;
            _recordEditorOpen = false;
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
        }

        //Populates part list upon opening and clearing page
        private void LoadParts()
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadPartSearchList(CustomerPartList, context.Parts, "", limit: SearchHelper.PartPickerLimit);
        }

        private bool _recordEditorOpen;
        private bool _narrowRecordLayout;
        private bool _recordLayoutInitialized;

        private void RecordLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            _narrowRecordLayout = e.NewSize.Width < 720;
            UpdateRecordLayout();

            if (!_recordLayoutInitialized && !_narrowRecordLayout && !_recordEditorOpen &&
                CustomerSearchResults.Items.Count > 0)
            {
                CustomerSearchResults.SelectedItem = CustomerSearchResults.Items.OfType<ListViewItem>().FirstOrDefault(row => row.Tag is Company);
            }

            _recordLayoutInitialized = true;
        }

        private void UpdateRecordLayout()
        {
            RecordWorkspace.ColumnSpacing = _narrowRecordLayout ? 0 : 14;
            HeaderActions.Margin = _narrowRecordLayout ? new Thickness(0, 10, 0, 0) : new Thickness(10, 0, 0, 0);
            Grid.SetRow(HeaderActions, _narrowRecordLayout ? 1 : 0);
            Grid.SetColumn(HeaderActions, _narrowRecordLayout ? 0 : 1);
            HeaderActionsColumn.Width = _narrowRecordLayout ? new GridLength(0) : GridLength.Auto;

            CatalogColumn.Width = _narrowRecordLayout
                ? new GridLength(1, GridUnitType.Star)
                : new GridLength(230);

            RecordCatalog.Visibility = _narrowRecordLayout && _recordEditorOpen ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(RecordEditor, _narrowRecordLayout ? 0 : 1);
            EditorColumn.Width = _narrowRecordLayout ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            RecordEditor.Visibility = _recordEditorOpen ? Visibility.Visible : Visibility.Collapsed;
            BackToRecordsButton.Visibility = _narrowRecordLayout ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BackToRecords_Click(object sender, RoutedEventArgs e)
        {
            _recordEditorOpen = false;
            DeleteRecordButton.IsEnabled = false;
            CustomerSearchResults.SelectedItem = null;
            UpdateRecordLayout();
            CustomerSearchBar.Focus(FocusState.Programmatic);
        }

        private void RecordTab_Click(object sender, RoutedEventArgs e)
        {
            SelectRecordTab((Button)sender);
        }

        private void SelectRecordTab(Button selected)
        {
            foreach (Button tab in new[] { DetailsTab, LinksTab, PricingTab })
            {
                bool active = tab == selected;
                tab.Background = active ? NovaAppearance.Brush("Hover") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                tab.BorderBrush = active ? NovaAppearance.Brush("AccentText") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                tab.Foreground = active ? NovaAppearance.Brush("AccentText") : NovaAppearance.Brush("Muted");
            }

            RecordDetails.Visibility = selected == DetailsTab ? Visibility.Visible : Visibility.Collapsed;
            RecordLinks.Visibility = selected == LinksTab ? Visibility.Visible : Visibility.Collapsed;
            RecordPricing.Visibility = selected == PricingTab ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenRecordEditor()
        {
            _recordEditorOpen = true;
            RefreshRecordEditor();
        }

        private void RefreshRecordEditor()
        {
            RecordHeading.Text = _selectedCompany?.Name ?? "";
            RecordCode.Text = _selectedCompany?.CompanyNumber ?? "";
            DeleteRecordButton.Visibility = _selectedCompany is { Id: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            bool archived = _selectedCompany?.IsCustomerArchived == true;
            ArchiveRecordAction.Text = archived ? "Restore customer" : "Archive customer";
            if (archived)
            {
                RecordCode.Text = string.IsNullOrWhiteSpace(RecordCode.Text) ? "Archived" : $"{RecordCode.Text} · Archived";
            }
            RefreshLinkedRecords();
            UpdateRecordLayout();
        }

        private void ArchiveFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (CustomerSearchResults != null)
            {
                RefreshRecordList();
            }
        }

        private async void ArchiveRecord_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCompany is not { Id: > 0 } record)
            {
                return;
            }

            bool archive = !record.IsCustomerArchived;
            string action = archive ? "Archive" : "Restore";
            ContentDialog dialog = DialogHelper.CreateDialog($"{action} {record.Name}?", action, "Cancel", this.XamlRoot);
            dialog.DefaultButton = ContentDialogButton.Close;
            dialog.Content = archive
                ? "This record will be hidden from active searches. Saved documents, links, and pricing history stay available."
                : "This record will appear in active searches again.";

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();
                int changed = context.Companies
                        .Where(i => i.Id == record.Id && i.IsCustomer && i.IsCustomerArchived != archive)
                        .ExecuteUpdate(setters => setters.SetProperty(i => i.IsCustomerArchived, archive));

                if (changed == 0)
                {
                    throw new InvalidOperationException("The record has already changed. Select it again and retry.");
                }

                record.IsCustomerArchived = archive;
                RefreshRecordList();
                RefreshRecordEditor();
            }
            catch (Exception ex)
            {
                ContentDialog error = DialogHelper.CreateDialog("Could not update archive status", "", "Okay", this.XamlRoot);
                error.Content = ex.InnerException?.Message ?? ex.Message;
                await error.ShowAsync();
            }
        }

        private void RefreshRecordList()
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadCompanySearchList(CustomerSearchResults, context.Companies, CustomerSearchBar.Text, SearchHelper.CompanyFilter.Customer, includeArchived: ShowArchivedCheckBox.IsChecked == true);

            foreach (ListViewItem row in CustomerSearchResults.Items.OfType<ListViewItem>())
            {
                if (row.Tag is Company record)
                {
                    string secondary = record.CompanyNumber;
                    if (record.IsCustomerArchived)
                    {
                        secondary = string.IsNullOrWhiteSpace(secondary) ? "Archived" : $"{secondary} · Archived";
                    }

                    row.Content = new StackPanel
                    {
                        Spacing = 2,
                        Margin = new Thickness(0, 5, 0, 5),
                        Children =
                        {
                            new TextBlock { Text = record.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = secondary, FontSize = NovaAppearance.TextSize(12), Foreground = NovaAppearance.Brush("Muted") }
                        }
                    };
                }
            }
        }

        private void ResetSelectedRelationship()
        {
            _selectedPart = null;
            _selectedPartCompany = null;
            CustomerPartList.SelectedItem = null;
            SelectedCustomerPartText.Text = "No Part Selected";
            CustomerPartNumberText.Text = "";
            
        }

        private void RefreshLinkedRecords()
        {
            int? selectedLinkId = _selectedPartCompany?.Id;
            LinkedRecords.Items.Clear();
            PricingLinks.Items.Clear();

            if (_selectedCompany is { Id: > 0 } record)
            {
                using NovaDbContext context = new NovaDbContext();

                List<PartCompany> links = context.PartCompanies
                        .Include(link => link.Part)
                        .Where(link => link.CompanyId == record.Id && (link.RelationshipType == "Customer" || link.RelationshipType == "Both"))
                        .OrderBy(link => link.Id)
                        .ToList();

                foreach (PartCompany link in links)
                {
                    string title = link.Part.PrimaryPartNumber + " – " + link.Part.PartName;
                    string detail = string.IsNullOrWhiteSpace(link.CompanyPartNumber)
                        ? link.RelationshipType
                        : $"{link.RelationshipType} · {link.CompanyPartNumber}";

                    LinkedRecords.Items.Add(new ListViewItem
                    {
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Padding = new Thickness(0),
                        Content = new Border
                        {
                            BorderBrush = NovaAppearance.Brush("Border"),
                            BorderThickness = new Thickness(0, 0, 0, 1),
                            Padding = new Thickness(16, 10, 16, 10),
                            Child = new StackPanel
                            {
                                Spacing = 4,
                                Children =
                                {
                                    new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                                    new TextBlock { Text = detail, FontSize = NovaAppearance.TextSize(12), TextWrapping = TextWrapping.Wrap, Foreground = NovaAppearance.Brush("Muted") }
                                }
                            }
                        },
                        Tag = link
                    });

                    ComboBoxItem option = new ComboBoxItem { Content = title, Tag = link };
                    PricingLinks.Items.Add(option);

                    if (link.Id == selectedLinkId)
                    {
                        PricingLinks.SelectedItem = option;
                    }
                }
            }

            NoLinkedRecordsText.Visibility = LinkedRecords.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (PricingLinks.SelectedItem == null && PricingLinks.Items.Count > 0)
            {
                PricingLinks.SelectedIndex = 0;
            }
            else if (PricingLinks.SelectedItem == null)
            {
                ClearPricing();
            }
        }

        private void LinkedRecords_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LinkedRecords.SelectedItem is ListViewItem { Tag: PartCompany link })
            {
                _selectedPart = link.Part;
                SelectedCustomerPartText.Text = link.Part.PrimaryPartNumber + " – " + link.Part.PartName;
                PopulatePartField();
                PricingLinks.SelectedItem = PricingLinks.Items.OfType<ComboBoxItem>()
                        .FirstOrDefault(i => i.Tag is PartCompany pc && pc.Id == link.Id);
            }
        }

        private void PricingLinks_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                PriceHelper.ReloadPriceHistory(CustomerQuoteHistoryList, link.Id, this.XamlRoot);
                AddRecordPriceButton.IsEnabled = true;
            }
            else
            {
                ClearPricing();
            }
        }

        private void ClearPricing()
        {
            CustomerQuoteHistoryList.Items.Clear();
            AddRecordPriceButton.IsEnabled = false;
        }
    }
}
