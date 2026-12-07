using System.Linq.Expressions;
using Sge.Domain.Entities;
using Sge.Domain.Enums;

namespace Sge.Domain.Common;

/// <summary>
/// Shared status rules for registration counts and capacity calculations.
/// Pending and cancelled registrations do not consume an event vacancy.
/// </summary>
public static class InscricaoRules
{
    public static readonly Expression<Func<Inscricao, bool>> ConsomeVagaPredicate =
        inscricao => inscricao.Status == StatusInscricao.Confirmado;

    public static readonly Expression<Func<Inscricao, bool>> AtivaPredicate =
        inscricao => inscricao.Status != StatusInscricao.Cancelado;

    public static bool ConsomeVaga(StatusInscricao status) => status == StatusInscricao.Confirmado;

    public static bool EstaAtiva(StatusInscricao status) => status != StatusInscricao.Cancelado;
}
