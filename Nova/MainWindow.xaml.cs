using Nova.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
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
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Nova.ico"));
            NovaAppearance.Apply((FrameworkElement)Content);
            ContentFrame.Navigated += ContentFrame_Navigated;
            ContentFrame.Navigate(GetPageType(NovaAppearance.Preferences.StartupPage) ?? typeof(HomePage));
        }

        //Event Handlers

        private void MainNavigation_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (args.IsSettingsInvoked)
            {
                if (ContentFrame.CurrentSourcePageType != typeof(SettingsPage))
                {
                    ContentFrame.Navigate(typeof(SettingsPage));
                }

                return;
            }

            string? clickedItem = args.InvokedItemContainer?.Tag?.ToString();
            if (clickedItem == "TogglePane")
            {
                AnimateNovaIcon();
                sender.IsPaneOpen = !sender.IsPaneOpen;
                return;
            }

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

        private void AnimateNovaIcon()
        {
            if (!new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
            {
                return;
            }

            Storyboard animation = new Storyboard();

            foreach (string property in new[] { "ScaleX", "ScaleY" })
            {
                DoubleAnimation squish = new DoubleAnimation
                {
                    To = 0.83,
                    Duration = new Duration(TimeSpan.FromMilliseconds(75)),
                    AutoReverse = true
                };

                Storyboard.SetTarget(squish, NovaIconScale);
                Storyboard.SetTargetProperty(squish, property);
                animation.Children.Add(squish);
            }

            animation.Begin();
        }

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
                "Reports" => typeof(ReportsPage),
                _ => null
            };
        }

    }

}
