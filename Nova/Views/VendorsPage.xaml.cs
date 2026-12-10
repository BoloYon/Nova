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
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.UI.Popups;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Nova.Views
{
    public sealed partial class VendorsPage : Page
    {
        private Company? _selectedCompany = null;
        private Part? _selectedPart = null;
        private PartCompany? _selectedPartCompany = null;

        public VendorsPage()
        {
            InitializeComponent();
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
            LoadParts();
        }

        //EVENT HANDLERS:
        private async void DeleteRecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCompany is not { Id: > 0 } selected)
            {
                return;
            }

            if (!await DialogHelper.ConfirmDeleteRecord(this.XamlRoot, $"vendor {selected.Name}"))
            {
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();

                //Check the saved record and delete it in one database command
                int deleted = context.Companies
                        .Where(c => c.Id == selected.Id && c.IsVendor && !c.IsCustomer &&
                        !context.Invoices.Any(i => i.CustomerId == c.Id) &&
                        !context.ProFormas.Any(p => p.CustomerId == c.Id) &&
                        !context.PartCompanies.Any(link => link.CompanyId == c.Id))
                        .ExecuteDelete();

                if (deleted == 0)
                {
                    await DialogHelper.ShowDeleteError(this.XamlRoot, "This vendor is missing, is also a customer, or is linked to a document or part.");
                    return;
                }

                ClearAllFields();
            }
            catch (Exception ex)
            {
                await DialogHelper.ShowDeleteError(this.XamlRoot, ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async void NewVendor_Click(object sender, RoutedEventArgs args)
        {
            if (await DialogHelper.ConfirmClearAsync(this.XamlRoot, "vendor"))
            {
                ClearAllFields();
                OpenRecordEditor();
            }

            return;
        }

        private async void AddVendorCost_Click(object sender, RoutedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                await PriceHelper.CreatePriceEntry(VendorPriceHistoryList, link.Id, this.XamlRoot, "Cost");
            }
        }

        private void VendorPartList_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            ListView list = (ListView)sender;

            ListViewItem? item = list.SelectedItem as ListViewItem;

            if (item == null || item.Tag as Part == null)
            {
                return;
            }

            _selectedPart = (Part)item.Tag;

            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulatePartFields();
            }
            
        }

        private async void SaveVendor_Click(object sender, RoutedEventArgs args)
        {
            //Create dialog. Title and message will change depending on success/ error
            ContentDialog saveDialog = DialogHelper.CreateDialog("Temporary", "", "Okay", this.XamlRoot);

            TextBlock message = new TextBlock();
            message.Text = "";

            saveDialog.Content = message;

            //Validate each field
            saveDialog.Title = "ERROR";

            if (string.IsNullOrWhiteSpace(VendorNameText.Text))
            {
                message.Text = "Vendor's name cannot be empty.";
            }
            else if (string.IsNullOrWhiteSpace(VendorNumberText.Text))
            {
                message.Text = "Vendor's number cannot be empty.";
            }

            //Error occured if message is not empty
            if (message.Text != "")
            {
                await saveDialog.ShowAsync();
                return;
            }

            Company? c = _selectedCompany!;
            bool isNewCompany = false;

            if (c == null)
            {
                c = new Company();
                isNewCompany = true;
            }

            c.Name = VendorNameText.Text.Trim();
            c.CompanyNumber = VendorNumberText.Text.Trim();
            c.ContactName = ContactNameText.Text.Trim();
            c.Phone = VendorPhoneText.Text.Trim();
            c.Email = VendorEmailText.Text.Trim();
            c.Terms = VendorTermsText.Text.Trim();
            c.Address = VendorAddressText.Text.Trim();
            c.Notes = VendorNotesText.Text.Trim();

            //Tag as vendor
            c.IsVendor = true;

            using NovaDbContext context = new NovaDbContext();

            //New company -> Add
            if (isNewCompany)
            {
                context.Companies.Add(c);
            }

            //Existing company -> Update
            else
            {
                context.Companies.Update(c);
            }

            try
            {
                context.SaveChanges();

                saveDialog.Title = "SUCCESS";

                //Picks between saved vs updated
                if (isNewCompany)
                {
                    message.Text = $"'{c.Name}' was saved.";
                }
                else
                {
                    message.Text = $"'{c.Name}' was updated.";
                }

                _selectedCompany = c;
                RefreshRecordList();
                OpenRecordEditor();
                DeleteRecordButton.IsEnabled = _selectedCompany is { Id: > 0 };

            }
            catch (DbUpdateException)
            {
                saveDialog.Title = "ERROR";

                if (isNewCompany)
                {
                    message.Text = $"'{c.Name}' was not saved.";
                }
                else
                {
                    message.Text = $"'{c.Name}' was not updated.";
                }
            }

            await saveDialog.ShowAsync();

        }

        private void VendorSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            RefreshRecordList();
        }

        private void VendorPartSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadPartSearchList(VendorPartList, context.Parts, VendorPartSearchBar.Text, limit: SearchHelper.PartPickerLimit);
        }

        private void VendorSearchResult_SelectionChanged(object sender, SelectionChangedEventArgs args)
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

            PopulateVendorFields();

            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulatePartFields();
            }
        }

        private async void SaveVendorPartNumber_Click(object sender, RoutedEventArgs args)
        {
            ContentDialog d = DialogHelper.CreateDialog("TEMPORARY", "", "Okay", this.XamlRoot);
            TextBlock msg = new TextBlock();
            d.Content = msg;

            if (_selectedCompany == null || _selectedPart == null)
            {
                d.Title = "ERROR";
                msg.Text = "Vendor and Part must BOTH be selected.";
                await d.ShowAsync();

                return;
            }

            PartCompany? pc = _selectedPartCompany;
            bool success;

            //Create a new link
            if (pc == null)
            {
                pc = await LinkHelper.CreateNewLink(this.XamlRoot, VendorPartNumberText.Text, _selectedCompany.Id, _selectedPart.Id, "Vendor");

                success = (pc != null);
            }
            //Update existing link
            else
            {
                success = await LinkHelper.UpdateLink(this.XamlRoot, VendorPartNumberText.Text, pc, "Vendor", LinkHelper.PageType.Company);
            }

            if (success)
            {
                _selectedPartCompany = pc;
                RefreshLinkedRecords();
            }

        }

        //HELPER FUNCTIONS:
        
        //Resets all fields on vendors page
        private void ClearAllFields()
        {
            VendorSearchBar.Text = "";
            VendorSearchResults.Items.Clear();

            VendorNameText.Text = "";
            VendorNumberText.Text = "";
            ContactNameText.Text = "";
            VendorPhoneText.Text = "";
            VendorEmailText.Text = "";
            VendorTermsText.Text = "";
            VendorAddressText.Text = "";
            VendorNotesText.Text = "";

            VendorPartSearchBar.Text = "";
            VendorPartList.Items.Clear();
            LoadParts();

            SelectedVendorPartText.Text = "No Part Selected";
            VendorPartNumberText.Text = "";
            VendorPriceHistoryList.Items.Clear();

            _selectedCompany = null;
            DeleteRecordButton.IsEnabled = false;
            _selectedPart = null;
            _selectedPartCompany = null;
            _recordEditorOpen = false;
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
        }

        private void PopulateVendorFields()
        {
            //Grab company
            Company c = _selectedCompany!;

            //Populate fields
            VendorNameText.Text = c.Name;
            VendorNumberText.Text = c.CompanyNumber;
            ContactNameText.Text = c.ContactName;
            VendorPhoneText.Text = c.Phone;
            VendorEmailText.Text = c.Email;
            VendorTermsText.Text = c.Terms;
            VendorAddressText.Text = c.Address;
            VendorNotesText.Text = c.Notes;
        }
        private void PopulatePartFields()
        {
            //Company and Part are never null when this function is called

            SelectedVendorPartText.Text = $"{_selectedPart!.PrimaryPartNumber} - {_selectedPart!.PartName}";

            PartCompany? pc = LinkHelper.FindExistingLink(_selectedPart!, _selectedCompany!);

            //If null, it's a new link
            if (pc == null)
            {
                VendorPartNumberText.Text = "";
                _selectedPartCompany = null;

                return;
            }

            VendorPartNumberText.Text = pc.CompanyPartNumber;


            _selectedPartCompany = pc;
        }

        //Loads the first part results when opening the vendor page
        private void LoadParts()
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadPartSearchList(VendorPartList, context.Parts, "", limit: SearchHelper.PartPickerLimit);
        }

        private bool _recordEditorOpen;
        private bool _narrowRecordLayout;
        private bool _recordLayoutInitialized;

        private void RecordLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            _narrowRecordLayout = e.NewSize.Width < 720;
            UpdateRecordLayout();

            if (!_recordLayoutInitialized && !_narrowRecordLayout && !_recordEditorOpen &&
                VendorSearchResults.Items.Count > 0)
            {
                VendorSearchResults.SelectedItem = VendorSearchResults.Items.OfType<ListViewItem>().FirstOrDefault(row => row.Tag is Company);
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
            VendorSearchResults.SelectedItem = null;
            UpdateRecordLayout();
            VendorSearchBar.Focus(FocusState.Programmatic);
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
            bool archived = _selectedCompany?.IsVendorArchived == true;
            ArchiveRecordAction.Text = archived ? "Restore vendor" : "Archive vendor";
            if (archived)
            {
                RecordCode.Text = string.IsNullOrWhiteSpace(RecordCode.Text) ? "Archived" : $"{RecordCode.Text} · Archived";
            }
            RefreshLinkedRecords();
            UpdateRecordLayout();
        }

        private void ArchiveFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (VendorSearchResults != null)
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

            bool archive = !record.IsVendorArchived;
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
                        .Where(i => i.Id == record.Id && i.IsVendor && i.IsVendorArchived != archive)
                        .ExecuteUpdate(setters => setters.SetProperty(i => i.IsVendorArchived, archive));

                if (changed == 0)
                {
                    throw new InvalidOperationException("The record has already changed. Select it again and retry.");
                }

                record.IsVendorArchived = archive;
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
            SearchHelper.LoadCompanySearchList(VendorSearchResults, context.Companies, VendorSearchBar.Text, SearchHelper.CompanyFilter.Vendor, includeArchived: ShowArchivedCheckBox.IsChecked == true);

            foreach (ListViewItem row in VendorSearchResults.Items.OfType<ListViewItem>())
            {
                if (row.Tag is Company record)
                {
                    string secondary = record.CompanyNumber;
                    if (record.IsVendorArchived)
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
            VendorPartList.SelectedItem = null;
            SelectedVendorPartText.Text = "No Part Selected";
            VendorPartNumberText.Text = "";
            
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
                        .Where(link => link.CompanyId == record.Id && (link.RelationshipType == "Vendor" || link.RelationshipType == "Both"))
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
                SelectedVendorPartText.Text = link.Part.PrimaryPartNumber + " – " + link.Part.PartName;
                PopulatePartFields();
                PricingLinks.SelectedItem = PricingLinks.Items.OfType<ComboBoxItem>()
                        .FirstOrDefault(i => i.Tag is PartCompany pc && pc.Id == link.Id);
            }
        }

        private void PricingLinks_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                PriceHelper.ReloadPriceHistory(VendorPriceHistoryList, link.Id, this.XamlRoot);
                AddRecordPriceButton.IsEnabled = true;
            }
            else
            {
                ClearPricing();
            }
        }

        private void ClearPricing()
        {
            VendorPriceHistoryList.Items.Clear();
            AddRecordPriceButton.IsEnabled = false;
        }
    }
}
