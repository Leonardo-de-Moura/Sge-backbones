using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Route("api/certificates")]
public sealed class CertificatesController : ApiControllerBase
{
    private readonly CertificadoService _certificadoService;

    public CertificatesController(CertificadoService certificadoService) => _certificadoService = certificadoService;

    [Authorize(Policy = "AlunoOrAbove")]
    [HttpGet("my")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CertificateItemDto>>>> GetMyCertificates(CancellationToken ct)
    {
        var list = await _certificadoService.GetMyCertificatesAsync(CurrentUserId, ct);
        return OkEnvelope(list);
    }

    [AllowAnonymous]
    [HttpGet("validate/{code}")]
    public async Task<ActionResult<ApiResponse<ValidatedCertificateDto>>> Validate(string code, CancellationToken ct)
    {
        var result = await _certificadoService.ValidateByCodeAsync(code, ct);
        return OkEnvelope(result);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPost("issue")]
    public async Task<ActionResult<ApiResponse<IssueResultDto>>> Issue(
        [FromBody] IssueCertificatesRequestDto dto,
        CancellationToken ct)
    {
        var result = await _certificadoService.IssueCertificatesAsync(dto, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(result);
    }

    [Authorize(Policy = "AlunoOrAbove")]
    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var (pdfBytes, fileName) = await _certificadoService.DownloadPdfAsync(id, CurrentUserId, CurrentUserRole, ct);
        return File(pdfBytes, "application/pdf", fileName);
    }
}
