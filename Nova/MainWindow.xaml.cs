using Nova.Views;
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

namespace Nova
{
    public sealed partial class MainWindow : Window
    {
        //Constructor
        
        public MainWindow()
        {
            InitializeComponent();
            ContentFrame.Navigated += ContentFrame_Navigated;
            ContentFrame.Navigate(typeof(HomePage));
        }

        //Event Handlers

        private void MainNavigation_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            string? clickedItem = args.InvokedItemContainer?.Tag?.ToString();
            Type? page = GetPageType(clickedItem);

            //Avoid refreshing the same page from the side-bar
            if (page != null && ContentFrame.CurrentSourcePageType != page)
            {
                ContentFrame.Navigate(page);
            }
        }

        private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
        {
            //Update the side-bar when a page navigates directly
            NavigationViewItem? item = MainNavigation.MenuItems
                .OfType<NavigationViewItem>()
                .FirstOrDefault(i => GetPageType(i.Tag?.ToString()) == e.SourcePageType);

            if (item != null)
            {
                MainNavigation.SelectedItem = item;
            }
        }

        //Helper Functions

        private Type? GetPageType(string? tag)
        {
            return tag switch
            {
                "Home" => typeof(HomePage),
                "Customer" => typeof(CustomerPage),
                "Vendors" => typeof(VendorsPage),
                "Parts" => typeof(PartsPage),
                "ProFormas" => typeof(ProFormaPage),
                "Invoices" => typeof(InvoicesPage),
                _ => null
            };
        }

    }

}
