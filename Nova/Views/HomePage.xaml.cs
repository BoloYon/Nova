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

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Nova.Views
{
    /// <summary>
    /// The home page with shortcuts to the main sections.
    /// </summary>
    public sealed partial class HomePage : Page
    {
        public HomePage()
        {
            InitializeComponent();
        }

        //EVENT HANDLERS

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
    }
}
