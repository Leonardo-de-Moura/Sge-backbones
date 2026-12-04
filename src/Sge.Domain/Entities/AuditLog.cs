namespace Sge.Domain.Entities;

public class AuditLog
{
    public Guid Id { get; set; }
    public Guid? AtorId { get; set; }
    public Usuario? Ator { get; set; }

    public string AtorNome { get; set; } = string.Empty;
    public string AtorEmail { get; set; } = string.Empty;
    public string Acao { get; set; } = string.Empty;
    public string TipoAlvo { get; set; } = string.Empty;
    public string? AlvoId { get; set; }
    public string RotuloAlvo { get; set; } = string.Empty;
    public string? DetalhesJson { get; set; }
    public string? IpOrigem { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
}
