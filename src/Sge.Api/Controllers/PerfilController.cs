using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Authorize(Policy = "AlunoOrAbove")]
[Route("api/perfil")]
public sealed class PerfilController : ApiControllerBase
{
    private readonly PerfilService _perfilService;

    public PerfilController(PerfilService perfilService) => _perfilService = perfilService;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<UserDto>>> GetMyProfile(CancellationToken ct)
    {
        var profile = await _perfilService.GetMyProfileAsync(CurrentUserId, ct);
        return OkEnvelope(profile);
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<UserDto>>> UpdateMyProfile(
        [FromBody] UpdateProfileRequestDto dto,
        CancellationToken ct)
    {
        var updated = await _perfilService.UpdateMyProfileAsync(CurrentUserId, dto, ct);
        return OkEnvelope(updated, "Perfil atualizado com sucesso.");
    }

    [HttpPatch("senha")]
    public async Task<ActionResult<ApiResponse<object?>>> ChangePassword(
        [FromBody] ChangePasswordRequestDto dto,
        CancellationToken ct)
    {
        await _perfilService.ChangePasswordAsync(CurrentUserId, dto, ct);
        return OkEnvelope<object?>(null, "Senha atualizada com sucesso.");
    }
}
