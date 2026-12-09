using ABI.Windows.ApplicationModel.Activation;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI;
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
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.ApplicationModel.Background;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace Nova.Views
{
    public sealed partial class PartsPage : Page
    {
        private Part? _selectedPart = null;
        private Company? _selectedCompany = null;
        private PartCompany? _selectedPartCompany = null;

        public PartsPage()
        {
            InitializeComponent();
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
            LoadCompanies();
        }

        private void PartSearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            RefreshRecordList();
        }
        private void CompanySearchBar_TextChanged(object sender, TextChangedEventArgs args)
        {
            using NovaDbContext context = new NovaDbContext();
            SearchHelper.LoadCompanySearchList(CompanyList, context.Companies, CompanySearchBar.Text);
        }
        private void PartSearchResult_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            ListView searchList = (ListView)sender;

            ListViewItem? item = searchList.SelectedItem as ListViewItem;

            if (item == null)
            {
                return;
            }

            _selectedPart = (Part)item.Tag;
            ResetSelectedRelationship();
            SelectRecordTab(DetailsTab);
            OpenRecordEditor();
            DeleteRecordButton.IsEnabled = _selectedPart is { Id: > 0 };

            PopulatePartFields();

            //Populate relationship fields once both a part and company are selected
            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulateCompanyFields();
            }
        }

        private void CompanyList_SelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            //Grab the list
            ListView CompanyList = (ListView)sender;

            //Get the selected item
            ListViewItem? selectedCompany = CompanyList.SelectedItem as ListViewItem;

            //Safety Check
            if (selectedCompany == null || selectedCompany.Tag as Company == null)
            {
                return;
            }

            //Grab the company obj from the tag
            _selectedCompany = selectedCompany.Tag as Company;

            //Change the Selected Company
            if (!string.IsNullOrWhiteSpace(_selectedCompany!.ContactName))
            {
                SelectedCompanyText.Text = $"{_selectedCompany.Name} - {_selectedCompany.ContactName}";
            }
            else
            {
                SelectedCompanyText.Text = _selectedCompany.Name;
            }

            //Populate relationship fields once both a part and company are selected
            if (_selectedCompany != null && _selectedPart != null)
            {
                PopulateCompanyFields();
            }

        }

        private async void DeleteRecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPart is not { Id: > 0 } selected)
            {
                return;
            }

            if (!await DialogHelper.ConfirmDeleteRecord(this.XamlRoot, $"part {selected.PrimaryPartNumber}"))
            {
                return;
            }

            try
            {
                using NovaDbContext context = new NovaDbContext();

                //Check the saved record and delete it in one database command
                int deleted = context.Parts
                        .Where(p => p.Id == selected.Id && !context.InvoiceItems.Any(i => i.PartId == p.Id) &&
                        !context.ProFormaItems.Any(i => i.PartId == p.Id) &&
                        !context.PartCompanies.Any(link => link.PartId == p.Id))
                        .ExecuteDelete();

                if (deleted == 0)
                {
                    await DialogHelper.ShowDeleteError(this.XamlRoot, "This part is missing or linked to a document or company.");
                    return;
                }

                ClearAllFields();
            }
            catch (Exception ex)
            {
                await DialogHelper.ShowDeleteError(this.XamlRoot, ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async void NewPart_Click(object sender, RoutedEventArgs args)
        {
            if (await DialogHelper.ConfirmClearAsync(this.XamlRoot, "part"))
            {
                ClearAllFields();
                OpenRecordEditor();
            }
        }

        private async void SavePart_Click(object sender, RoutedEventArgs args)
        {

            //Create dialog. Title and message will change depending on success/ error
            ContentDialog saveDialog = DialogHelper.CreateDialog("Temporary", "", "Okay", this.XamlRoot);

            TextBlock message = new TextBlock();
            message.Text = "";

            saveDialog.Content = message;

            //Validate each field
            saveDialog.Title = "ERROR";
            message.Text = ValidatePartFields(out decimal shipWeight, out decimal cubicFeet);

            if (message.Text != "")
            {
                await saveDialog.ShowAsync();
                return;
            }

            //Determine if creation or update
            if (_selectedPart == null)
            {
                await CreatePartEntry(saveDialog, message, shipWeight, cubicFeet);
            }
            else
            {
                await UpdatePartEntry(saveDialog, message, shipWeight, cubicFeet);
            }
        }

        private async void AddPriceEntry_Click(object sender, RoutedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                await PriceHelper.CreatePriceEntry(PriceHistoryList, link.Id, this.XamlRoot, "Price");
            }
        }

        private async void SaveRelation_Click(object sender, RoutedEventArgs e)
        {
            //Create Dialog
            ContentDialog relationDialog = DialogHelper.CreateDialog("TEMPORARY", "", "Okay", this.XamlRoot);

            //Create message
            TextBlock message = new TextBlock();
            message.Text = "";

            relationDialog.Content = message;

            //Validate the relationship and any new part
            decimal shipWeight = 0;
            decimal cubicFeet = 0;

            if (_selectedCompany == null)
            {
                message.Text = "Select a company before saving a relationship.";
            }
            else if (RelationshipTypeComboBox.SelectedItem == null)
            {
                message.Text = "A relationship must be selected.";
            }
            else if (_selectedPart == null)
            {
                message.Text = ValidatePartFields(out shipWeight, out cubicFeet);
            }

            //Show error dialog
            if (message.Text != "")
            {
                relationDialog.Title = "ERROR";
                await relationDialog.ShowAsync();
                return;
            }

            //Get relationship type from combo box
            ComboBoxItem selectedRelation = (ComboBoxItem)RelationshipTypeComboBox.SelectedItem!;
            string relation = selectedRelation.Content.ToString()!;

            if (_selectedPart == null)
            {
                await SaveNewPartWithRelationship(relationDialog, message, relation, shipWeight, cubicFeet);
                return;
            }

            //Update customer & vendor bools
            if (!UpdateCompanyBooleans(relation))
            {
                relationDialog.Title = "ERROR";
                message.Text = "Company update failed. Please try again.";
                await relationDialog.ShowAsync();

                return;
            }

            PartCompany? pc = LinkHelper.FindExistingLink(_selectedPart!, _selectedCompany!);
            bool success;

            //Create new link
            if (pc == null)
            {
                pc = await LinkHelper.CreateNewLink(this.XamlRoot, CompanyPartNumberText.Text, _selectedCompany!.Id, _selectedPart!.Id, relation);
                success = (pc != null);
            }
            //Edit existing link
            else
            {
                success = await LinkHelper.UpdateLink(this.XamlRoot, CompanyPartNumberText.Text, pc, relation, LinkHelper.PageType.Part);
            }

            if (success)
            {
                _selectedPartCompany = pc;
                RefreshLinkedRecords();
            }
            
        }


        //HELPERS

        //Populates the search bar result list using filtered text
        private void SearchParts()
        {
            PartSearchResults.Items.Clear();

            using NovaDbContext context = new NovaDbContext();

            String searchStr = PartSearchBar.Text.Trim().ToLower();

            //Show nothing on empty search
            if (searchStr == "")
            {
                return;
            }

            //Search each part for partname and part number
            foreach (Part part in context.Parts)
            {
                String partName = part.PartName.ToLower();
                String partNumber = part.PrimaryPartNumber.ToLower(); //(PPN's can contain letters)

                if (partName.Contains(searchStr) || partNumber.Contains(searchStr))
                {
                    ListViewItem item = new ListViewItem();

                    item.Content = $"{part.PrimaryPartNumber} - {part.PartName}";

                    //Save part obj
                    item.Tag = part;

                    PartSearchResults.Items.Add(item);
                }
            }
        }

        //Populates all the left fields on the parts page
        private void PopulatePartFields()
        {
            if (_selectedPart == null)
            {
                return;
            }

            PartNameText.Text = _selectedPart.PartName;
            PrimaryPartNumberText.Text = _selectedPart.PrimaryPartNumber;
            UnitTypeText.Text = _selectedPart.UnitType;
            ShipWeightText.Text = _selectedPart.ShipWeight.ToString();
            CubicFeetText.Text = _selectedPart.CubicFeet.ToString();
            DrawingOnFileCheckBox.IsChecked = _selectedPart.DrawingOnFile;
            MoldAvailableCheckBox.IsChecked = _selectedPart.MoldAvailable;
            DescriptionText.Text = _selectedPart.Description;
            NotesText.Text = _selectedPart.Notes;

        }

        //Populates all the fields on the right side of the parts page
        private void PopulateCompanyFields()
        {
            //Look for an existing connection
            PartCompany? pc = LinkHelper.FindExistingLink(_selectedPart!, _selectedCompany!);

            //New connection, no fields to populate
            if (pc == null)
            {
                RelationshipTypeComboBox.SelectedItem = null;
                CompanyPartNumberText.Text = "";
                _selectedPartCompany = null;
                return;
            }

            //Loop through each item to find the matching combo box item
            foreach (ComboBoxItem item in RelationshipTypeComboBox.Items)
            {
                if (item.Content.ToString() == pc.RelationshipType)
                {
                    RelationshipTypeComboBox.SelectedItem = item;
                }
            }

            CompanyPartNumberText.Text = pc.CompanyPartNumber;

            _selectedPartCompany = pc;
        }


        //Changes the customer and vendor booleans in a company obj
        private bool UpdateCompanyBooleans(String relation)
        {

            //Safety check
            if (_selectedCompany == null)
            {
                return false;
            }
            else if (relation == null)
            {
                return false;
            }

            //Update relation(s)
            if (relation == "Customer")
            {
                _selectedCompany.IsCustomer = true;
            }
            else if (relation == "Vendor")
            {
                _selectedCompany.IsVendor = true;
            }
            else if (relation == "Both")
            {
                _selectedCompany.IsCustomer = true;
                _selectedCompany.IsVendor = true;
            }

            using NovaDbContext context = new NovaDbContext();
            context.Companies.Update(_selectedCompany);

            try
            {
                context.SaveChanges();
                return true;
            }
            catch (DbUpdateException)
            {
                return false;
            }
        }

        //Validates the required fields for saving a part
        private string ValidatePartFields(out decimal shipWeight, out decimal cubicFeet)
        {
            shipWeight = 0;
            cubicFeet = 0;

            if (string.IsNullOrWhiteSpace(PartNameText.Text))
            {
                return "Part name cannot be empty.";
            }
            else if (string.IsNullOrWhiteSpace(PrimaryPartNumberText.Text))
            {
                return "Primary part number cannot be empty.";
            }
            else if (string.IsNullOrWhiteSpace(UnitTypeText.Text))
            {
                return "Unit type cannot be empty.";
            }
            else if (!decimal.TryParse(ShipWeightText.Text, out shipWeight))
            {
                return "Ship weight must be a valid number.";
            }
            else if (!decimal.TryParse(CubicFeetText.Text, out cubicFeet))
            {
                return "Cubic feet must be a valid number.";
            }

            return "";
        }

        //Save the new part and its first relationship together
        private async Task SaveNewPartWithRelationship(ContentDialog dialog, TextBlock message, string relation, decimal shipWeight, decimal cubicFeet)
        {
            using NovaDbContext context = new NovaDbContext();

            try
            {
                Company? company = context.Companies.Find(_selectedCompany!.Id);

                if (company == null)
                {
                    dialog.Title = "ERROR";
                    message.Text = "The selected company could not be found.";
                }
                else
                {
                    Part part = new Part();
                    FillPartFields(part, shipWeight, cubicFeet);

                    company.IsCustomer |= relation == "Customer" || relation == "Both";
                    company.IsVendor |= relation == "Vendor" || relation == "Both";

                    PartCompany link = new PartCompany
                    {
                        Part = part,
                        Company = company,
                        RelationshipType = relation,
                        CompanyPartNumber = CompanyPartNumberText.Text
                    };

                    context.PartCompanies.Add(link);
                    context.SaveChanges();

                    _selectedPart = part;
                    _selectedCompany = company;
                    _selectedPartCompany = link;
                    RefreshRecordList();
                    OpenRecordEditor();
                    DeleteRecordButton.IsEnabled = true;
                    dialog.Title = "SUCCESS";
                    message.Text = "Part and relationship were saved.";
                }
            }
            catch (DbUpdateException)
            {
                dialog.Title = "ERROR";
                message.Text = "The part and relationship could not be saved.";
            }

            await dialog.ShowAsync();
        }

        //Attempts to save an obj to the database
        private async Task<bool> TrySaveToDB(NovaDbContext context, ContentDialog dialog, TextBlock msg, string name)
        {
            try
            {
                context.SaveChanges();
                dialog.Title = "SUCCESS";
                msg.Text = $"'{name}' was saved.";

                await dialog.ShowAsync();
                return true;
            }
            catch (DbUpdateException)
            {
                dialog.Title = "ERROR";
                msg.Text = $"'{name}' was not saved.";

                await dialog.ShowAsync();
                return false;
            }
        }

        //Initialize all part properties
        private void FillPartFields(Part p, decimal shipWeight, decimal cubicFeet)
        {
            p.PartName = PartNameText.Text;
            p.PrimaryPartNumber = PrimaryPartNumberText.Text.Trim();
            p.Description = DescriptionText.Text.Trim();
            p.UnitType = UnitTypeText.Text.Trim();
            p.ShipWeight = shipWeight;
            p.CubicFeet = cubicFeet;
            p.DrawingOnFile = DrawingOnFileCheckBox.IsChecked == true;
            p.MoldAvailable = MoldAvailableCheckBox.IsChecked == true;
            p.Notes = NotesText.Text.Trim();
        }

        //Creates an entire part entry
        private async Task CreatePartEntry(ContentDialog saveDialog, TextBlock message, decimal shipWeight, decimal cubicFeet)
        {
            //Create the part obj
            Part p = new Part();

            FillPartFields(p, shipWeight, cubicFeet);

            //Create a context  and add the new part obj
            using NovaDbContext context = new NovaDbContext();

            context.Parts.Add(p);

            //Attempt to save
            if (await TrySaveToDB(context, saveDialog, message, $"{p.PartName}"))
            {
                _selectedPart = p;
                RefreshRecordList();
                OpenRecordEditor();
                DeleteRecordButton.IsEnabled = _selectedPart is { Id: > 0 };
            }
        }

        //Updates an existing part entry
        private async Task UpdatePartEntry(ContentDialog saveDialog, TextBlock message, decimal shipWeight, decimal cubicFeet)
        {
            Part p = _selectedPart!;

            FillPartFields(p, shipWeight, cubicFeet);

            //Create a context  and add the new part obj
            using NovaDbContext context = new NovaDbContext();

            try
            {
                context.Parts.Update(p);
                context.SaveChanges();

                RefreshRecordList();
                RefreshRecordEditor();

                saveDialog.Title = "SUCCESS";
                message.Text = $"'{p.PartName}' was updated successfully.";
            }
            catch (DbUpdateException)
            {
                saveDialog.Title = "ERROR";
                message.Text = $"'{p.PartName}' was not updated.";
            }

            await saveDialog.ShowAsync();
        }

        //Clears every input field on the parts page
        private void ClearAllFields()
        {
            PartSearchBar.Text = "";
            PartSearchResults.Items.Clear();

            //Clear left side
            PartNameText.Text = "";
            PrimaryPartNumberText.Text = "";
            DescriptionText.Text = "";
            UnitTypeText.Text = "";
            ShipWeightText.Text = "";
            CubicFeetText.Text = "";
            DrawingOnFileCheckBox.IsChecked = false;
            MoldAvailableCheckBox.IsChecked = false;
            NotesText.Text = "";

            //Clear right side
            CompanySearchBar.Text = "";
            CompanyList.Items.Clear();
            LoadCompanies();

            SelectedCompanyText.Text = "No Company Selected";
            CompanyPartNumberText.Text = "";
            PriceHistoryList.Items.Clear();
            RelationshipTypeComboBox.SelectedItem = null;

            //Clear selected part and company
            _selectedPart = null;
            DeleteRecordButton.IsEnabled = false;
            _selectedCompany = null;
            _selectedPartCompany = null;

            _recordEditorOpen = false;
            SelectRecordTab(DetailsTab);
            RefreshRecordList();
            RefreshRecordEditor();
        }

        //Populates the company list
        private void LoadCompanies()
        {
            using NovaDbContext context = new NovaDbContext();

            SearchHelper.LoadCompanySearchList(CompanyList, context.Companies, "");

        }

        private bool _recordEditorOpen;
        private bool _narrowRecordLayout;
        private bool _recordLayoutInitialized;

        private void RecordLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            _narrowRecordLayout = e.NewSize.Width < 720;
            UpdateRecordLayout();

            if (!_recordLayoutInitialized && !_narrowRecordLayout && !_recordEditorOpen &&
                PartSearchResults.Items.Count > 0)
            {
                PartSearchResults.SelectedItem = PartSearchResults.Items.OfType<ListViewItem>().FirstOrDefault(row => row.Tag is Part);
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
            PartSearchResults.SelectedItem = null;
            UpdateRecordLayout();
            PartSearchBar.Focus(FocusState.Programmatic);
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
            RecordHeading.Text = _selectedPart?.PartName ?? "";
            RecordCode.Text = _selectedPart?.PrimaryPartNumber ?? "";
            DeleteRecordButton.Visibility = _selectedPart is { Id: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            bool archived = _selectedPart?.IsArchived == true;
            ArchiveRecordAction.Text = archived ? "Restore part" : "Archive part";
            if (archived)
            {
                RecordCode.Text = string.IsNullOrWhiteSpace(RecordCode.Text) ? "Archived" : $"{RecordCode.Text} · Archived";
            }
            RefreshLinkedRecords();
            UpdateRecordLayout();
        }

        private void ArchiveFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (PartSearchResults != null)
            {
                RefreshRecordList();
            }
        }

        private async void ArchiveRecord_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPart is not { Id: > 0 } record)
            {
                return;
            }

            bool archive = !record.IsArchived;
            string action = archive ? "Archive" : "Restore";
            ContentDialog dialog = DialogHelper.CreateDialog($"{action} {record.PartName}?", action, "Cancel", this.XamlRoot);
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
                int changed = context.Parts
                        .Where(i => i.Id == record.Id && i.IsArchived != archive)
                        .ExecuteUpdate(setters => setters.SetProperty(i => i.IsArchived, archive));

                if (changed == 0)
                {
                    throw new InvalidOperationException("The record has already changed. Select it again and retry.");
                }

                record.IsArchived = archive;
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
            SearchHelper.LoadPartSearchList(PartSearchResults, context.Parts, PartSearchBar.Text, includeArchived: ShowArchivedCheckBox.IsChecked == true);

            foreach (ListViewItem row in PartSearchResults.Items.OfType<ListViewItem>())
            {
                if (row.Tag is Part record)
                {
                    string secondary = record.PrimaryPartNumber;
                    if (record.IsArchived)
                    {
                        secondary = string.IsNullOrWhiteSpace(secondary) ? "Archived" : $"{secondary} · Archived";
                    }

                    row.Content = new StackPanel
                    {
                        Spacing = 2,
                        Margin = new Thickness(0, 5, 0, 5),
                        Children =
                        {
                            new TextBlock { Text = record.PartName, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = secondary, FontSize = NovaAppearance.TextSize(12), Foreground = NovaAppearance.Brush("Muted") }
                        }
                    };
                }
            }
        }

        private void ResetSelectedRelationship()
        {
            _selectedCompany = null;
            _selectedPartCompany = null;
            CompanyList.SelectedItem = null;
            SelectedCompanyText.Text = "No Company Selected";
            CompanyPartNumberText.Text = "";
            RelationshipTypeComboBox.SelectedItem = null;
        }

        private void RefreshLinkedRecords()
        {
            int? selectedLinkId = _selectedPartCompany?.Id;
            LinkedRecords.Items.Clear();
            PricingLinks.Items.Clear();

            if (_selectedPart is { Id: > 0 } record)
            {
                using NovaDbContext context = new NovaDbContext();

                List<PartCompany> links = context.PartCompanies
                        .Include(link => link.Company)
                        .Where(link => link.PartId == record.Id)
                        .OrderBy(link => link.Id)
                        .ToList();

                foreach (PartCompany link in links)
                {
                    string title = link.Company.Name;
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
                _selectedCompany = link.Company;
                SelectedCompanyText.Text = link.Company.Name;
                PopulateCompanyFields();
                PricingLinks.SelectedItem = PricingLinks.Items.OfType<ComboBoxItem>()
                        .FirstOrDefault(i => i.Tag is PartCompany pc && pc.Id == link.Id);
            }
        }

        private void PricingLinks_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PricingLinks.SelectedItem is ComboBoxItem { Tag: PartCompany link })
            {
                PriceHelper.ReloadPriceHistory(PriceHistoryList, link.Id, this.XamlRoot);
                AddRecordPriceButton.IsEnabled = true;
            }
            else
            {
                ClearPricing();
            }
        }

        private void ClearPricing()
        {
            PriceHistoryList.Items.Clear();
            AddRecordPriceButton.IsEnabled = false;
        }
    }
}
