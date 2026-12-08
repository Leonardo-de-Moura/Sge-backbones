using Sge.Domain.Enums;

namespace Sge.Domain.Entities;

public class Usuario
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string SenhaHash { get; set; } = string.Empty;
    public PapelUsuario Papel { get; set; } = PapelUsuario.Aluno;
    public string? Matricula { get; set; }
    public string? Siape { get; set; }
    public string? AvatarUrl { get; set; }
    public bool EmailConfirmado { get; set; }
    public bool Ativo { get; set; } = true;
    public bool AdministradorRaiz { get; set; }
    public int TentativasFalhas { get; set; }
    public DateTimeOffset? BloqueadoAte { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }
    public DateTimeOffset? ExcluidoEm { get; set; }

    public ICollection<Evento> EventosOrganizados { get; set; } = new List<Evento>();
    public ICollection<Inscricao> Inscricoes { get; set; } = new List<Inscricao>();
    public ICollection<Certificado> CertificadosRecebidos { get; set; } = new List<Certificado>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<TokenEmail> TokensEmail { get; set; } = new List<TokenEmail>();
}
