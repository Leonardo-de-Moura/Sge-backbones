using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Sge.Infrastructure.Persistence;

namespace Sge.Infrastructure.Persistence.Migrations;

[DbContext(typeof(SgeDbContext))]
[Migration("20261208150000_AddRootAdministratorAndMeetingLink")]
public sealed class AddRootAdministratorAndMeetingLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "administrador_raiz",
            table: "usuarios",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ux_usuarios_admin_raiz",
            table: "usuarios",
            column: "administrador_raiz",
            unique: true,
            filter: "administrador_raiz = TRUE");

        migrationBuilder.AddColumn<string>(
            name: "link_reuniao",
            table: "eventos",
            type: "character varying(2048)",
            maxLength: 2048,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "link_reuniao", table: "eventos");
        migrationBuilder.DropIndex(name: "ux_usuarios_admin_raiz", table: "usuarios");
        migrationBuilder.DropColumn(name: "administrador_raiz", table: "usuarios");
    }
}
