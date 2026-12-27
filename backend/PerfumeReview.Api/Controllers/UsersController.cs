using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// ユーザーの API。HTTP の入出力だけを担当し、業務ルールは UserService に任せる
[ApiController]
public class UsersController : ControllerBase
{
    private readonly UserService _service;

    public UsersController(UserService service) => _service = service;

    // ログインしている本人の情報。
    // [Authorize] が付いているので、正しい Access Token が無ければ、ここに来る前に 401 になる
    [Authorize]
    [HttpGet("api/users/me")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> GetMe()
    {
        // 検証済みのトークンの sub（ユーザーID）を読む。
        // ここでの User は、ログインしている人を表す ClaimsPrincipal（ControllerBase のプロパティ）で、Domain の User ではない
        var sub = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

        // 自分が発行したトークンなら sub は必ずあるが、念のため、読めなければ本人と確かめられないものとして扱う
        if (!long.TryParse(sub, out var userId))
        {
            return Unauthorized();
        }

        var result = await _service.FindByIdAsync(userId);

        // トークンは正しいが、ユーザーが存在しなければ 404
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        return Ok(result.Value);
    }
}
