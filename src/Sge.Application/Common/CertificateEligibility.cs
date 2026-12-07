using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Common;

/// <summary>Shared eligibility policy for initial issue and administrative reissue.</summary>
public static class CertificateEligibility
{
    public static void EnsureEventCanIssue(Evento evento, DateTimeOffset now)
    {
        if (evento.Status == StatusEvento.Cancelado)
            throw new ConflictException("Não é possível emitir certificado para um evento cancelado.");

        if (evento.DataFim > now)
            throw new ConflictException("O certificado só pode ser emitido após o encerramento do evento.");
    }

    public static void EnsureEligible(Inscricao inscricao, Evento evento, DateTimeOffset now)
    {
        EnsureEventCanIssue(evento, now);

        if (inscricao.EventoId != evento.Id ||
            inscricao.Status != StatusInscricao.Confirmado ||
            inscricao.StatusPresenca != StatusPresenca.Presente ||
            inscricao.CheckInEm is null ||
            inscricao.CheckInEm.Value > now)
        {
            throw new ConflictException("A inscrição não atende aos requisitos atuais para emissão do certificado.");
        }
    }

    public static void EnsureCertificateMatchesRegistration(Certificado certificado, Inscricao inscricao)
    {
        if (certificado.InscricaoId != inscricao.Id ||
            certificado.EventoId != inscricao.EventoId ||
            certificado.UsuarioId != inscricao.UsuarioId)
        {
            throw new ConflictException("O certificado não corresponde à inscrição e ao participante associados.");
        }
    }
}
