using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.Data;
using Nova.Data.Models;
using Nova.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nova.Helpers
{
    internal static class DocumentOutput
    {
        private static readonly HashSet<DocumentPreviewWindow> OpenPreviews = new HashSet<DocumentPreviewWindow>();

        public static async Task OpenAsync(XamlRoot root, int id, bool invoice)
        {
            if (!await ConfirmBusinessNameAsync(root))
            {
                return;
            }

            NovaPreferences profile = NovaAppearance.Preferences;

            if (id <= 0)
            {
                await ShowMessage(root, "Save the document first",
                    "Save this document before printing or exporting it to PDF. The preview uses the last saved values.");
                return;
            }

            try
            {
                DocumentCompany business = new DocumentCompany(profile.BusinessName.Trim(), profile.BusinessAddress,
                    profile.BusinessPhone, profile.BusinessEmail);

                using NovaDbContext context = new NovaDbContext();
                PrintableDocument? document = invoice ? LoadInvoice(context, id, business) : LoadProForma(context, id, business);

                if (document == null)
                {
                    await ShowMessage(root, "Document unavailable", "The saved document could not be found.");
                    return;
                }

                DocumentPreviewWindow preview = new DocumentPreviewWindow(document);
                OpenPreviews.Add(preview);
                preview.Closed += (sender, e) => OpenPreviews.Remove(preview);
                preview.Activate();
            }
            catch (Exception ex)
            {
                await ShowMessage(root, "Could not open document preview", ex.Message);
            }
        }

        public static async Task<bool> ConfirmBusinessNameAsync(XamlRoot root)
        {
            if (!string.IsNullOrWhiteSpace(NovaAppearance.Preferences.BusinessName))
            {
                return true;
            }

            await ShowMessage(root, "Business name required",
                "Enter and save a business name in Settings > Business Profile before printing or exporting a PDF.");
            return false;
        }


        private static PrintableDocument? LoadInvoice(NovaDbContext context, int id, DocumentCompany business)
        {
            Invoice? inv = context.Invoices.AsNoTracking()
                    .Include(i => i.Customer)
                    .Include(i => i.Items)
                        .ThenInclude(i => i.Part)
                    .FirstOrDefault(i => i.Id == id);

            if (inv == null)
            {
                return null;
            }

            List<DocumentLine> lines = inv.Items.OrderBy(i => i.Id)
                    .Select(i => new DocumentLine(i.Part.PrimaryPartNumber, DescribePart(i.Part), i.Quantity, i.UnitPrice))
                    .ToList();

            return new PrintableDocument("Invoice", inv.InvoiceNumber, inv.Date, inv.DueDate, inv.Terms,
                business, CustomerInfo(inv.Customer), inv.ShippingAddress, inv.Notes, inv.ShippingCost, inv.SalesTaxRate, lines);
        }

        private static PrintableDocument? LoadProForma(NovaDbContext context, int id, DocumentCompany business)
        {
            ProForma? pf = context.ProFormas.AsNoTracking()
                    .Include(i => i.Customer)
                    .Include(i => i.Items)
                        .ThenInclude(i => i.Part)
                    .FirstOrDefault(i => i.Id == id);

            if (pf == null)
            {
                return null;
            }

            List<DocumentLine> lines = pf.Items.OrderBy(i => i.Id)
                    .Select(i => new DocumentLine(i.Part.PrimaryPartNumber, DescribePart(i.Part), i.Quantity, i.UnitPrice))
                    .ToList();

            return new PrintableDocument("Pro Forma", pf.ProformaNumber, pf.Date, null, pf.Terms,
                business, CustomerInfo(pf.Customer), pf.ShippingAddress, pf.Notes, pf.ShippingCost, pf.SalesTaxRate, lines);
        }

        private static string DescribePart(Part part)
        {
            return string.IsNullOrWhiteSpace(part.Description) ? part.PartName : part.Description;
        }

        private static DocumentCompany CustomerInfo(Company customer)
        {
            return new DocumentCompany(customer.Name, customer.Address, customer.Phone, customer.Email, customer.ContactName);
        }

        private static async Task ShowMessage(XamlRoot root, string title, string message)
        {
            ContentDialog dialog = DialogHelper.CreateDialog(title, "", "Okay", root);
            dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
            await dialog.ShowAsync();
        }
    }
}
