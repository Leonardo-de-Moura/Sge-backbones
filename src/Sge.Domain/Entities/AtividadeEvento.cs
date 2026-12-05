namespace Sge.Domain.Entities;

public class AtividadeEvento
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Evento? Evento { get; set; }

    public string Titulo { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public string? Tipo { get; set; }
    public string Horario { get; set; } = string.Empty;
    public DateTimeOffset? DataInicio { get; set; }
    public DateTimeOffset? DataFim { get; set; }
    public string? Palestrante { get; set; }
    public string? Local { get; set; }
    public int? VagasDisponiveis { get; set; }
    public int Ordem { get; set; } = 1;
}
