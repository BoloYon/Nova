using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.Data;
using Nova.Helpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Nova.Views
{
    public sealed partial class SettingsPage : Page
    {
        private bool _settingsReady;

        public SettingsPage()
        {
            InitializeComponent();
            ThemePicker.SelectedIndex = (int)NovaAppearance.Preferences.Theme;
            TextSizePicker.SelectedIndex = (int)NovaAppearance.Preferences.EffectiveTextSize;
            StartupPagePicker.SelectedItem = StartupPagePicker.Items
                    .OfType<ComboBoxItem>()
                    .FirstOrDefault(i => Equals(i.Tag, NovaAppearance.Preferences.StartupPage));
            if (StartupPagePicker.SelectedItem == null)
            {
                StartupPagePicker.SelectedIndex = 0;
            }

            ReportRangePicker.SelectedIndex = Enum.IsDefined(NovaAppearance.Preferences.DefaultReportRange)
                ? (int)NovaAppearance.Preferences.DefaultReportRange : 0;
            BusinessNameText.Text = NovaAppearance.Preferences.BusinessName;
            BusinessAddressText.Text = NovaAppearance.Preferences.BusinessAddress;
            BusinessPhoneText.Text = NovaAppearance.Preferences.BusinessPhone;
            BusinessEmailText.Text = NovaAppearance.Preferences.BusinessEmail;
            DefaultTermsText.Text = NovaAppearance.Preferences.DefaultPaymentTerms;
            DefaultTaxText.Text = NovaAppearance.Preferences.DefaultSalesTaxText;
            DisplayLastBackup();
            _settingsReady = true;
        }

        //EVENT HANDLERS
        private void SettingsLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool wide = e.NewSize.Width >= 760;
            RightSettingsColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetRow(RightSettingsPanel, wide ? 1 : 2);
            Grid.SetColumn(RightSettingsPanel, wide ? 1 : 0);
            RightSettingsPanel.Margin = wide ? new Thickness(16, 0, 0, 0) : new Thickness(0, 16, 0, 0);
        }

        private void SaveBusinessProfile_Click(object sender, RoutedEventArgs e)
        {
            NovaPreferences updated = NovaAppearance.Preferences with
            {
                BusinessName = BusinessNameText.Text.Trim(),
                BusinessAddress = BusinessAddressText.Text.Trim(),
                BusinessPhone = BusinessPhoneText.Text.Trim(),
                BusinessEmail = BusinessEmailText.Text.Trim()
            };

            SaveSettingsSection(updated, ProfileFeedbackText, "Business profile saved.");
        }

        private void SaveDocumentDefaults_Click(object sender, RoutedEventArgs e)
        {
            string taxText = DefaultTaxText.Text.Trim();
            decimal? taxRate = null;

            if (taxText != "")
            {
                if (!decimal.TryParse(taxText, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal rate) ||
                    rate < 0 || rate > 100)
                {
                    ShowSettingsFeedback(DefaultsFeedbackText, "Enter a sales tax percentage between 0 and 100, or leave it blank.", error: true);
                    return;
                }

                taxRate = rate;
            }

            NovaPreferences updated = NovaAppearance.Preferences with
            {
                DefaultPaymentTerms = DefaultTermsText.Text.Trim(),
                DefaultSalesTaxRate = taxRate
            };

            SaveSettingsSection(updated, DefaultsFeedbackText, "Invoice defaults saved.");
        }

        private void SaveWorkflow_Click(object sender, RoutedEventArgs e)
        {
            string page = (StartupPagePicker.SelectedItem as ComboBoxItem)?.Tag as string ?? "Home";
            NovaPreferences updated = NovaAppearance.Preferences with
            {
                StartupPage = page,
                DefaultReportRange = (NovaReportRange)Math.Max(ReportRangePicker.SelectedIndex, 0)
            };

            SaveSettingsSection(updated, WorkflowFeedbackText, "Workflow settings saved.");
        }

        private static void SaveSettingsSection(NovaPreferences updated, TextBlock feedback, string message)
        {
            try
            {
                NovaAppearance.Save(updated);
                ShowSettingsFeedback(feedback, message);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                ShowSettingsFeedback(feedback, "Nova could not save these settings.", error: true);
            }
        }

        private static void ShowSettingsFeedback(TextBlock feedback, string message, bool error = false)
        {
            feedback.Foreground = NovaAppearance.Brush(error ? "Danger" : "AccentText");
            feedback.Text = message;
            feedback.Visibility = Visibility.Visible;
        }

        private async void ThemePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_settingsReady && ThemePicker.SelectedIndex >= 0)
            {
                NovaAppearance.Preferences.Theme = (NovaTheme)ThemePicker.SelectedIndex;
                await SaveAppearance();
            }
        }

        private async void TextSizePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_settingsReady && TextSizePicker.SelectedIndex >= 0)
            {
                NovaAppearance.Preferences.TextSize = (NovaTextSize)TextSizePicker.SelectedIndex;
                await SaveAppearance();
            }
        }

        private async Task SaveAppearance()
        {
            NovaAppearance.Apply((FrameworkElement)((App)Application.Current).MainWindow.Content);

            try
            {
                NovaAppearance.Save();
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                await ShowBackupMessage("Settings could not be saved", "The appearance changed for this session.");
            }
        }

        private async void CreateBackup_Click(object sender, RoutedEventArgs e)
        {
            SetBackupButtons(false);

            try
            {
                FileSavePicker picker = new FileSavePicker();
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(((App)Application.Current).MainWindow));
                picker.FileTypeChoices.Add("Nova database backup", new List<string> { ".db" });
                picker.SuggestedFileName = $"Nova-backup-{DateTime.Now:yyyyMMdd-HHmmss}";

                StorageFile? file = await picker.PickSaveFileAsync();
                if (file == null)
                {
                    return;
                }

                DatabaseBackup.Create(GetDatabasePath(), file.Path);
                NovaAppearance.Preferences.LastBackupAt = DateTimeOffset.Now;
                NovaAppearance.Preferences.LastBackupPath = file.Path;
                DisplayLastBackup();

                try
                {
                    NovaAppearance.Save();
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
                {
                    await ShowBackupMessage("Backup created", file.Path + "\n\nNova could not remember this backup location.");
                    return;
                }

                await ShowBackupMessage("Backup created", file.Path);
            }
            catch (Exception ex)
            {
                await ShowBackupMessage("Backup could not be created", ex.Message);
            }
            finally
            {
                SetBackupButtons(true);
            }
        }

        private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            SetBackupButtons(false);

            try
            {
                FileOpenPicker picker = new FileOpenPicker();
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(((App)Application.Current).MainWindow));
                picker.FileTypeFilter.Add(".db");

                StorageFile? file = await picker.PickSingleFileAsync();
                if (file == null)
                {
                    return;
                }

                ContentDialog confirm = DialogHelper.CreateDialog("Restore this backup?", "Restore", "Cancel", this.XamlRoot);
                confirm.DefaultButton = ContentDialogButton.Close;
                confirm.Content = new TextBlock
                {
                    Text = $"{file.Name}\n\nNova will replace the current records with this backup and keep a recovery copy of the current database.",
                    TextWrapping = TextWrapping.Wrap
                };

                if (await confirm.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                string recoveryPath = DatabaseBackup.Restore(GetDatabasePath(), file.Path);
                Frame.BackStack.Clear();
                Frame.ForwardStack.Clear();
                await ShowBackupMessage("Backup restored", $"Recovery copy saved at:\n{recoveryPath}");
            }
            catch (Exception ex)
            {
                await ShowBackupMessage("Backup could not be restored", ex.Message);
            }
            finally
            {
                SetBackupButtons(true);
            }
        }

        //HELPER FUNCTIONS
        private void DisplayLastBackup()
        {
            NovaPreferences settings = NovaAppearance.Preferences;
            LastBackupText.Text = settings.LastBackupAt is DateTimeOffset time
                ? $"Last backup: {time:g}\n{settings.LastBackupPath}"
                : "No backup recorded yet.";
        }

        private static string GetDatabasePath()
        {
            using NovaDbContext context = new NovaDbContext();
            SqliteConnectionStringBuilder settings = new SqliteConnectionStringBuilder(context.Database.GetConnectionString()!);
            return settings.DataSource;
        }

        private void SetBackupButtons(bool enabled)
        {
            CreateBackupButton.IsEnabled = enabled;
            RestoreBackupButton.IsEnabled = enabled;
        }

        private async Task ShowBackupMessage(string title, string message)
        {
            ContentDialog dialog = DialogHelper.CreateDialog(title, "", "Okay", this.XamlRoot);
            dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            await dialog.ShowAsync();
        }
    }
}
