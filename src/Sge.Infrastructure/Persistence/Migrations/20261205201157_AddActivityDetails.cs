using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sge.Infrastructure.Persistence.Migrations
{
    public partial class AddActivityDetails : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "data_fim",
                table: "atividades_evento",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "data_inicio",
                table: "atividades_evento",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descricao",
                table: "atividades_evento",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                table: "atividades_evento",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vagas_disponiveis",
                table: "atividades_evento",
                type: "integer",
                nullable: true);

        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "data_fim",
                table: "atividades_evento");

            migrationBuilder.DropColumn(
                name: "data_inicio",
                table: "atividades_evento");

            migrationBuilder.DropColumn(
                name: "descricao",
                table: "atividades_evento");

            migrationBuilder.DropColumn(
                name: "tipo",
                table: "atividades_evento");

            migrationBuilder.DropColumn(
                name: "vagas_disponiveis",
                table: "atividades_evento");
        }
    }
}
