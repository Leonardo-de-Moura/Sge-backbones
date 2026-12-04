using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class CertificadoService
{
    private readonly ISgeDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly ICertificatePdfGenerator _pdfGenerator;
    private readonly IDateTimeProvider _clock;

    public CertificadoService(
        ISgeDbContext db,
        ITokenService tokenService,
        ICertificatePdfGenerator pdfGenerator,
        IDateTimeProvider clock)
    {
        _db = db;
        _tokenService = tokenService;
        _pdfGenerator = pdfGenerator;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CertificateItemDto>> GetMyCertificatesAsync(Guid userId, CancellationToken ct = default)
    {
        var list = await _db.Certificados
            .AsNoTracking()
            .Include(c => c.Evento)
            .Include(c => c.Usuario)
            .Where(c => c.UsuarioId == userId && c.Status == StatusCertificado.Valido)
            .OrderByDescending(c => c.EmitidoEm)
            .ToListAsync(ct);

        return list.Select(c => new CertificateItemDto
        {
            Id = c.Id.ToString(),
            EventId = c.EventoId.ToString(),
            EventTitle = c.Evento?.Titulo ?? "Evento IFCE",
            IssueDate = c.EmitidoEm.ToString("dd/MM/yyyy"),
            Workload = c.CargaHoraria,
            ValidationCode = c.CodigoValidacao,
            ParticipantName = c.Usuario?.Nome ?? string.Empty
        }).ToList();
    }

    public async Task<ValidatedCertificateDto> ValidateByCodeAsync(string rawCode, CancellationToken ct = default)
    {
        var code = Uri.UnescapeDataString(rawCode).Trim().ToUpperInvariant();
        var cert = await _db.Certificados
            .AsNoTracking()
            .Include(c => c.Evento)
            .Include(c => c.Usuario)
            .FirstOrDefaultAsync(c => c.CodigoValidacao.ToUpper() == code, ct);

        if (cert is null || cert.Status == StatusCertificado.Revogado)
            throw new NotFoundException("Código de validação não localizado ou certificado revogado.");

        return new ValidatedCertificateDto
        {
            Valid = true,
            ValidationCode = cert.CodigoValidacao,
            ParticipantName = cert.Usuario?.Nome ?? string.Empty,
            EventTitle = cert.Evento?.Titulo ?? "Evento IFCE",
            Workload = cert.CargaHoraria,
            IssueDate = cert.EmitidoEm.ToString("dd/MM/yyyy"),
            Institution = "Instituto Federal do Ceará (IFCE) - Campus Cedro"
        };
    }

    public async Task<IssueResultDto> IssueCertificatesAsync(
        IssueCertificatesRequestDto dto,
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == dto.EventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);

        var query = _db.Inscricoes
            .Include(i => i.Certificado)
            .Where(i => i.EventoId == dto.EventId &&
                        i.Status == StatusInscricao.Confirmado &&
                        i.StatusPresenca == StatusPresenca.Presente);

        if (dto.AttendanceIds is { Count: > 0 })
        {
            query = query.Where(i => dto.AttendanceIds.Contains(i.Id));
        }

        var targets = await query.ToListAsync(ct);
        var now = _clock.UtcNow;
        var issuedCodes = new List<string>();

        foreach (var reg in targets)
        {
            if (reg.Certificado is not null)
            {
                if (reg.Certificado.Status == StatusCertificado.Valido)
                    continue;

                var newCode = _tokenService.GenerateValidationCode();
                reg.Certificado.Status = StatusCertificado.Valido;
                reg.Certificado.CodigoValidacao = newCode;
                reg.Certificado.EmitidoEm = now;
                reg.Certificado.RevogadoEm = null;
                reg.Certificado.MotivoRevogacao = null;
                reg.Certificado.AtualizadoEm = now;
                reg.Certificado.EmitidoPorId = actorId;
                issuedCodes.Add(newCode);
                continue;
            }

            var code = _tokenService.GenerateValidationCode();
            _db.Certificados.Add(new Certificado
            {
                Id = Guid.NewGuid(),
                UsuarioId = reg.UsuarioId,
                EventoId = ev.Id,
                InscricaoId = reg.Id,
                EmitidoPorId = actorId,
                CodigoValidacao = code,
                CargaHoraria = ev.CargaHoraria,
                Status = StatusCertificado.Valido,
                EmitidoEm = now,
                AtualizadoEm = now
            });
            issuedCodes.Add(code);
        }

        await _db.SaveChangesAsync(ct);

        return new IssueResultDto
        {
            TotalIssued = issuedCodes.Count,
            IssuedCodes = issuedCodes
        };
    }

    public async Task<(byte[] PdfBytes, string FileName)> DownloadPdfAsync(
        Guid certificateId,
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        var cert = await _db.Certificados
            .AsNoTracking()
            .Include(c => c.Evento)
            .Include(c => c.Usuario)
            .FirstOrDefaultAsync(c => c.Id == certificateId, ct)
            ?? throw new NotFoundException("Certificado não encontrado.");

        var isOwner = cert.UsuarioId == actorId;
        var isOrganizer = cert.Evento?.OrganizadorId == actorId;
        if (!isOwner && !isOrganizer && actorRole != PapelUsuario.Administrador)
            throw new ForbiddenException("Você não tem permissão para baixar este documento.");

        if (cert.Status == StatusCertificado.Revogado)
            throw new ConflictException("Este certificado foi revogado e não está disponível para download.");

        var bytes = _pdfGenerator.Generate(
            cert.Usuario?.Nome ?? "Participante",
            cert.Evento?.Titulo ?? "Evento Acadêmico",
            cert.CargaHoraria,
            cert.EmitidoEm.ToString("dd/MM/yyyy"),
            cert.CodigoValidacao);

        return (bytes, $"certificado-{cert.Id}.pdf");
    }
}
