using Sge.Domain.Enums;

namespace Sge.Domain.Entities;

public class TokenEmail
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public TipoTokenEmail Tipo { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiraEm { get; set; }
    public DateTimeOffset? UsadoEm { get; set; }
    public DateTimeOffset CriadoEm { get; set; }

    public bool EstaValido(DateTimeOffset agora) => UsadoEm is null && ExpiraEm > agora;
}
