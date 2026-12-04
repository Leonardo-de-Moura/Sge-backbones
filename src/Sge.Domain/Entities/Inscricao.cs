using Sge.Domain.Enums;

namespace Sge.Domain.Entities;

public class Inscricao
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }
    public Guid EventoId { get; set; }
    public Evento? Evento { get; set; }

    public StatusInscricao Status { get; set; } = StatusInscricao.Confirmado;
    public string CodigoTicket { get; set; } = string.Empty;
    public StatusPresenca StatusPresenca { get; set; } = StatusPresenca.Pendente;
    public DateTimeOffset? CheckInEm { get; set; }

    public uint RowVersion { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }

    public Certificado? Certificado { get; set; }
}
