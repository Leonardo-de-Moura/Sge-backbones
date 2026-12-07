using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;

namespace Sge.Infrastructure.Persistence.Configurations;

public sealed class AtividadeEventoConfiguration : IEntityTypeConfiguration<AtividadeEvento>
{
    public void Configure(EntityTypeBuilder<AtividadeEvento> builder)
    {
        builder.ToTable("atividades_evento");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.EventoId).HasColumnName("evento_id").IsRequired();
        builder.Property(x => x.Titulo).HasColumnName("titulo").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Descricao).HasColumnName("descricao");
        builder.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(60);
        builder.Property(x => x.Horario).HasColumnName("horario").HasMaxLength(60).IsRequired();
        builder.Property(x => x.DataInicio).HasColumnName("data_inicio");
        builder.Property(x => x.DataFim).HasColumnName("data_fim");
        builder.Property(x => x.Palestrante).HasColumnName("palestrante").HasMaxLength(150);
        builder.Property(x => x.Local).HasColumnName("local").HasMaxLength(150);
        builder.Property(x => x.VagasDisponiveis).HasColumnName("vagas_disponiveis");
        builder.Property(x => x.Ordem).HasColumnName("ordem").HasDefaultValue(1).IsRequired();

        builder.HasOne(x => x.Evento)
            .WithMany(e => e.Atividades)
            .HasForeignKey(x => x.EventoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.EventoId).HasDatabaseName("ix_atividades_evento_evento_id");
    }
}

public sealed class InscricaoConfiguration : IEntityTypeConfiguration<Inscricao>
{
    public void Configure(EntityTypeBuilder<Inscricao> builder)
    {
        builder.ToTable("inscricoes");
        builder.HasCheckConstraint("ck_inscricoes_status", "status IN ('confirmado', 'pendente', 'cancelado')");
        builder.HasCheckConstraint("ck_inscricoes_presenca", "status_presenca IN ('pendente', 'presente', 'ausente')");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.EventoId).HasColumnName("evento_id").IsRequired();
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasConversion(
                v => v.ToApiString(),
                v => v == "cancelado" ? StatusInscricao.Cancelado : v == "pendente" ? StatusInscricao.Pendente : StatusInscricao.Confirmado)
            .IsRequired();
        builder.Property(x => x.CodigoTicket).HasColumnName("codigo_ticket").HasMaxLength(64).IsRequired();
        builder.Property(x => x.StatusPresenca)
            .HasColumnName("status_presenca")
            .HasMaxLength(20)
            .HasConversion(
                v => v.ToApiString(),
                v => v == "presente" ? StatusPresenca.Presente : v == "ausente" ? StatusPresenca.Ausente : StatusPresenca.Pendente)
            .IsRequired();
        builder.Property(x => x.CheckInEm).HasColumnName("checkin_em");

        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em").IsRequired();

        builder.HasOne(x => x.Usuario)
            .WithMany(u => u.Inscricoes)
            .HasForeignKey(x => x.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Evento)
            .WithMany(e => e.Inscricoes)
            .HasForeignKey(x => x.EventoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CodigoTicket).IsUnique().HasDatabaseName("ux_inscricoes_ticket");
        builder.HasIndex(x => x.UsuarioId).HasDatabaseName("ix_inscricoes_usuario_id");
        builder.HasIndex(x => x.EventoId).HasDatabaseName("ix_inscricoes_evento_id");

        builder.HasIndex(x => new { x.UsuarioId, x.EventoId })
            .IsUnique()
            .HasDatabaseName("ux_inscricoes_usuario_evento_ativa")
            .HasFilter("status <> 'cancelado'");
    }
}

public sealed class QrCodeEventoConfiguration : IEntityTypeConfiguration<QrCodeEvento>
{
    public void Configure(EntityTypeBuilder<QrCodeEvento> builder)
    {
        builder.ToTable("qrcodes_evento");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.EventoId).HasColumnName("evento_id").IsRequired();
        builder.Property(x => x.CriadoPorId).HasColumnName("criado_por_id").IsRequired();
        builder.Property(x => x.Token).HasColumnName("token").HasMaxLength(128).IsRequired();
        builder.Property(x => x.Ativo).HasColumnName("ativo").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.ExpiraEm).HasColumnName("expira_em").IsRequired();
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();

        builder.HasOne(x => x.Evento)
            .WithMany(e => e.QrCodes)
            .HasForeignKey(x => x.EventoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CriadoPor)
            .WithMany()
            .HasForeignKey(x => x.CriadoPorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.Token).IsUnique().HasDatabaseName("ux_qrcodes_token");
        builder.HasIndex(x => x.EventoId)
            .IsUnique()
            .HasDatabaseName("ux_qrcodes_evento_ativo")
            .HasFilter("ativo = true");
    }
}

public sealed class CertificadoConfiguration : IEntityTypeConfiguration<Certificado>
{
    public void Configure(EntityTypeBuilder<Certificado> builder)
    {
        builder.ToTable("certificados");
        builder.HasCheckConstraint("ck_certificados_status", "status IN ('Valido', 'Revogado')");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.EventoId).HasColumnName("evento_id").IsRequired();
        builder.Property(x => x.InscricaoId).HasColumnName("inscricao_id").IsRequired();
        builder.Property(x => x.EmitidoPorId).HasColumnName("emitido_por_id").IsRequired();
        builder.Property(x => x.CodigoValidacao).HasColumnName("codigo_validacao").HasMaxLength(64).IsRequired();
        builder.Property(x => x.CargaHoraria).HasColumnName("carga_horaria").HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(x => x.MotivoRevogacao).HasColumnName("motivo_revogacao").HasMaxLength(500);
        builder.Property(x => x.EmitidoEm).HasColumnName("emitido_em").IsRequired();
        builder.Property(x => x.RevogadoEm).HasColumnName("revogado_em");
        builder.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em").IsRequired();

        builder.HasOne(x => x.Usuario)
            .WithMany(u => u.CertificadosRecebidos)
            .HasForeignKey(x => x.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Evento)
            .WithMany(e => e.Certificados)
            .HasForeignKey(x => x.EventoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Inscricao)
            .WithOne(i => i.Certificado)
            .HasForeignKey<Certificado>(x => x.InscricaoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.EmitidoPor)
            .WithMany()
            .HasForeignKey(x => x.EmitidoPorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CodigoValidacao).IsUnique().HasDatabaseName("ux_certificados_codigo");
        builder.HasIndex(x => x.InscricaoId).IsUnique().HasDatabaseName("ux_certificados_inscricao");
        builder.HasIndex(x => x.UsuarioId).HasDatabaseName("ix_certificados_usuario_id");
        builder.HasIndex(x => x.EventoId).HasDatabaseName("ix_certificados_evento_id");
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.FamiliaId).HasColumnName("familia_id").IsRequired();
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(x => x.SubstituidoPorHash).HasColumnName("substituido_por_hash").HasMaxLength(128);
        builder.Property(x => x.IpCriacao).HasColumnName("ip_criacao").HasMaxLength(64);
        builder.Property(x => x.UserAgent).HasColumnName("user_agent").HasMaxLength(300);
        builder.Property(x => x.ExpiraEm).HasColumnName("expira_em").IsRequired();
        builder.Property(x => x.RevogadoEm).HasColumnName("revogado_em");
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();

        builder.HasOne(x => x.Usuario)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(x => x.UsuarioId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_hash");
        builder.HasIndex(x => x.FamiliaId).HasDatabaseName("ix_refresh_tokens_familia");
        builder.HasIndex(x => x.ExpiraEm).HasDatabaseName("ix_refresh_tokens_expira");
    }
}

public sealed class TokenEmailConfiguration : IEntityTypeConfiguration<TokenEmail>
{
    public void Configure(EntityTypeBuilder<TokenEmail> builder)
    {
        builder.ToTable("tokens_email");
        builder.HasCheckConstraint("ck_tokens_email_tipo", "tipo IN ('ConfirmacaoEmail', 'RedefinicaoSenha')");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(x => x.ExpiraEm).HasColumnName("expira_em").IsRequired();
        builder.Property(x => x.UsadoEm).HasColumnName("usado_em");
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();

        builder.HasOne(x => x.Usuario)
            .WithMany(u => u.TokensEmail)
            .HasForeignKey(x => x.UsuarioId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_tokens_email_hash");
        builder.HasIndex(x => x.UsuarioId).HasDatabaseName("ix_tokens_email_usuario_id");
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.AtorId).HasColumnName("ator_id");
        builder.Property(x => x.AtorNome).HasColumnName("ator_nome").HasMaxLength(150).IsRequired();
        builder.Property(x => x.AtorEmail).HasColumnName("ator_email").HasMaxLength(254).IsRequired();
        builder.Property(x => x.Acao).HasColumnName("acao").HasMaxLength(80).IsRequired();
        builder.Property(x => x.TipoAlvo).HasColumnName("tipo_alvo").HasMaxLength(60).IsRequired();
        builder.Property(x => x.AlvoId).HasColumnName("alvo_id").HasMaxLength(64);
        builder.Property(x => x.RotuloAlvo).HasColumnName("rotulo_alvo").HasMaxLength(255).IsRequired();
        builder.Property(x => x.DetalhesJson).HasColumnName("detalhes_json").HasColumnType("jsonb");
        builder.Property(x => x.IpOrigem).HasColumnName("ip_origem").HasMaxLength(64);
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64);
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();

        builder.HasOne(x => x.Ator)
            .WithMany()
            .HasForeignKey(x => x.AtorId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.Acao).HasDatabaseName("ix_audit_logs_acao");
        builder.HasIndex(x => x.CriadoEm).HasDatabaseName("ix_audit_logs_criado_em");
    }
}
