using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Nova.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Windows.Graphics;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Nova.Views
{
    internal sealed class DocumentPreviewWindow : Window
    {
        private readonly PrintableDocument _document;
        private readonly WebView2 _preview = new WebView2();
        private readonly Button _printButton = new Button { Content = "Print", IsEnabled = false };
        private readonly Button _exportButton = new Button { Content = "Export PDF", IsEnabled = false };
        private readonly TextBlock _message = new TextBlock { Text = "Loading document…", TextWrapping = TextWrapping.Wrap };
        private bool _closed;

        public DocumentPreviewWindow(PrintableDocument document)
        {
            _document = document;
            Title = document.Title;
            AppWindow.Resize(new SizeInt32(940, 740));

            Grid layout = new Grid { Background = NovaAppearance.Brush("Canvas") };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { _printButton, _exportButton }
            };

            StackPanel toolbar = new StackPanel
            {
                Padding = new Thickness(14),
                Spacing = 8,
                Children = { actions, _message }
            };

            _message.IsTextSelectionEnabled = true;
            _message.Foreground = NovaAppearance.Brush("Muted");
            Grid.SetRow(_preview, 1);
            layout.Children.Add(toolbar);
            layout.Children.Add(_preview);
            NovaAppearance.Apply(layout);
            Content = layout;

            _preview.Loaded += Preview_Loaded;
            _printButton.Click += Print_Click;
            _exportButton.Click += ExportPdf_Click;
            Closed += Preview_Closed;
        }

        private async void Preview_Loaded(object sender, RoutedEventArgs e)
        {
            _preview.Loaded -= Preview_Loaded;

            try
            {
                await _preview.EnsureCoreWebView2Async();
                if (_closed)
                {
                    return;
                }

                CoreWebView2 core = _preview.CoreWebView2;
                core.Settings.IsScriptEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.NavigationCompleted += Preview_NavigationCompleted;
                core.NavigateToString(PrintableDocumentLayout.Build(_document));
            }
            catch (Exception ex)
            {
                if (!_closed)
                {
                    _message.Text = $"Nova could not load the preview. {ex.Message}";
                }
            }
        }

        private void Preview_NavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            sender.NavigationCompleted -= Preview_NavigationCompleted;
            if (_closed)
            {
                return;
            }

            SetActionButtons(args.IsSuccess);
            _message.Text = args.IsSuccess ? "Preview uses the last saved document." : "Nova could not load the document.";
        }

        private async void Print_Click(object sender, RoutedEventArgs e)
        {
            if (!await DocumentOutput.ConfirmBusinessNameAsync(_printButton.XamlRoot) || _closed)
            {
                return;
            }


            try
            {
                _preview.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
            }
            catch (Exception ex)
            {
                _message.Text = $"Nova could not open the print dialog. {ex.Message}";
            }
        }

        private async void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            if (!await DocumentOutput.ConfirmBusinessNameAsync(_printButton.XamlRoot) || _closed)
            {
                return;
            }


            SetActionButtons(false);

            try
            {
                FileSavePicker picker = new FileSavePicker();
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
                picker.FileTypeChoices.Add("PDF document", new List<string> { ".pdf" });
                picker.SuggestedFileName = SafeFileName(_document.Title);

                StorageFile? file = await picker.PickSaveFileAsync();
                if (file == null || _closed)
                {
                    return;
                }

                CoreWebView2 core = _preview.CoreWebView2;
                CoreWebView2PrintSettings settings = core.Environment.CreatePrintSettings();
                settings.ShouldPrintHeaderAndFooter = false;
                settings.ShouldPrintBackgrounds = true;
                bool saved = await core.PrintToPdfAsync(file.Path, settings);

                if (!_closed)
                {
                    _message.Text = saved ? $"PDF saved to {file.Path}" : "Nova could not save the PDF.";
                }
            }
            catch (Exception ex)
            {
                if (!_closed)
                {
                    _message.Text = $"Nova could not export the PDF. {ex.Message}";
                }
            }
            finally
            {
                if (!_closed)
                {
                    SetActionButtons(true);
                }
            }
        }

        private void Preview_Closed(object sender, WindowEventArgs args)
        {
            _closed = true;
            _preview.Close();
        }

        private void SetActionButtons(bool enabled)
        {
            _printButton.IsEnabled = enabled;
            _exportButton.IsEnabled = enabled;
        }

        private static string SafeFileName(string title)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string name = new string(title.Select(c => invalid.Contains(c) ? '-' : c).Take(120).ToArray());
            return name.TrimEnd('.', ' ');
        }
    }
}
