using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
using Nova.Data.Models;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Nova.Views;


public sealed partial class InvoicesPage : Page
{
    public InvoicesPage()
    {
        InitializeComponent();
    }

    //EVENT HANDLERS:

    //Handle navigation event
    protected override void OnNavigatedTo(NavigationEventArgs var)
    {
        base.OnNavigatedTo(var);

        if(var.Parameter is ProForma pf)
        {
            //Create a new invoice from the pro forma
        }

        else if(var.Parameter is Invoice inv)
        {
            //Load an existing invoice
        }
    }


    //HELPER FUNCTIONS
}
