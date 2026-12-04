namespace Sge.Domain.Entities;

public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public Guid FamiliaId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string? SubstituidoPorHash { get; set; }
    public string? IpCriacao { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset ExpiraEm { get; set; }
    public DateTimeOffset? RevogadoEm { get; set; }
    public DateTimeOffset CriadoEm { get; set; }

    public bool EstaAtivo(DateTimeOffset agora) => RevogadoEm is null && ExpiraEm > agora;
}
