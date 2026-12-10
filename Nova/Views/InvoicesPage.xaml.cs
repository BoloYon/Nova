using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.EntityFrameworkCore;
using Nova.Data;
using Nova.Data.Models;
using Nova.Helpers;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Nova.Views;


public sealed partial class InvoicesPage : Page
{
    private Invoice? _selectedInvoice;
    private Company? _selectedCustomer;
    private bool _suggestDueDate = true;
    private bool _settingInvoiceDates;



    public InvoicesPage()
    {
        InitializeComponent();
    }

    //EVENT HANDLERS:

    //Handle navigation event
    protected override void OnNavigatedTo(NavigationEventArgs var)
    {
        base.OnNavigatedTo(var);

        ClearAllFields();

        if(var.Parameter is ProForma pf)
        {
            //Create a new invoice from the pro forma
            CreateInvoiceFromProForma(pf);
        }

        else if(var.Parameter is Invoice inv)
        {
            //Load an existing invoice
            LoadInvoice(inv.Id);
        }
    }

    private async void DeleteRecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedInvoice is not { Id: > 0, Status: "Draft" } selected)
        {
            return;
        }

        if (!await DialogHelper.ConfirmDeleteRecord(this.XamlRoot, $"invoice {selected.InvoiceNumber}"))
        {
            return;
        }

        try
        {
            using NovaDbContext context = new NovaDbContext();

            //Check the saved record and delete it in one database command
            int deleted = context.Invoices
                    .Where(i => i.Id == selected.Id && i.Status == "Draft")
                    .ExecuteDelete();

            if (deleted == 0)
            {
                await DialogHelper.ShowDeleteError(this.XamlRoot, "Only saved draft invoices can be deleted.");
                return;
            }

            ClearAllFields();
        }
        catch (Exception ex)
        {
            await DialogHelper.ShowDeleteError(this.XamlRoot, ex.InnerException?.Message ?? ex.Message);
        }
    }

    private async void NewInvoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (await DialogHelper.ConfirmClearAsync(this.XamlRoot, "invoice"))
        {
            ClearAllFields();
        }
    }

    private void InvoiceDate_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        SuggestDueDate();
    }

    private void InvoiceTerms_TextChanged(object sender, TextChangedEventArgs e)
    {
        SuggestDueDate();
    }

    private void InvoiceDueDate_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (!_settingInvoiceDates)
        {
            _suggestDueDate = false;
        }

        UpdateAutomaticOverdue();
    }

    private void InvoiceStatus_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateAutomaticOverdue();
    }

    private void UpdateAutomaticOverdue()
    {
        if (AutomaticOverdueText == null || InvoiceDueDatePicker == null || InvoiceStatusComboBox == null)
        {
            return;
        }

        string status = (InvoiceStatusComboBox.SelectedItem as ComboBoxItem)?.Content as string ?? "";
        bool overdue = InvoiceFollowUpHelper.IsAutomaticallyOverdue(status, InvoiceDueDatePicker.Date?.Date, DateTime.Today);
        AutomaticOverdueText.Visibility = overdue ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void LogFollowUp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedInvoice is not { Id: > 0 } selected)
        {
            return;
        }

        CalendarDatePicker datePicker = new CalendarDatePicker
        {
            Header = "Contact date",
            Date = DateTimeOffset.Now.Date,
            MaxDate = DateTimeOffset.Now.Date
        };

        TextBox note = new TextBox
        {
            Header = "Note",
            PlaceholderText = "What did they say?",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 72
        };

        ContentDialog dialog = DialogHelper.CreateDialog($"Log follow-up for {selected.InvoiceNumber}", "Save Follow-Up", "Cancel", this.XamlRoot);
        dialog.Content = new StackPanel { Spacing = 12, Children = { datePicker, note } };
        dialog.PrimaryButtonClick += (sender, args) =>
        {
            if (datePicker.Date == null)
            {
                args.Cancel = true;
                datePicker.Focus(FocusState.Programmatic);
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || datePicker.Date is not DateTimeOffset date)
        {
            return;
        }

        try
        {
            using NovaDbContext context = new NovaDbContext();
            string followUpNote = note.Text.Trim();
            DateTime contactDate = date.Date;

            //Record contact without saving other edits currently on the form
            int updated = context.Invoices.Where(i => i.Id == selected.Id)
                    .ExecuteUpdate(fields => fields
                        .SetProperty(i => i.LastFollowUpDate, contactDate)
                        .SetProperty(i => i.LastFollowUpNote, followUpNote));

            if (updated == 0)
            {
                throw new InvalidOperationException("The saved invoice could not be found.");
            }

            selected.LastFollowUpDate = contactDate;
            selected.LastFollowUpNote = followUpNote;
            DisplayFollowUp();
        }
        catch (Exception ex)
        {
            ContentDialog error = DialogHelper.CreateDialog("Could not save follow-up", "", "Okay", this.XamlRoot);
            error.Content = ex.InnerException?.Message ?? ex.Message;
            await error.ShowAsync();
        }
    }

    private void SuggestDueDate()
    {
        if (_settingInvoiceDates || !_suggestDueDate || InvoiceDueDatePicker == null ||
            InvoiceDatePicker == null || InvoiceTermsText == null)
        {
            return;
        }

        DateTime? suggestion = InvoiceDatePicker.Date is DateTimeOffset invoiceDate
            ? InvoiceFollowUpHelper.SuggestDueDate(invoiceDate.Date, InvoiceTermsText.Text)
            : null;

        _settingInvoiceDates = true;
        InvoiceDueDatePicker.Date = suggestion.HasValue ? new DateTimeOffset(suggestion.Value) : null;
        _settingInvoiceDates = false;
    }

    private void DisplayFollowUp()
    {
        LogFollowUpButton.IsEnabled = _selectedInvoice is { Id: > 0 };
        LastFollowUpText.Text = InvoiceFollowUpHelper.LastFollowUpText(_selectedInvoice?.LastFollowUpDate);
        LastFollowUpNoteText.Text = _selectedInvoice?.LastFollowUpNote ?? "";
        LastFollowUpNoteText.Visibility = LastFollowUpNoteText.Text == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShippingTotalText_TextChanged(object sender, TextChangedEventArgs e)
    {
        CalculateAndDisplayTotal();
    }

    private void TaxText_TextChanged(object sender, TextChangedEventArgs e)
    {
        CalculateAndDisplayTotal();
    }

    //Invoice Events
    private void InvoiceSearchBar_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (InvoiceSearchBar.FocusState != FocusState.Unfocused)
        {
            LoadInvoiceSearchResults();
        }
    }

    private void InvoiceSearchBar_GotFocus(object sender, RoutedEventArgs e)
    {
        LoadInvoiceSearchResults();
    }

    private void InvoiceSearchBar_LostFocus(object sender, RoutedEventArgs e)
    {
        InvoiceSearchResults.Visibility = Visibility.Collapsed;
    }

    private void InvoiceSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ListViewItem? item = InvoiceSearchResults.SelectedItem as ListViewItem;

        if (item?.Tag is Invoice inv)
        {
            LoadInvoice(inv.Id);
            InvoiceSearchResults.Visibility = Visibility.Collapsed;
        }
    }

    private async void PrintOrExport_Click(object sender, RoutedEventArgs e)
    {
        await DocumentOutput.OpenAsync(this.XamlRoot, _selectedInvoice?.Id ?? 0, invoice: true);
    }

    private async void SaveInvoiceButton_Click(object sender, RoutedEventArgs e)
    {
        ContentDialog dialog = DialogHelper.CreateDialog("ERROR", "", "Okay", this.XamlRoot);
        ComboBoxItem? status = InvoiceStatusComboBox.SelectedItem as ComboBoxItem;
        string message = "";

        //Validations
        if (string.IsNullOrWhiteSpace(InvoiceNumberText.Text))
        {
            message = "Invoice number cannot be empty.";
        }
        else if (InvoiceDatePicker.Date == null)
        {
            message = "You must choose a date.";
        }
        else if (string.IsNullOrWhiteSpace(InvoiceTermsText.Text))
        {
            message = "Terms cannot be empty.";
        }
        else if (_selectedCustomer == null)
        {
            message = "A customer must be selected.";
        }
        else if (string.IsNullOrWhiteSpace(ShipToText.Text))
        {
            message = "Ship To address cannot be empty.";
        }
        else if (InvoiceItemsList.Items.Count == 0)
        {
            message = "Please add at least one part under Invoice Items.";
        }
        else if (status?.Content is not string)
        {
            message = "You must choose a status.";
        }

        bool validShipping = decimal.TryParse(ShippingTotalText.Text, out decimal shipping);
        bool validTax = decimal.TryParse(TaxText.Text, out decimal tax);

        if (message == "" && !validShipping)
        {
            message = "Shipping must be a valid number.";
        }
        else if (message == "" && !validTax)
        {
            message = "Sales tax must be a valid number.";
        }

        if (message != "")
        {
            dialog.Content = message;
            await dialog.ShowAsync();
            return;
        }

        try
        {
            using NovaDbContext context = new NovaDbContext();

            int invoiceId = _selectedInvoice?.Id ?? 0;
            Invoice? inv;

            //Determine whether this is a new or existing invoice
            if (invoiceId == 0)
            {
                inv = new Invoice();
                context.Invoices.Add(inv);
            }
            else
            {
                inv = context.Invoices.Include(i => i.Items).FirstOrDefault(i => i.Id == invoiceId);

                if (inv == null)
                {
                    dialog.Content = "Invoice could not be found.";
                    await dialog.ShowAsync();
                    return;
                }
            }

            //Fill invoice information
            inv.InvoiceNumber = InvoiceNumberText.Text.Trim();
            inv.Date = InvoiceDatePicker.Date!.Value.DateTime;
            inv.Terms = InvoiceTermsText.Text.Trim();
            inv.DueDate = InvoiceDueDatePicker.Date?.Date;
            inv.Notes = InvoiceNotesText.Text.Trim();
            inv.CustomerId = _selectedCustomer!.Id;
            inv.SourceProFormaId = _selectedInvoice?.SourceProFormaId;
            inv.ShippingAddress = ShipToText.Text.Trim();
            inv.ShippingCost = shipping;
            inv.SalesTaxRate = tax;
            inv.Status = (string)status!.Content;

            //Remove items deleted from the list
            List<InvoiceItem> items = InvoiceItemsList.Items
                .Cast<ListViewItem>()
                .Select(row => (InvoiceItem)row.Tag)
                .ToList();

            foreach (InvoiceItem dbItem in inv.Items.ToList())
            {
                if (!items.Any(i => i.Id == dbItem.Id))
                {
                    context.InvoiceItems.Remove(dbItem);
                }
            }

            //Add new items and update already existing ones
            foreach (InvoiceItem item in items)
            {
                if (item.Id == 0)
                {
                    inv.Items.Add(new InvoiceItem
                    {
                        PartId = item.PartId,
                        Quantity = item.Quantity,
                        UnitPrice = item.UnitPrice
                    });
                }
                else
                {
                    InvoiceItem dbItem = inv.Items.First(i => i.Id == item.Id);
                    dbItem.Quantity = item.Quantity;
                    dbItem.UnitPrice = item.UnitPrice;
                }
            }

            context.SaveChanges();
            LoadInvoice(inv.Id);

            dialog.Title = "SUCCESS";
            dialog.Content = invoiceId == 0 ? "Invoice was saved." : "Invoice was updated.";
        }
        catch (Exception ex)
        {
            dialog.Content = ex.InnerException?.Message ?? ex.Message;
        }

        await dialog.ShowAsync();
    }


    //Customer Events
    private void CustomerSearchBar_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (CustomerSearchBar.FocusState != FocusState.Unfocused)
        {
            LoadCustomerSearchResults();
        }
    }

    private void CustomerSearchBar_GotFocus(object sender, RoutedEventArgs e)
    {
        LoadCustomerSearchResults();
    }

    private void CustomerSearchBar_LostFocus(object sender, RoutedEventArgs e)
    {
        CustomerSearchResults.Visibility = Visibility.Collapsed;
    }

    private void CustomerSearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ListViewItem? item = CustomerSearchResults.SelectedItem as ListViewItem;

        if (item?.Tag is Company customer)
        {
            DisplayCustomer(customer);
            CustomerSearchResults.Visibility = Visibility.Collapsed;
        }
    }


    //Invoice Item Events
    private async void AddPartButton_Click(object sender, RoutedEventArgs e)
    {
        await ShowPartDialog();
    }

    private async void EditInvoiceItem_Click(object sender, RoutedEventArgs e)
    {
        Button button = (Button)sender;
        InvoiceItem item = (InvoiceItem)button.Tag;

        await ShowPartDialog(item);
    }

    private async void RemoveInvoiceItem_Click(object sender, RoutedEventArgs e)
    {
        Button button = (Button)sender;
        InvoiceItem item = (InvoiceItem)button.Tag;

        if (!(await DialogHelper.ConfirmDeleteItem(this.XamlRoot, "Invoice item")))
        {
            return;
        }

        //Remove the row now and apply the deletion when the invoice is saved
        ListViewItem row = InvoiceItemsList.Items.Cast<ListViewItem>().First(r => r.Tag == item);
        InvoiceItemsList.Items.Remove(row);

        CalculateAndDisplayTotal();
    }


    //HELPER FUNCTIONS

    private void LoadInvoiceSearchResults()
    {
        if (InvoiceSearchResults == null)
        {
            return;
        }

        InvoiceSearchResults.Items.Clear();

        string text = InvoiceSearchBar.Text.Trim().ToLower();

        if (text == "")
        {
            InvoiceSearchResults.Visibility = Visibility.Collapsed;
            return;
        }

        using NovaDbContext context = new NovaDbContext();

        //Search by invoice number or customer information
        List<Invoice> invoices = context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Where(i => i.InvoiceNumber.ToLower().Contains(text) ||
                i.Customer.Name.ToLower().Contains(text) ||
                i.Customer.ContactName.ToLower().Contains(text) ||
                i.Customer.CompanyNumber.ToLower().Contains(text))
            .OrderBy(i => i.InvoiceNumber)
            .ToList();

        foreach (Invoice inv in invoices)
        {
            InvoiceSearchResults.Items.Add(new ListViewItem
            {
                Content = $"{inv.InvoiceNumber}  [{inv.Customer.Name}]",
                Tag = inv
            });
        }

        InvoiceSearchResults.Visibility = invoices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadCustomerSearchResults()
    {
        if (CustomerSearchResults == null)
        {
            return;
        }

        using NovaDbContext context = new NovaDbContext();

        SearchHelper.LoadSearchList(CustomerSearchResults, context.Companies, CustomerSearchBar.Text, SearchHelper.CompanyFilter.Customer, hideOnEmpty: false);
        CustomerSearchResults.Visibility = CustomerSearchResults.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DisplayCustomer(Company customer)
    {
        _selectedCustomer = customer;
        string selectedCustomer = customer.Name;

        if (!string.IsNullOrWhiteSpace(customer.ContactName))
        {
            selectedCustomer += $" - {customer.ContactName}";
        }

        SelectedCustomerText.Text = selectedCustomer;

        string phone = customer.Phone.Trim();
        SelectedCustomerPhoneText.Text = phone == "" ? "No phone number on file" : $"Phone: {phone}";
        SelectedCustomerPhoneText.Visibility = Visibility.Visible;
    }

    private async Task ShowPartDialog(InvoiceItem? item = null)
    {
        DialogHelper.ProFormaPartDialogParts dialogParts = DialogHelper.CreateProFormaPartDialog(this.XamlRoot);
        ContentDialog dialog = dialogParts.Dialog;
        Part? selectedPart = item?.Part;

        if (item == null)
        {
            dialogParts.PartSearchBar.TextChanged += (sender, e) => LoadPartSearchResults(dialogParts);
            dialogParts.PartSearchBar.GotFocus += (sender, e) => LoadPartSearchResults(dialogParts);
            dialogParts.PartSearchBar.LostFocus += (sender, e) => dialogParts.PartSearchResults.Visibility = Visibility.Collapsed;

            dialogParts.PartSearchResults.SelectionChanged += (sender, e) =>
            {
                ListViewItem? row = dialogParts.PartSearchResults.SelectedItem as ListViewItem;

                if (row?.Tag is Part part)
                {
                    selectedPart = part;
                    dialogParts.SelectedPartText.Text = $"{part.PrimaryPartNumber} - {part.PartName}";
                    dialogParts.UnitPriceTextBox.Text = GetUnitPrice(part);
                }
            };
        }
        else
        {
            //Fill in the fields and hide search when editing
            dialog.Title = "Edit Invoice Item";
            dialog.PrimaryButtonText = "Save Changes";
            dialogParts.TopDivider.Visibility = Visibility.Collapsed;
            dialogParts.SearchBarLabel.Visibility = Visibility.Collapsed;
            dialogParts.PartSearchBar.Visibility = Visibility.Collapsed;
            dialogParts.PartSearchResults.Visibility = Visibility.Collapsed;
            dialogParts.SelectedPartText.Text = $"{item.Part.PrimaryPartNumber} - {item.Part.PartName}";
            dialogParts.QuantityTextBox.Text = item.Quantity.ToString();
            dialogParts.UnitPriceTextBox.Text = item.UnitPrice.ToString("0.00");
        }

        int quantity = 1;
        decimal unitPrice = 0;

        dialog.PrimaryButtonClick += (sender, e) =>
        {
            string error = "";

            if (selectedPart == null)
            {
                error = "A part must be selected.";
            }
            else if (!PriceHelper.TryParsePriceEntry(dialogParts.UnitPriceTextBox.Text, out unitPrice))
            {
                error = "You must enter a valid price.";
            }
            else if (dialogParts.QuantityTextBox.Text != "" &&
                (!int.TryParse(dialogParts.QuantityTextBox.Text, out quantity) || quantity <= 0))
            {
                error = "You must enter a valid quantity.";
            }
            else if (item == null && InvoiceItemsList.Items.Cast<ListViewItem>()
                .Any(row => ((InvoiceItem)row.Tag).PartId == selectedPart.Id))
            {
                error = "Invoice item already exists.";
            }

            if (dialogParts.QuantityTextBox.Text == "")
            {
                quantity = 1;
            }

            dialogParts.ErrorText.Text = error;
            e.Cancel = error != "";
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        if (item == null)
        {
            InvoiceItemsList.Items.Add(CreateInvoiceItemRow(new InvoiceItem
            {
                PartId = selectedPart!.Id,
                Part = selectedPart,
                Quantity = quantity,
                UnitPrice = unitPrice
            }));
        }
        else
        {
            item.Quantity = quantity;
            item.UnitPrice = unitPrice;

            //Update the row in place
            ListViewItem row = InvoiceItemsList.Items.Cast<ListViewItem>().First(r => r.Tag == item);
            int index = InvoiceItemsList.Items.IndexOf(row);
            InvoiceItemsList.Items[index] = CreateInvoiceItemRow(item);
        }

        CalculateAndDisplayTotal();
    }

    private void LoadPartSearchResults(DialogHelper.ProFormaPartDialogParts dialogParts)
    {
        using NovaDbContext context = new NovaDbContext();

        SearchHelper.LoadPartSearchList(dialogParts.PartSearchResults, context.Parts, dialogParts.PartSearchBar.Text, limit: SearchHelper.PartPickerLimit);
        dialogParts.PartSearchResults.Visibility = Visibility.Visible;
    }

    //Fetches the unit price from the Link if a customer is selected
    private string GetUnitPrice(Part part)
    {
        if (_selectedCustomer == null)
        {
            return "";
        }

        PartCompany? pc = LinkHelper.FindExistingLink(part, _selectedCustomer);

        if (pc == null)
        {
            return "";
        }

        string latestPrice = PriceHelper.GetLatestPrice(pc.Id);

        //Preserves placeholder text
        return latestPrice == "$0.00" ? "" : latestPrice;
    }



    //Create a draft using the selected pro forma
    private void CreateInvoiceFromProForma(ProForma pf)
    {
        Invoice inv = new Invoice
        {
            CustomerId = pf.CustomerId,
            Customer = pf.Customer,
            SourceProFormaId = pf.Id,
            SourceProForma = pf,
            Date = DateTime.Today,
            Terms = pf.Terms,
            Notes = pf.Notes,
            ShippingAddress = pf.ShippingAddress,
            ShippingCost = pf.ShippingCost,
            SalesTaxRate = pf.SalesTaxRate
        };

        //Copy the parts and prices into new invoice items
        foreach (ProFormaItem pfItem in pf.Items)
        {
            inv.Items.Add(new InvoiceItem
            {
                Invoice = inv,
                PartId = pfItem.PartId,
                Part = pfItem.Part,
                Quantity = pfItem.Quantity,
                UnitPrice = pfItem.UnitPrice
            });
        }

        DisplayInvoice(inv);
    }

    //Reload everything the invoice needs
    private void LoadInvoice(int invoiceId)
    {
        using NovaDbContext context = new NovaDbContext();

        Invoice? inv = context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.SourceProForma)
            .Include(i => i.Items)
                .ThenInclude(i => i.Part)
            .FirstOrDefault(i => i.Id == invoiceId);

        if (inv == null)
        {
            return;
        }

        DisplayInvoice(inv);
    }

    //Fill the invoice fields and item list
    private void DisplayInvoice(Invoice inv)
    {
        _selectedInvoice = inv;
        DeleteRecordButton.IsEnabled = _selectedInvoice is { Id: > 0, Status: "Draft" };

        //Fill invoice information
        InvoiceNumberText.Text = inv.InvoiceNumber;
        _settingInvoiceDates = true;
        _suggestDueDate = inv.Id == 0 && inv.DueDate == null;
        InvoiceDatePicker.Date = new DateTimeOffset(inv.Date);
        InvoiceTermsText.Text = inv.Terms;
        InvoiceDueDatePicker.Date = inv.DueDate.HasValue ? new DateTimeOffset(inv.DueDate.Value) : null;
        _settingInvoiceDates = false;
        SuggestDueDate();
        DisplayFollowUp();
        InvoiceNotesText.Text = inv.Notes;
        ShipToText.Text = inv.ShippingAddress;
        ShippingTotalText.Text = inv.ShippingCost.ToString("0.00");
        TaxText.Text = inv.SalesTaxRate.ToString("0.00");

        InvoiceStatusComboBox.SelectedItem = InvoiceStatusComboBox.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(i => (i.Content as string) == inv.Status);
        UpdateAutomaticOverdue();

        //Fill customer information
        DisplayCustomer(inv.Customer);

        //Show the source pro forma if there is one
        SourceProFormaText.Text = inv.SourceProForma?.ProformaNumber ?? "";
        ProFormaSourceBanner.Visibility = inv.SourceProForma != null ? Visibility.Visible : Visibility.Collapsed;

        //Reload invoice items
        InvoiceItemsList.Items.Clear();

        foreach (InvoiceItem invItem in inv.Items)
        {
            InvoiceItemsList.Items.Add(CreateInvoiceItemRow(invItem));
        }

        CalculateAndDisplayTotal();
    }

    private ListViewItem CreateInvoiceItemRow(InvoiceItem invItem)
    {
        Grid rowGrid = new Grid();
        double[] widths = { 1.2, 2, 0.7, 0.9, 0.9 };
        string[] values =
        {
            invItem.Part.PrimaryPartNumber,
            string.IsNullOrWhiteSpace(invItem.Part.Description) ? "No Description" : invItem.Part.Description,
            invItem.Quantity.ToString(),
            invItem.UnitPrice.ToString("C"),
            (invItem.Quantity * invItem.UnitPrice).ToString("C")
        };

        //Match the invoice table columns
        for (int column = 0; column < values.Length; column++)
        {
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[column], GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });

            TextBlock valueText = new TextBlock
            {
                Text = values[column],
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = column < 2 ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            Grid.SetColumn(valueText, column * 2);
            rowGrid.Children.Add(valueText);
        }

        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        ToolTipService.SetToolTip(rowGrid.Children[1], values[1]);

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
            Padding = new Thickness(8),
            Tag = invItem
        };

        Button removeButton = new Button
        {
            Content = new SymbolIcon(Symbol.Delete),
            Padding = new Thickness(8),
            Tag = invItem
        };

        ToolTipService.SetToolTip(editButton, "Edit item");
        ToolTipService.SetToolTip(removeButton, "Remove item");

        editButton.Click += EditInvoiceItem_Click;
        removeButton.Click += RemoveInvoiceItem_Click;

        actionPanel.Children.Add(editButton);
        actionPanel.Children.Add(removeButton);
        Grid.SetColumn(actionPanel, 10);
        rowGrid.Children.Add(actionPanel);



        ListViewItem item = new ListViewItem
        {
            Content = rowGrid,
            Tag = invItem,
            Padding = new Thickness(10, 8, 10, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };

        return item;
    }

    private void CalculateAndDisplayTotal()
    {
        if (InvoiceItemsList == null || SubtotalText == null || InvoiceTotalText == null || ShippingTotalText == null || TaxText == null)
        {
            return;
        }

        decimal subtotal = InvoiceItemsList.Items.Cast<ListViewItem>()
            .Select(row => (InvoiceItem)row.Tag)
            .Sum(i => i.Quantity * i.UnitPrice);

        decimal.TryParse(ShippingTotalText.Text, out decimal shipping);
        decimal.TryParse(TaxText.Text, out decimal tax);

        SubtotalText.Text = subtotal.ToString("C");
        InvoiceTotalText.Text = (subtotal + (subtotal * (tax / 100)) + shipping).ToString("C");
    }

    //Clears all fields and lists on the invoice sheet
    private void ClearAllFields()
    {
        //Reset state variables
        _selectedCustomer = null;
        _selectedInvoice = null;
        DeleteRecordButton.IsEnabled = false;

        //Clear invoice fields
        InvoiceNumberText.Text = "";
        _settingInvoiceDates = true;
        _suggestDueDate = true;
        InvoiceDatePicker.Date = null;
        InvoiceTermsText.Text = NovaAppearance.Preferences.DefaultPaymentTerms;
        InvoiceDueDatePicker.Date = null;
        _settingInvoiceDates = false;
        DisplayFollowUp();
        InvoiceNotesText.Text = "";
        ShipToText.Text = "";
        InvoiceStatusComboBox.SelectedIndex = 0;

        //Clear searches and customer selection
        InvoiceSearchBar.Text = "";
        InvoiceSearchResults.Items.Clear();
        InvoiceSearchResults.Visibility = Visibility.Collapsed;
        CustomerSearchBar.Text = "";
        CustomerSearchResults.Items.Clear();
        CustomerSearchResults.Visibility = Visibility.Collapsed;
        SelectedCustomerText.Text = "No Customer Selected";
        SelectedCustomerPhoneText.Text = "";
        SelectedCustomerPhoneText.Visibility = Visibility.Collapsed;

        //Clear source pro forma
        SourceProFormaText.Text = "";
        ProFormaSourceBanner.Visibility = Visibility.Collapsed;

        //Clear item list
        InvoiceItemsList.Items.Clear();

        //Summary fields
        ShippingTotalText.Text = "";
        TaxText.Text = NovaAppearance.Preferences.DefaultSalesTaxText;
        CalculateAndDisplayTotal();
    }
}
