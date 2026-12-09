using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nova.Data.Models
{
    public class Invoice
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = "";

        public int CustomerId { get; set; }
        public Company Customer { get; set; } = null!;

        public int? SourceProFormaId { get; set; }
        public ProForma? SourceProForma { get; set; }

        public DateTime Date { get; set; }
        public DateTime? DueDate { get; set; }
        public DateTime? LastFollowUpDate { get; set; }
        public string LastFollowUpNote { get; set; } = "";
        public string Terms { get; set; } = "";
        public string ShippingAddress { get; set; } = "";
        public string Notes { get; set; } = "";

        public decimal ShippingCost { get; set; }
        public decimal SalesTaxRate { get; set; }

        public string Status { get; set; } = "Draft";

        public List<InvoiceItem> Items { get; set; } = new();
    }
}
