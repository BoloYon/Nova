using Microsoft.EntityFrameworkCore;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Nova.Data;
using Nova.Data.Models;
using Nova.Helpers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.Calls.Background;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace Nova.Views
{
    public sealed partial class ProFormaPage : Page
    {
        public ProFormaPage()
        {
            InitializeComponent();
            ProFormaTermsText.Text = NovaAppearance.Preferences.DefaultPaymentTerms;
            TaxText.Text = NovaAppearance.Preferences.DefaultSalesTaxText;
        }

        private enum PrimaryCommands
        {
            Add,
            Edit
        }

        public class ProFormaItemRowData
        {
            public ProFormaItem Item { get; set; } = null!;
            public Part Part { get; set; } = null!;

            public TextBlock QuantityText { get; set; } = null!;
            public TextBlock UnitPriceText { get; set; } = null!;
            public TextBlock TotalText { get; set; } = null!;
        }

        //STATE VARIABLES
        private Company? _selectedCustomer = null;
        private ProForma? _selectedProForma = null;
        private Part? _temporaryPart = null;


        //EVENT HANDLERS
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if(e.Parameter is ProForma pf)
            {
                LoadProForma(pf.Id);
            }
        }

        //Pro Forma Events
        private void ProFormaSearchBar_TextChanged(object sender, TextChangedEventArgs e)
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadSearchList(ProFormaSearchResults, context.ProFormas.Include(pf => pf.Customer), ProFormaSearchBar.Text);
        }

        private void ProFormaSearchBar_GotFocus(object sender, RoutedEventArgs e)
        {
            ProFormaSearchResults.Visibility = Visibility.Visible;

            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadSearchList(ProFormaSearchResults, context.ProFormas.Include(pf => pf.Customer), ProFormaSearchBar.Text);
        }

        private void ProFormaSearchBar_LostFocus(object sender, RoutedEventArgs e)
        {
            ProFormaSearchResults.Visibility = Visibility.Collapsed;
        }

        private void ProFormaSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //Extract the selected proforma
            ListView list = (ListView)sender;
            ListViewItem? item = list.SelectedItem as ListViewItem;
            ProForma? selectedPf = item?.Tag as ProForma;

            if (selectedPf == null)
            {
                return;
            }

            LoadProForma(selectedPf.Id);
        }

        private void LoadProForma(int proFormaId)
        {
            //Reload everything the proforma needs
            using NovaDbContext context = new NovaDbContext();

            ProForma? pf = context.ProFormas
                .Include(p => p.Customer)
                .Include(p => p.Items)
                    .ThenInclude(i => i.Part)
                .FirstOrDefault(p => p.Id == proFormaId);

            if (pf == null)
            {
                return;
            }

            //Set the selected proforma
            _selectedProForma = pf;
            DeleteRecordButton.IsEnabled = _selectedProForma is { Id: > 0 };
            _selectedCustomer = pf.Customer;

            //Fill proforma information
            ProFormaNumberText.Text = pf.ProformaNumber;
            ProFormaDatePicker.Date = new DateTimeOffset(pf.Date);
            ProFormaTermsText.Text = pf.Terms;
            ProFormaNotesText.Text = pf.Notes;
            ShipToText.Text = pf.ShippingAddress;
            ShippingTotalText.Text = pf.ShippingCost.ToString("0.00");
            TaxText.Text = pf.SalesTaxRate.ToString("0.00");

            //Fill customer information
            string selectedCustomer = pf.Customer.Name;

            if (!string.IsNullOrWhiteSpace(pf.Customer.ContactName))
            {
                selectedCustomer += $" - {pf.Customer.ContactName}";
            }

            SelectedCustomerText.Text = selectedCustomer;
            DisplayCustomerPhone(pf.Customer);

            //Reload proforma items
            ProFormaItemsList.Items.Clear();

            foreach (ProFormaItem pfItem in pf.Items)
            {
                CreateProFormaItem(
                    pfItem.Part,
                    pfItem.Quantity,
                    pfItem.UnitPrice
                );

                //Replace the temporary item with the actual DB item
                ListViewItem row = (ListViewItem)ProFormaItemsList.Items[ProFormaItemsList.Items.Count - 1];

                ProFormaItemRowData data = (ProFormaItemRowData)row.Tag;
                data.Item = pfItem;
            }

            CalculateAndDisplayTotal();
        }

        private async void PrintOrExport_Click(object sender, RoutedEventArgs e)
        {
            await DocumentOutput.OpenAsync(this.XamlRoot, _selectedProForma?.Id ?? 0, invoice: false);
        }

        private async void SaveProFormaButton_Click(object sender, RoutedEventArgs e)
        {
            Company? customer = _selectedCustomer;

            ContentDialog dialog = DialogHelper.CreateDialog("TEMP", "", "Okay", this.XamlRoot);

            TextBlock msg = new TextBlock();
            msg.Text = "";

            dialog.Content = msg;

            //Validations
            if (string.IsNullOrWhiteSpace(ProFormaNumberText.Text))
            {
                msg.Text = "Pro forma number cannot be empty.";
            }
            else if (ProFormaDatePicker.Date == null)
            {
                msg.Text = "You must choose a date.";
            }
            else if (string.IsNullOrWhiteSpace(ProFormaTermsText.Text))
            {
                msg.Text = "Terms cannot be empty.";
            }
            else if (customer == null)
            {
                msg.Text = "A customer must be selected.";
            }
            else if (string.IsNullOrWhiteSpace(ShipToText.Text))
            {
                msg.Text = "Ship To address cannot be empty";
            }
            else if (ProFormaItemsList.Items.Count == 0)
            {
                msg.Text = "Please add at least one part under Pro Forma Items";
            }


            if (!decimal.TryParse(ShippingTotalText.Text, out decimal shipping))
            {
                msg.Text = "Shipping must be a valid number.";
            }
            if (!decimal.TryParse(TaxText.Text, out decimal tax))
            {
                msg.Text = "Sales tax must be a valid number.";
            }

            if (msg.Text != "")
            {
                dialog.Title = "ERROR";
                await dialog.ShowAsync();
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();

                //Search for company
                Company? dbCustomer = await context.Companies.FindAsync(customer!.Id);

                if (dbCustomer == null)
                {
                    dialog.Title = "ERROR";
                    msg.Text = "Company could not be saved into Pro Forma. Please try again.";
                    await dialog.ShowAsync();
                    return;
                }

                ProForma? pf;
                string updatedOrSaved = "";

                //Determine whether this is a new or existing proforma
                if (_selectedProForma == null)
                {
                    pf = new ProForma();

                    context.Add(pf);

                    updatedOrSaved = "saved";
                }
                else
                {
                    //Grab the actual DB version so EF doesnt explode
                    pf = await context.ProFormas
                        .Include(p => p.Items)
                            .ThenInclude(i => i.Part)
                        .FirstOrDefaultAsync(p => p.Id == _selectedProForma.Id);

                    if (pf == null)
                    {
                        dialog.Title = "ERROR";
                        msg.Text = "Pro Forma could not be found.";
                        await dialog.ShowAsync();
                        return;
                    }

                    updatedOrSaved = "updated";
                }

                //Fill proforma information
                pf.ProformaNumber = ProFormaNumberText.Text.Trim();
                pf.Date = ProFormaDatePicker.Date!.Value.DateTime;
                pf.Terms = ProFormaTermsText.Text.Trim();
                pf.Notes = ProFormaNotesText.Text.Trim();

                pf.CustomerId = dbCustomer.Id;
                pf.Customer = dbCustomer;
                pf.ShippingAddress = ShipToText.Text.Trim();
                pf.ShippingCost = shipping;
                pf.SalesTaxRate = tax;

                //Add new items and update already existing ones
                foreach (ListViewItem item in ProFormaItemsList.Items)
                {
                    ProFormaItemRowData data = (ProFormaItemRowData)item.Tag;
                    ProFormaItem pfItem = data.Item;

                    //Item hasnt been saved to the DB yet
                    if (pfItem.Id == 0)
                    {
                        pf.Items.Add(pfItem);
                    }
                    else
                    {
                        //Grab the DB version instead of trying to add the old obj again
                        ProFormaItem? dbItem = pf.Items.FirstOrDefault(i => i.Id == pfItem.Id);

                        if (dbItem != null)
                        {
                            dbItem.Quantity = pfItem.Quantity;
                            dbItem.UnitPrice = pfItem.UnitPrice;

                            //Keep the list row connected to the same obj as the selected proforma
                            data.Item = dbItem;
                        }
                    }
                }

                await context.SaveChangesAsync();

                //Keep each part available when the saved pro forma is passed to Invoices
                foreach (ListViewItem item in ProFormaItemsList.Items)
                {
                    ProFormaItemRowData data = (ProFormaItemRowData)item.Tag;
                    data.Item.Part ??= data.Part;
                }

                _selectedProForma = pf;
                DeleteRecordButton.IsEnabled = _selectedProForma is { Id: > 0 };

                dialog.Title = "SUCCESS";
                msg.Text = $"Pro Forma was {updatedOrSaved}.";
            }
            catch (Exception ex)
            {
                dialog.Title = "ERROR";
                msg.Text = ex.InnerException?.Message ?? ex.Message;
            }

            await dialog.ShowAsync();
        }

        private async void DeleteRecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedProForma is not { Id: > 0 } selected)
            {
                return;
            }

            if (!await DialogHelper.ConfirmDeleteRecord(this.XamlRoot, $"pro forma {selected.ProformaNumber}"))
            {
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();

                //Check the saved record and delete it in one database command
                int deleted = context.ProFormas
                        .Where(p => p.Id == selected.Id && !context.Invoices.Any(i => i.SourceProFormaId == p.Id))
                        .ExecuteDelete();

                if (deleted == 0)
                {
                    await DialogHelper.ShowDeleteError(this.XamlRoot, "This Pro Forma is missing or already linked to an invoice.");
                    return;
                }

                ClearAllFields();
                ProFormaSearchResults.Items.Clear();
            }
            catch (Exception ex)
            {
                await DialogHelper.ShowDeleteError(this.XamlRoot, ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async void NewProFormaButton_Click(object sender, RoutedEventArgs e)
        {
            if (await DialogHelper.ConfirmClearAsync(this.XamlRoot, "pro forma"))
            {
                ClearAllFields();
            }
        }


        //Pro Forma Item Events
        private async void AddPartButton_Click(object sender, RoutedEventArgs e)
        {
            DialogHelper.ProFormaPartDialogParts dialogParts = DialogHelper.CreateProFormaPartDialog(this.XamlRoot);

            ContentDialog dialog = dialogParts.Dialog;

            //Add event handlers to dialog searchbar
            dialogParts.PartSearchBar.TextChanged += (sender, e) => PartSearchBar_TextChanged(sender, e, dialogParts.PartSearchResults);
            dialogParts.PartSearchBar.LostFocus += (sender, e) => PartSearchBar_LostFocus(sender, e, dialogParts.PartSearchResults);
            dialogParts.PartSearchBar.GotFocus += (sender, e) => PartSearchBar_GotFocus(sender, e, dialogParts.PartSearchResults, dialogParts.PartSearchBar);

            //Get selection changed event
            dialogParts.PartSearchResults.SelectionChanged += (sender, e) => PartSearchResults_SelectionChanged(sender, e, dialogParts);

            //Add function to the primary button
            dialogParts.Dialog.PrimaryButtonClick += (sender, e) => Dialog_PrimaryButtonClick(sender, e, dialogParts);

            await dialog.ShowAsync();

            //Always reset part after adding or canceling
            CalculateAndDisplayTotal();
            _temporaryPart = null;
        }

        private async void Dialog_PrimaryButtonClick(
            ContentDialog sender,
            ContentDialogButtonClickEventArgs args,
            DialogHelper.ProFormaPartDialogParts dialogParts,
            ProFormaItemRowData data = null!)
        {
            dialogParts.ErrorText.Text = "";

            bool isValidPrice = PriceHelper.TryParsePriceEntry(dialogParts.UnitPriceTextBox.Text, out decimal parsedPrice);
            bool isValidQuantity = int.TryParse(dialogParts.QuantityTextBox.Text, out int result);

            int quantity;

            Part? p = (data != null) ? data.Part : _temporaryPart;

            //Preserves placeholder if empty. (Before validation to preserve error order)
            if ((!isValidQuantity || result <= 0) && dialogParts.QuantityTextBox.Text != "")
            {
                //Just so quantity can be assigned. Never actually reaches create pf item.
                quantity = -1;

                dialogParts.ErrorText.Text = "You must enter a valid quantity.";
            }
            else if (dialogParts.QuantityTextBox.Text == "")
            {
                quantity = 1;
            }
            else
            {
                quantity = result;
            }

            //Validation
            if (p == null)
            {
                dialogParts.ErrorText.Text = "A part must be selected.";
            }
            else if (!isValidPrice)
            {
                dialogParts.ErrorText.Text = "You must enter a valid price";
            }

            if (dialogParts.ErrorText.Text != "")
            {
                args.Cancel = true;
                return;
            }

            //Differentiate between adding and editing a proforma item
            if (data == null && !CreateProFormaItem(p!, quantity, parsedPrice))
            {
                dialogParts.ErrorText.Text = "Pro Forma item already exists";

                args.Cancel = true;
                return;
            }
            else if (data != null)
            {
                EditProFormaItem(data, quantity, parsedPrice);
            }
        }

        private void PartSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e, DialogHelper.ProFormaPartDialogParts dialogParts)
        {
            ListView list = (ListView)sender;

            ListViewItem? item = list.SelectedItem as ListViewItem;

            if (item == null || item.Tag as Part == null)
            {
                return;
            }

            _temporaryPart = item.Tag as Part;

            dialogParts.SelectedPartText.Text = $"{_temporaryPart!.PrimaryPartNumber} - {_temporaryPart.PartName}";

            //Automatically fill the Unit Price IF _selectedCompany != null
            string price = GetUnitPrice();

            dialogParts.UnitPriceTextBox.Text = price;
        }

        private void PartSearchBar_TextChanged(object sender, TextChangedEventArgs e, ListView list)
        {
            TextBox searchBar = (TextBox)sender;

            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadPartSearchList(list, context.Parts, searchBar.Text, limit: SearchHelper.PartPickerLimit);
        }

        private void PartSearchBar_GotFocus(object sender, RoutedEventArgs e, ListView list, TextBox searchBar)
        {
            list.Visibility = Visibility.Visible;

            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadPartSearchList(list, context.Parts, searchBar.Text, limit: SearchHelper.PartPickerLimit);
        }

        private void PartSearchBar_LostFocus(object sender, RoutedEventArgs e, ListView list)
        {
            list.Visibility = Visibility.Collapsed;
        }

        private async void RemoveProFormaItem_Click(object sender, RoutedEventArgs e)
        {
            //Extract proformaitem from sender
            Button button = (Button)sender;
            ListViewItem item = (ListViewItem)button.Tag;
            ProFormaItem pfItem = ((ProFormaItemRowData)item.Tag).Item;

            //Get context
            using NovaDbContext context = new NovaDbContext();

            //Cancel button was pressed
            if (!(await DialogHelper.ConfirmDeleteItem(this.XamlRoot, "Pro Forma item")))
            {
                return;
            }

            //Delete the pfItem obj. BUT distinguish between a DB item and one that hasnt been saved to the DB
            if (pfItem.Id == 0)
            {
                //Never saved to DB
                ProFormaItemsList.Items.Remove(item);
                CalculateAndDisplayTotal();
                return;
            }

            context.ProFormaItems.Remove(pfItem);

            try
            {
                await context.SaveChangesAsync();

                //Delete the proforma item from the ProForma list first
                if (_selectedProForma != null)
                {
                    _selectedProForma.Items.Remove(pfItem);
                }

                //Remove the actual list item upon success
                ProFormaItemsList.Items.Remove(item);
                CalculateAndDisplayTotal();
            }
            catch (DbUpdateException)
            {
                ContentDialog d = DialogHelper.CreateDialog("ERROR", "", "Okay", this.XamlRoot);

                d.Content = "Could not delete Pro Forma item. Please try again.";

                await d.ShowAsync();
            }
        }

        private async void EditProFormaItem_Click(object sender, RoutedEventArgs e)
        {
            DialogHelper.ProFormaPartDialogParts dialogParts = DialogHelper.CreateProFormaPartDialog(this.XamlRoot);

            ContentDialog dialog = dialogParts.Dialog;

            //Extract proforma item from the sender
            Button button = (Button)sender;
            ListViewItem item = (ListViewItem)button.Tag;
            ProFormaItemRowData data = (ProFormaItemRowData)item.Tag;

            ProFormaItem pfItem = data.Item;

            //Edit title
            dialog.Title = "Edit Pro Forma Item";

            //Disable search bar and related items
            dialogParts.TopDivider.Visibility = Visibility.Collapsed;
            dialogParts.SearchBarLabel.Visibility = Visibility.Collapsed;
            dialogParts.PartSearchBar.Visibility = Visibility.Collapsed;
            dialogParts.PartSearchResults.Visibility = Visibility.Collapsed;

            //Fill in the fields of the dialog
            dialogParts.SelectedPartText.Text = $"{data.Part.PrimaryPartNumber} - {data.Part.PartName}";

            dialogParts.QuantityTextBox.Text = pfItem.Quantity.ToString();

            dialogParts.UnitPriceTextBox.Text = pfItem.UnitPrice.ToString("0.00");

            //Edit primary button text
            dialog.PrimaryButtonText = "Save Changes";

            //Add the event handler
            dialogParts.Dialog.PrimaryButtonClick += (sender, e) => Dialog_PrimaryButtonClick(sender, e, dialogParts, data);

            await dialog.ShowAsync();
            CalculateAndDisplayTotal();
        }

        //Invoice Event 
        //Invoice Event 
        private async void CreateInvoiceButton_Click(object sender, RoutedEventArgs e)
        {
            ContentDialog dialog = DialogHelper.CreateDialog("TEMP", "", "Okay", this.XamlRoot);
            bool clickedUseInvoice = false;
            Invoice? selectedInvoice = null;

            //If pro forma doesnt exist or is not saved to the database
            if (_selectedProForma == null || _selectedProForma.Id == 0)
            {
                dialog.Title = "ERROR";
                dialog.Content = "Please save or select a Pro Forma before creating an Invoice.";
                await dialog.ShowAsync();

                return;
            }

            //Check database if there an invoice for this pro forma item
            List<Invoice> invoices = SearchForExistingInvoice(_selectedProForma.Id);

            if (invoices.Count == 0)
            {
                //Take directly to invoice page
                Frame.Navigate(typeof(InvoicesPage), _selectedProForma);
                return;
            }

            ContentDialog confirmDialog = DialogHelper.CreateDialog("Existing Invoices Found", "Yes", "Cancel", this.XamlRoot);
            confirmDialog.SecondaryButtonText = "No";
            confirmDialog.Content = "Would you like to use an existing Invoice?";

            confirmDialog.PrimaryButtonClick += (sender, e) =>
            {
                if (!clickedUseInvoice)
                {
                    e.Cancel = true;
                    clickedUseInvoice = true;

                    ListView invoiceList = CreateInvoiceSelectionList(invoices);

                    confirmDialog.Title = "Select Existing Invoice";
                    confirmDialog.PrimaryButtonText = "Open Invoice";
                    confirmDialog.SecondaryButtonText = "";
                    confirmDialog.CloseButtonText = "Cancel";
                    confirmDialog.Content = invoiceList;

                    return;
                }

                //Get the selected list item
                ListView list = (ListView)confirmDialog.Content;
                ListViewItem? item = list.SelectedItem as ListViewItem;
                selectedInvoice = item?.Tag as Invoice;

                if (selectedInvoice == null)
                {
                    e.Cancel = true;
                    confirmDialog.Title = "Please Select an Invoice";
                    return;
                }
            };

            ContentDialogResult result = await confirmDialog.ShowAsync();

            if (result == ContentDialogResult.Primary && selectedInvoice != null)
            {
                Frame.Navigate(typeof(InvoicesPage), selectedInvoice);
            }
            else if (result == ContentDialogResult.Secondary)
            {
                Frame.Navigate(typeof(InvoicesPage), _selectedProForma);
            }

        }

        //Customer Events
        private void CustomerSearchBar_TextChanged(object sender, TextChangedEventArgs e)
        {
            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadSearchList(CustomerSearchResults, context.Companies, CustomerSearchBar.Text, SearchHelper.CompanyFilter.Customer, hideOnEmpty: false);
        }

        private void CustomerSearchBar_GotFocus(object sender, RoutedEventArgs e)
        {
            CustomerSearchResults.Visibility = Visibility.Visible;

            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadSearchList(CustomerSearchResults, context.Companies, CustomerSearchBar.Text, SearchHelper.CompanyFilter.Customer, hideOnEmpty: false);
        }

        private void CustomerSearchBar_LostFocus(object sender, RoutedEventArgs e)
        {
            CustomerSearchResults.Visibility = Visibility.Collapsed;
        }

        private void CustomerSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //Extract the customer from the list item
            ListView list = (ListView)sender;
            ListViewItem? item = list.SelectedItem as ListViewItem;
            Company? customer = item?.Tag as Company;

            if (item == null || customer == null)
            {
                _selectedCustomer = null;
                SelectedCustomerText.Text = "No Customer Selected";
                DisplayCustomerPhone(null);
                return;
            }

            String selectedStr = customer.Name;

            //Determine format
            if (!string.IsNullOrWhiteSpace(customer.ContactName))
            {
                selectedStr += $" - {customer.ContactName}";
            }

            SelectedCustomerText.Text = selectedStr;
            _selectedCustomer = customer;
            DisplayCustomerPhone(customer);
        }

        private void DisplayCustomerPhone(Company? customer)
        {
            string phone = customer?.Phone.Trim() ?? "";
            SelectedCustomerPhoneText.Text = phone == "" ? "No phone number on file" : $"Phone: {phone}";
            SelectedCustomerPhoneText.Visibility = customer == null ? Visibility.Collapsed : Visibility.Visible;
        }

        //Summary Events

        private void ShippingTotalText_TextChanged(object sender, TextChangedEventArgs e)
        {
            CalculateAndDisplayTotal();
        }

        private void TaxText_TextChanged(object sender, TextChangedEventArgs e)
        {
            CalculateAndDisplayTotal();
        }


        //HELPER FUNCTIONS:

        //Fetches the unit price from the Link (if a customer is already selected)
        private string GetUnitPrice()
        {
            if (_selectedCustomer == null || _temporaryPart == null)
            {
                return "";
            }

            PartCompany? pc = LinkHelper.FindExistingLink(_temporaryPart, _selectedCustomer);

            if (pc == null)
            {
                return "";
            }

            string latestPrice = PriceHelper.GetLatestPrice(pc.Id);

            //Preserves placeholder text
            if (latestPrice == "$0.00")
            {
                return "";
            }

            return latestPrice;
        }

        //Calculates total. Applies visual changes to subtotal and total.
        private void CalculateAndDisplayTotal()
        {
            //Calculate subtotal regardless of shipping and sales tax
            decimal subtotal = 0;

            foreach (ListViewItem item in ProFormaItemsList.Items)
            {
                ProFormaItem? pfItem = (item.Tag as ProFormaItemRowData)?.Item;

                //Safety
                if (pfItem == null)
                {
                    return;
                }

                subtotal += (pfItem.UnitPrice * pfItem.Quantity);
            }

            SubtotalText.Text = subtotal.ToString("C");

            //Return if shipping or tax are empty
            if (ShippingTotalText.Text == "" || TaxText.Text == "")
            {
                return;
            }

            //Calculate total
            decimal shipping;
            decimal tax;

            if (!decimal.TryParse(ShippingTotalText.Text, out shipping))
            {
                shipping = 0;
            }

            if (!decimal.TryParse(TaxText.Text, out tax))
            {
                tax = 0;
            }

            decimal total = subtotal + (subtotal * (tax / 100)) + shipping;

            ProFormaTotalText.Text = total.ToString("C");
        }

        //Applies changes to the actual proformaItem and the list view item's details
        private void EditProFormaItem(ProFormaItemRowData data, int quantity, decimal unitPrice)
        {
            ProFormaItem pfItem = data.Item;

            pfItem.Quantity = quantity;
            pfItem.UnitPrice = unitPrice;

            //Change the listview item information
            data.QuantityText.Text = quantity.ToString();
            data.UnitPriceText.Text = unitPrice.ToString("C");
            data.TotalText.Text = (quantity * unitPrice).ToString("C");
        }

        //Creates the actual proformaitem AND list view item unless it already exists
        private bool CreateProFormaItem(Part part, int quantity, decimal unitPrice)
        {
            ProFormaItem proFormaItem = new ProFormaItem();

            proFormaItem.PartId = part.Id;
            proFormaItem.Quantity = quantity;
            proFormaItem.UnitPrice = unitPrice;

            //Check if part id is already in the pfi list
            foreach (ListViewItem itm in ProFormaItemsList.Items)
            {
                int? itmPartId = (itm.Tag as ProFormaItemRowData)?.Item.PartId;

                if (itmPartId == part.Id)
                {
                    return false;
                }
            }

            ListViewItem item = new ListViewItem();

            item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            item.Padding = new Thickness(0);


            Border rowBorder = new Border
            {
                BorderBrush = NovaAppearance.Brush("Border"),

                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 8, 10, 8)
            };


            Grid rowGrid = new Grid
            {
                ColumnSpacing = 0
            };


            //PART NUMBER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1.2, GridUnitType.Star)
            });

            //DIVIDER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(18)
            });

            //DESCRIPTION
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(2, GridUnitType.Star)
            });

            //DIVIDER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(18)
            });

            //QUANTITY
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(0.7, GridUnitType.Star)
            });

            //DIVIDER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(18)
            });

            //UNIT PRICE
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(0.9, GridUnitType.Star)
            });

            //DIVIDER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(18)
            });

            //TOTAL
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(0.9, GridUnitType.Star)
            });

            //DIVIDER
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(18)
            });

            //ACTIONS
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(90)
            });


            //PART NUMBER
            TextBlock partNumberText = new TextBlock
            {
                Text = part.PrimaryPartNumber,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(4, 0, 8, 0)
            };

            Grid.SetColumn(partNumberText, 0);


            //DESCRIPTION
            TextBlock descriptionText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(part.Description) ? "No Description" : part.Description,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,

                //Extra space on the right intentionally makes
                //the ellipsis appear before it gets too close to Qty.
                Margin = new Thickness(8, 0, 20, 0)
            };

            if (!string.IsNullOrWhiteSpace(part.Description))
            {
                ToolTipService.SetToolTip(descriptionText, part.Description);
            }

            Grid.SetColumn(descriptionText, 2);


            //QUANTITY
            TextBlock quantityText = new TextBlock
            {
                Text = quantity.ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Grid.SetColumn(quantityText, 4);


            //UNIT PRICE
            TextBlock unitPriceText = new TextBlock
            {
                Text = unitPrice.ToString("C"),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Grid.SetColumn(unitPriceText, 6);


            //TOTAL
            TextBlock totalText = new TextBlock
            {
                Text = (quantity * unitPrice).ToString("C"),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };

            Grid.SetColumn(totalText, 8);


            //DIVIDERS
            for (int column = 1; column <= 9; column += 2)
            {
                Rectangle divider = new Rectangle
                {
                    Width = 1,
                    Fill = NovaAppearance.Brush("Border"),

                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Margin = new Thickness(0, 2, 0, 2)
                };

                Grid.SetColumn(divider, column);
                rowGrid.Children.Add(divider);
            }


            //ACTION BUTTONS
            StackPanel actionPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };


            Button editButton = new Button
            {
                Content = new SymbolIcon(Symbol.Edit),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8),
                Tag = item
            };

            ToolTipService.SetToolTip(editButton, "Edit item");


            Button removeButton = new Button
            {
                Content = new SymbolIcon(Symbol.Delete),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8),
                Tag = item
            };

            ToolTipService.SetToolTip(removeButton, "Remove item");


            editButton.Click += EditProFormaItem_Click;
            removeButton.Click += RemoveProFormaItem_Click;


            actionPanel.Children.Add(editButton);
            actionPanel.Children.Add(removeButton);

            Grid.SetColumn(actionPanel, 10);


            rowGrid.Children.Add(partNumberText);
            rowGrid.Children.Add(descriptionText);
            rowGrid.Children.Add(quantityText);
            rowGrid.Children.Add(unitPriceText);
            rowGrid.Children.Add(totalText);
            rowGrid.Children.Add(actionPanel);


            rowBorder.Child = rowGrid;
            item.Content = rowBorder;

            item.Tag = new ProFormaItemRowData
            {
                Item = proFormaItem,
                Part = part,
                QuantityText = quantityText,
                UnitPriceText = unitPriceText,
                TotalText = totalText
            };

            ProFormaItemsList.Items.Add(item);

            return true;
        }

        //Clears all fields and lists on the proforma sheet
        private void ClearAllFields()
        {
            //Reset state variables
            _selectedCustomer = null;
            SelectedCustomerText.Text = "No Customer Selected";
            DisplayCustomerPhone(null);
            _selectedProForma = null;
            DeleteRecordButton.IsEnabled = false;
            _temporaryPart = null;

            //Clear Pro Forma fields
            ProFormaNumberText.Text = "";
            ProFormaDatePicker.Date = null;
            ProFormaTermsText.Text = NovaAppearance.Preferences.DefaultPaymentTerms;
            ProFormaNotesText.Text = "";
            ShipToText.Text = "";

            //Clear customer search
            ProFormaSearchBar.Text = "";
            ProFormaSearchResults.ItemsSource = null;

            //Summary Fields
            SubtotalText.Text = "$0.00";
            ShippingTotalText.Text = "";
            TaxText.Text = NovaAppearance.Preferences.DefaultSalesTaxText;
            ProFormaTotalText.Text = "$0.00";

            //Clear item list
            ProFormaItemsList.Items.Clear();
        }

        //Searches the database for an already existing invoice
        private List<Invoice> SearchForExistingInvoice(int proFormaId)
        {
            using NovaDbContext context = new NovaDbContext();

            //Get all invoices with that ID
            return context.Invoices.Where(i => i.SourceProFormaId == proFormaId).ToList();
        }

        //Creates the selection list for chosing an invoice
        private ListView CreateInvoiceSelectionList(List<Invoice> invoices)
        {
            ListView list = new ListView
            {
                SelectionMode = ListViewSelectionMode.Single,
                MaxHeight = 320,
                MinWidth = 320
            };

            foreach (Invoice invoice in invoices)
            {
                ListViewItem item = new ListViewItem
                {
                    Tag = invoice,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(0, 4, 0, 4)
                };

                Border border = new Border
                {
                    Background = NovaAppearance.Brush("Section"),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(14)
                };

                Grid grid = new Grid();

                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel information = new StackPanel
                {
                    Spacing = 6
                };

                TextBlock invoiceNumber = new TextBlock
                {
                    Text = invoice.InvoiceNumber,
                    FontSize = NovaAppearance.TextSize(16),
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = NovaAppearance.Brush("Text")
                };

                TextBlock invoiceDate = new TextBlock
                {
                    Text = invoice.Date.ToString("MMM dd, yyyy"),
                    FontSize = NovaAppearance.TextSize(13),
                    Foreground = NovaAppearance.Brush("Muted")
                };

                TextBlock status = new TextBlock
                {
                    Text = invoice.Status,
                    FontSize = NovaAppearance.TextSize(12),
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = NovaAppearance.Brush("AccentText")
                };

                Border statusBadge = new Border
                {
                    Background = NovaAppearance.Brush("Selected"),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 5, 10, 5),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = status
                };

                information.Children.Add(invoiceNumber);
                information.Children.Add(invoiceDate);

                Grid.SetColumn(information, 0);
                Grid.SetColumn(statusBadge, 1);

                grid.Children.Add(information);
                grid.Children.Add(statusBadge);

                border.Child = grid;
                item.Content = border;

                list.Items.Add(item);
            }

            return list;
        }

    }
}
