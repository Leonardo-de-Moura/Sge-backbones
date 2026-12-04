using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sge.Infrastructure.Persistence.Migrations
{
    public partial class InitialCreate : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "usuarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    senha_hash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    papel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    matricula = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    siape = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    avatar_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    email_confirmado = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    tentativas_falhas = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    bloqueado_ate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    excluido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usuarios", x => x.id);
                    table.CheckConstraint("ck_usuarios_nome", "length(trim(nome)) >= 3");
                    table.CheckConstraint("ck_usuarios_papel", "papel IN ('Aluno', 'Professor', 'Administrador')");
                    table.CheckConstraint("ck_usuarios_tentativas_falhas", "tentativas_falhas >= 0");
                });

            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ator_nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ator_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    acao = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    tipo_alvo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    alvo_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    rotulo_alvo = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    detalhes_json = table.Column<string>(type: "jsonb", nullable: true),
                    ip_origem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.id);
                    table.ForeignKey(
                        name: "FK_audit_logs_usuarios_ator_id",
                        column: x => x.ator_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "eventos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organizador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: false),
                    categoria = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    modalidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data_inicio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    data_fim = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rotulo_dia_mes = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    carga_horaria = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    carga_horaria_horas = table.Column<int>(type: "integer", nullable: false),
                    local = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    total_vagas = table.Column<int>(type: "integer", nullable: false),
                    vagas_ocupadas = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo_cancelamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    imagem_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    excluido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos", x => x.id);
                    table.CheckConstraint("ck_eventos_carga_horas", "carga_horaria_horas > 0");
                    table.CheckConstraint("ck_eventos_datas", "data_fim >= data_inicio");
                    table.CheckConstraint("ck_eventos_modalidade", "modalidade IN ('Presencial', 'Online', 'Híbrido')");
                    table.CheckConstraint("ck_eventos_status", "status IN ('Aberto', 'Esgotado', 'Encerrado', 'Cancelado')");
                    table.CheckConstraint("ck_eventos_titulo", "length(trim(titulo)) >= 3");
                    table.CheckConstraint("ck_eventos_total_vagas", "total_vagas > 0");
                    table.CheckConstraint("ck_eventos_vagas_ocupadas", "vagas_ocupadas >= 0 AND vagas_ocupadas <= total_vagas");
                    table.ForeignKey(
                        name: "FK_eventos_usuarios_organizador_id",
                        column: x => x.organizador_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    substituido_por_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ip_criacao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revogado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "FK_refresh_tokens_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tokens_email",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tokens_email", x => x.id);
                    table.CheckConstraint("ck_tokens_email_tipo", "tipo IN ('ConfirmacaoEmail', 'RedefinicaoSenha')");
                    table.ForeignKey(
                        name: "FK_tokens_email_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "atividades_evento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    horario = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    palestrante = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    local = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ordem = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_atividades_evento", x => x.id);
                    table.ForeignKey(
                        name: "FK_atividades_evento_eventos_evento_id",
                        column: x => x.evento_id,
                        principalTable: "eventos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "inscricoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    codigo_ticket = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status_presenca = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    checkin_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inscricoes", x => x.id);
                    table.CheckConstraint("ck_inscricoes_presenca", "status_presenca IN ('pendente', 'presente', 'ausente')");
                    table.CheckConstraint("ck_inscricoes_status", "status IN ('confirmado', 'pendente', 'cancelado')");
                    table.ForeignKey(
                        name: "FK_inscricoes_eventos_evento_id",
                        column: x => x.evento_id,
                        principalTable: "eventos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inscricoes_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "qrcodes_evento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_qrcodes_evento", x => x.id);
                    table.ForeignKey(
                        name: "FK_qrcodes_evento_eventos_evento_id",
                        column: x => x.evento_id,
                        principalTable: "eventos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_qrcodes_evento_usuarios_criado_por_id",
                        column: x => x.criado_por_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "certificados",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    inscricao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    emitido_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo_validacao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    carga_horaria = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo_revogacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    emitido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revogado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_certificados", x => x.id);
                    table.CheckConstraint("ck_certificados_status", "status IN ('Valido', 'Revogado')");
                    table.ForeignKey(
                        name: "FK_certificados_eventos_evento_id",
                        column: x => x.evento_id,
                        principalTable: "eventos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_certificados_inscricoes_inscricao_id",
                        column: x => x.inscricao_id,
                        principalTable: "inscricoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_certificados_usuarios_emitido_por_id",
                        column: x => x.emitido_por_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_certificados_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(name: "ix_atividades_evento_evento_id", table: "atividades_evento", column: "evento_id");
            migrationBuilder.CreateIndex(name: "ix_audit_logs_acao", table: "audit_logs", column: "acao");
            migrationBuilder.CreateIndex(name: "ix_audit_logs_ator_id", table: "audit_logs", column: "ator_id");
            migrationBuilder.CreateIndex(name: "ix_audit_logs_criado_em", table: "audit_logs", column: "criado_em");
            migrationBuilder.CreateIndex(name: "ix_certificados_emitido_por_id", table: "certificados", column: "emitido_por_id");
            migrationBuilder.CreateIndex(name: "ix_certificados_evento_id", table: "certificados", column: "evento_id");
            migrationBuilder.CreateIndex(name: "ix_certificados_usuario_id", table: "certificados", column: "usuario_id");
            migrationBuilder.CreateIndex(name: "ux_certificados_codigo", table: "certificados", column: "codigo_validacao", unique: true);
            migrationBuilder.CreateIndex(name: "ux_certificados_inscricao", table: "certificados", column: "inscricao_id", unique: true);
            migrationBuilder.CreateIndex(name: "ix_eventos_categoria", table: "eventos", column: "categoria");
            migrationBuilder.CreateIndex(name: "ix_eventos_data_inicio", table: "eventos", column: "data_inicio");
            migrationBuilder.CreateIndex(name: "ix_eventos_excluido_em", table: "eventos", column: "excluido_em");
            migrationBuilder.CreateIndex(name: "ix_eventos_organizador_id", table: "eventos", column: "organizador_id");
            migrationBuilder.CreateIndex(name: "ix_inscricoes_evento_id", table: "inscricoes", column: "evento_id");
            migrationBuilder.CreateIndex(name: "ix_inscricoes_usuario_id", table: "inscricoes", column: "usuario_id");
            migrationBuilder.CreateIndex(name: "ux_inscricoes_ticket", table: "inscricoes", column: "codigo_ticket", unique: true);
            migrationBuilder.CreateIndex(name: "ux_inscricoes_usuario_evento_ativa", table: "inscricoes", columns: new[] { "usuario_id", "evento_id" }, unique: true, filter: "status <> 'cancelado'");
            migrationBuilder.CreateIndex(name: "ix_qrcodes_evento_criado_por_id", table: "qrcodes_evento", column: "criado_por_id");
            migrationBuilder.CreateIndex(name: "ux_qrcodes_evento_ativo", table: "qrcodes_evento", column: "evento_id", unique: true, filter: "ativo = true");
            migrationBuilder.CreateIndex(name: "ux_qrcodes_token", table: "qrcodes_evento", column: "token", unique: true);
            migrationBuilder.CreateIndex(name: "ix_refresh_tokens_expira", table: "refresh_tokens", column: "expira_em");
            migrationBuilder.CreateIndex(name: "ix_refresh_tokens_familia", table: "refresh_tokens", column: "familia_id");
            migrationBuilder.CreateIndex(name: "ix_refresh_tokens_usuario_id", table: "refresh_tokens", column: "usuario_id");
            migrationBuilder.CreateIndex(name: "ux_refresh_tokens_hash", table: "refresh_tokens", column: "token_hash", unique: true);
            migrationBuilder.CreateIndex(name: "ix_tokens_email_usuario_id", table: "tokens_email", column: "usuario_id");
            migrationBuilder.CreateIndex(name: "ux_tokens_email_hash", table: "tokens_email", column: "token_hash", unique: true);
            migrationBuilder.CreateIndex(name: "ix_usuarios_excluido_em", table: "usuarios", column: "excluido_em");
            migrationBuilder.CreateIndex(name: "ux_usuarios_email", table: "usuarios", column: "email", unique: true, filter: "excluido_em IS NULL");
            migrationBuilder.CreateIndex(name: "ux_usuarios_matricula", table: "usuarios", column: "matricula", unique: true, filter: "matricula IS NOT NULL AND excluido_em IS NULL");
            migrationBuilder.CreateIndex(name: "ux_usuarios_siape", table: "usuarios", column: "siape", unique: true, filter: "siape IS NOT NULL AND excluido_em IS NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "atividades_evento");
            migrationBuilder.DropTable(name: "audit_logs");
            migrationBuilder.DropTable(name: "certificados");
            migrationBuilder.DropTable(name: "qrcodes_evento");
            migrationBuilder.DropTable(name: "refresh_tokens");
            migrationBuilder.DropTable(name: "tokens_email");
            migrationBuilder.DropTable(name: "inscricoes");
            migrationBuilder.DropTable(name: "eventos");
            migrationBuilder.DropTable(name: "usuarios");
        }
    }
}
