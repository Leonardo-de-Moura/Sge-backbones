namespace Sge.Domain.Entities;

public class QrCodeEvento
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Evento? Evento { get; set; }
    public Guid CriadoPorId { get; set; }
    public Usuario? CriadoPor { get; set; }

    public string Token { get; set; } = string.Empty;
    public bool Ativo { get; set; } = true;
    public DateTimeOffset ExpiraEm { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
}
