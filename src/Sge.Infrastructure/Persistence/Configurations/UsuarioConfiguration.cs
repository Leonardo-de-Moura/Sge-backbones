using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sge.Domain.Entities;

namespace Sge.Infrastructure.Persistence.Configurations;

public sealed class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("usuarios");
        builder.HasCheckConstraint("ck_usuarios_nome", "length(trim(nome)) >= 3");
        builder.HasCheckConstraint("ck_usuarios_papel", "papel IN ('Aluno', 'Professor', 'Administrador')");
        builder.HasCheckConstraint("ck_usuarios_tentativas_falhas", "tentativas_falhas >= 0");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.Nome).HasColumnName("nome").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        builder.Property(x => x.SenhaHash).HasColumnName("senha_hash").HasMaxLength(255).IsRequired();
        builder.Property(x => x.Papel).HasColumnName("papel").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Matricula).HasColumnName("matricula").HasMaxLength(40);
        builder.Property(x => x.Siape).HasColumnName("siape").HasMaxLength(40);
        builder.Property(x => x.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(500);
        builder.Property(x => x.EmailConfirmado).HasColumnName("email_confirmado").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.Ativo).HasColumnName("ativo").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.AdministradorRaiz).HasColumnName("administrador_raiz").HasDefaultValue(false).IsRequired();
        builder.HasIndex(x => x.AdministradorRaiz).IsUnique().HasFilter("administrador_raiz = TRUE").HasDatabaseName("ux_usuarios_admin_raiz");
        builder.Property(x => x.TentativasFalhas).HasColumnName("tentativas_falhas").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.BloqueadoAte).HasColumnName("bloqueado_ate");
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em").IsRequired();
        builder.Property(x => x.ExcluidoEm).HasColumnName("excluido_em");

        builder.HasIndex(x => x.Email)
            .IsUnique()
            .HasDatabaseName("ux_usuarios_email")
            .HasFilter("excluido_em IS NULL");

        builder.HasIndex(x => x.Matricula)
            .IsUnique()
            .HasDatabaseName("ux_usuarios_matricula")
            .HasFilter("matricula IS NOT NULL AND excluido_em IS NULL");

        builder.HasIndex(x => x.Siape)
            .IsUnique()
            .HasDatabaseName("ux_usuarios_siape")
            .HasFilter("siape IS NOT NULL AND excluido_em IS NULL");

        builder.HasIndex(x => x.ExcluidoEm).HasDatabaseName("ix_usuarios_excluido_em");

        builder.HasQueryFilter(x => x.ExcluidoEm == null);
    }
}
