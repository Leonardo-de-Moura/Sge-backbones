using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Sge.Infrastructure.Persistence;

namespace Sge.Infrastructure.Persistence.Migrations;

[DbContext(typeof(SgeDbContext))]
[Migration("20261206120000_IncreaseTicketCodeLength")]
public partial class IncreaseTicketCodeLength : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "codigo_ticket",
            table: "inscricoes",
            type: "character varying(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"DO $migration$
            BEGIN
                IF EXISTS (SELECT 1 FROM inscricoes WHERE length(codigo_ticket) > 40) THEN
                    RAISE EXCEPTION USING
                        ERRCODE = '22001',
                        MESSAGE = 'Cannot downgrade codigo_ticket to 40 characters: longer tickets exist.';
                END IF;
            END;
            $migration$;");

        migrationBuilder.AlterColumn<string>(
            name: "codigo_ticket",
            table: "inscricoes",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(64)",
            oldMaxLength: 64);
    }
}
