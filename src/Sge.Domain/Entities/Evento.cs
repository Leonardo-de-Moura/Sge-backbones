using Sge.Domain.Enums;

namespace Sge.Domain.Entities;

public class Evento
{
    public Guid Id { get; set; }
    public Guid OrganizadorId { get; set; }
    public Usuario? Organizador { get; set; }

    public string Titulo { get; set; } = string.Empty;
    public string Descricao { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public ModalidadeEvento Modalidade { get; set; } = ModalidadeEvento.Presencial;
    public DateTimeOffset DataInicio { get; set; }
    public DateTimeOffset DataFim { get; set; }
    public string? RotuloDiaMes { get; set; }
    public string CargaHoraria { get; set; } = string.Empty;
    public int CargaHorariaHoras { get; set; }
    public string Local { get; set; } = string.Empty;
    public int TotalVagas { get; set; }
    public int VagasOcupadas { get; set; }
    public StatusEvento Status { get; set; } = StatusEvento.Aberto;
    public string? MotivoCancelamento { get; set; }
    public string? ImagemUrl { get; set; }
    public string? LinkReuniao { get; set; }

    public uint RowVersion { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }
    public DateTimeOffset? ExcluidoEm { get; set; }

    public ICollection<AtividadeEvento> Atividades { get; set; } = new List<AtividadeEvento>();
    public ICollection<Inscricao> Inscricoes { get; set; } = new List<Inscricao>();
    public ICollection<QrCodeEvento> QrCodes { get; set; } = new List<QrCodeEvento>();
    public ICollection<Certificado> Certificados { get; set; } = new List<Certificado>();
}
