using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StoreManager.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Andamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DoneAt",
                table: "Sales",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "KitchenPrints",
                table: "Sales",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Vendas que já existiam contam como prontas: só as novas entram em "Em andamento".
            migrationBuilder.Sql("UPDATE Sales SET DoneAt = COALESCE(PaidAt, CreatedAt) WHERE Status <> 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DoneAt",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "KitchenPrints",
                table: "Sales");
        }
    }
}
