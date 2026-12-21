using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StoreManager.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class MontagemComanda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TabNumber",
                table: "Sales",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Options",
                table: "SaleItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OptionsJson",
                table: "Products",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sales_TabNumber",
                table: "Sales",
                column: "TabNumber");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_TabNumber",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "TabNumber",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "Options",
                table: "SaleItems");

            migrationBuilder.DropColumn(
                name: "OptionsJson",
                table: "Products");
        }
    }
}
