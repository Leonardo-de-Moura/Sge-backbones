using Sge.Domain.Enums;

namespace Sge.Domain.Common;

public static class DomainMappings
{
    public static string ToApiString(this PapelUsuario papel) => papel switch
    {
        PapelUsuario.Aluno => "Aluno",
        PapelUsuario.Professor => "Professor",
        PapelUsuario.Administrador => "Administrador",
        _ => "Aluno"
    };

    public static bool TryParsePapel(string? raw, out PapelUsuario papel)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "aluno":
            case "discente":
                papel = PapelUsuario.Aluno;
                return true;
            case "professor":
            case "docente":
                papel = PapelUsuario.Professor;
                return true;
            case "administrador":
            case "admin":
                papel = PapelUsuario.Administrador;
                return true;
            default:
                papel = PapelUsuario.Aluno;
                return false;
        }
    }

    public static string ToApiString(this ModalidadeEvento mod) => mod switch
    {
        ModalidadeEvento.Presencial => "Presencial",
        ModalidadeEvento.Online => "Online",
        ModalidadeEvento.Hibrido => "Híbrido",
        _ => "Presencial"
    };

    public static bool TryParseModalidade(string? raw, out ModalidadeEvento mod)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "presencial":
                mod = ModalidadeEvento.Presencial;
                return true;
            case "online":
                mod = ModalidadeEvento.Online;
                return true;
            case "híbrido":
            case "hibrido":
                mod = ModalidadeEvento.Hibrido;
                return true;
            default:
                mod = ModalidadeEvento.Presencial;
                return false;
        }
    }

    public static string ToApiString(this StatusEvento status) => status switch
    {
        StatusEvento.Aberto => "Aberto",
        StatusEvento.Esgotado => "Esgotado",
        StatusEvento.Encerrado => "Encerrado",
        StatusEvento.Cancelado => "Cancelado",
        _ => "Aberto"
    };

    public static bool TryParseStatusEvento(string? raw, out StatusEvento status)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "aberto":
                status = StatusEvento.Aberto;
                return true;
            case "esgotado":
                status = StatusEvento.Esgotado;
                return true;
            case "encerrado":
                status = StatusEvento.Encerrado;
                return true;
            case "cancelado":
                status = StatusEvento.Cancelado;
                return true;
            default:
                status = StatusEvento.Aberto;
                return false;
        }
    }

    public static string ToApiString(this StatusInscricao status) => status switch
    {
        StatusInscricao.Confirmado => "confirmado",
        StatusInscricao.Pendente => "pendente",
        StatusInscricao.Cancelado => "cancelado",
        _ => "confirmado"
    };

    public static string ToApiString(this StatusPresenca status) => status switch
    {
        StatusPresenca.Presente => "presente",
        StatusPresenca.Ausente => "ausente",
        StatusPresenca.Pendente => "pendente",
        _ => "pendente"
    };

    public static bool TryParseStatusPresenca(string? raw, out StatusPresenca status)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "presente":
                status = StatusPresenca.Presente;
                return true;
            case "ausente":
                status = StatusPresenca.Ausente;
                return true;
            case "pendente":
                status = StatusPresenca.Pendente;
                return true;
            default:
                status = StatusPresenca.Pendente;
                return false;
        }
    }

    public static string ToApiString(this StatusCertificado status) => status switch
    {
        StatusCertificado.Valido => "Valido",
        StatusCertificado.Revogado => "Revogado",
        _ => "Valido"
    };

    public static bool TryParseStatusCertificado(string? raw, out StatusCertificado status)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "valido":
            case "válido":
                status = StatusCertificado.Valido;
                return true;
            case "revogado":
                status = StatusCertificado.Revogado;
                return true;
            default:
                status = StatusCertificado.Valido;
                return false;
        }
    }

    public static string ToApiString(this TipoTokenEmail tipo) => tipo switch
    {
        TipoTokenEmail.ConfirmacaoEmail => "ConfirmacaoEmail",
        TipoTokenEmail.RedefinicaoSenha => "RedefinicaoSenha",
        _ => "ConfirmacaoEmail"
    };

    public static bool HasMinRole(PapelUsuario userRole, PapelUsuario minRole) =>
        (int)userRole >= (int)minRole;
}
