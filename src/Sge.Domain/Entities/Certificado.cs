using Sge.Domain.Enums;

namespace Sge.Domain.Entities;

public class Certificado
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }
    public Guid EventoId { get; set; }
    public Evento? Evento { get; set; }
    public Guid InscricaoId { get; set; }
    public Inscricao? Inscricao { get; set; }
    public Guid EmitidoPorId { get; set; }
    public Usuario? EmitidoPor { get; set; }

    public string CodigoValidacao { get; set; } = string.Empty;
    public string CargaHoraria { get; set; } = string.Empty;
    public StatusCertificado Status { get; set; } = StatusCertificado.Valido;
    public string? MotivoRevogacao { get; set; }
    public DateTimeOffset EmitidoEm { get; set; }
    public DateTimeOffset? RevogadoEm { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }
}
