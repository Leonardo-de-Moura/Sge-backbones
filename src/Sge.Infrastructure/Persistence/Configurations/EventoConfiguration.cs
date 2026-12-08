using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;

namespace Sge.Infrastructure.Persistence.Configurations;

public sealed class EventoConfiguration : IEntityTypeConfiguration<Evento>
{
    public void Configure(EntityTypeBuilder<Evento> builder)
    {
        builder.ToTable("eventos");
        builder.HasCheckConstraint("ck_eventos_titulo", "length(trim(titulo)) >= 3");
        builder.HasCheckConstraint("ck_eventos_modalidade", "modalidade IN ('Presencial', 'Online', 'Híbrido')");
        builder.HasCheckConstraint("ck_eventos_datas", "data_fim >= data_inicio");
        builder.HasCheckConstraint("ck_eventos_carga_horas", "carga_horaria_horas > 0");
        builder.HasCheckConstraint("ck_eventos_total_vagas", "total_vagas > 0");
        builder.HasCheckConstraint("ck_eventos_vagas_ocupadas", "vagas_ocupadas >= 0 AND vagas_ocupadas <= total_vagas");
        builder.HasCheckConstraint("ck_eventos_status", "status IN ('Aberto', 'Esgotado', 'Encerrado', 'Cancelado')");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.OrganizadorId).HasColumnName("organizador_id").IsRequired();
        builder.Property(x => x.Titulo).HasColumnName("titulo").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Descricao).HasColumnName("descricao").HasColumnType("text").IsRequired();
        builder.Property(x => x.Categoria).HasColumnName("categoria").HasMaxLength(60).IsRequired();
        builder.Property(x => x.Modalidade)
            .HasColumnName("modalidade")
            .HasMaxLength(20)
            .HasConversion(
                v => v.ToApiString(),
                v => ParseModalidade(v))
            .IsRequired();
        builder.Property(x => x.DataInicio).HasColumnName("data_inicio").IsRequired();
        builder.Property(x => x.DataFim).HasColumnName("data_fim").IsRequired();
        builder.Property(x => x.RotuloDiaMes).HasColumnName("rotulo_dia_mes").HasMaxLength(12);
        builder.Property(x => x.CargaHoraria).HasColumnName("carga_horaria").HasMaxLength(40).IsRequired();
        builder.Property(x => x.CargaHorariaHoras).HasColumnName("carga_horaria_horas").IsRequired();
        builder.Property(x => x.Local).HasColumnName("local").HasMaxLength(200).IsRequired();
        builder.Property(x => x.TotalVagas).HasColumnName("total_vagas").IsRequired();
        builder.Property(x => x.VagasOcupadas).HasColumnName("vagas_ocupadas").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasConversion<string>()
            .IsRequired();
        builder.Property(x => x.MotivoCancelamento).HasColumnName("motivo_cancelamento").HasMaxLength(500);
        builder.Property(x => x.ImagemUrl).HasColumnName("imagem_url").HasMaxLength(500);
        builder.Property(x => x.LinkReuniao).HasColumnName("link_reuniao").HasMaxLength(2048);

        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em").IsRequired();
        builder.Property(x => x.ExcluidoEm).HasColumnName("excluido_em");

        builder.HasOne(x => x.Organizador)
            .WithMany(u => u.EventosOrganizados)
            .HasForeignKey(x => x.OrganizadorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OrganizadorId).HasDatabaseName("ix_eventos_organizador_id");
        builder.HasIndex(x => x.Categoria).HasDatabaseName("ix_eventos_categoria");
        builder.HasIndex(x => x.DataInicio).HasDatabaseName("ix_eventos_data_inicio");
        builder.HasIndex(x => x.ExcluidoEm).HasDatabaseName("ix_eventos_excluido_em");

        builder.HasQueryFilter(x => x.ExcluidoEm == null);
    }

    private static ModalidadeEvento ParseModalidade(string value)
    {
        DomainMappings.TryParseModalidade(value, out var mod);
        return mod;
    }
}
