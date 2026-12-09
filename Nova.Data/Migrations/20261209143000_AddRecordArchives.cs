using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nova.Data.Migrations
{
    public partial class AddRecordArchives : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Parts",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsCustomerArchived",
                table: "Companies",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsVendorArchived",
                table: "Companies",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            //Bring customers archived by the old delete action into Show archived
            migrationBuilder.Sql("""
                UPDATE Companies
                SET IsCustomer = 1, IsCustomerArchived = 1
                WHERE IsCustomer = 0 AND IsVendor = 0
                  AND (EXISTS (SELECT 1 FROM Invoices WHERE Invoices.CustomerId = Companies.Id)
                       OR EXISTS (SELECT 1 FROM ProFormas WHERE ProFormas.CustomerId = Companies.Id));
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Companies SET IsCustomer = 0 WHERE IsCustomerArchived = 1 AND IsVendor = 0;");
            migrationBuilder.DropColumn(name: "IsArchived", table: "Parts");
            migrationBuilder.DropColumn(name: "IsCustomerArchived", table: "Companies");
            migrationBuilder.DropColumn(name: "IsVendorArchived", table: "Companies");
        }
    }
}
