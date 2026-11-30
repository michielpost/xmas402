using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace xmas402.Database.Migrations;

/// <inheritdoc />
public partial class _20261130103322_AddReferral : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Referral",
            table: "Gifts",
            type: "TEXT",
            maxLength: 32,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Referral",
            table: "Gifts");
    }
}
