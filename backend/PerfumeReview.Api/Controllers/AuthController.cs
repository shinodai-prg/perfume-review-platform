using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// 登録・ログイン・トークンの更新・ログアウトの API。HTTP の入出力だけを担当し、業務ルールは UserService に任せる
[ApiController]
public class AuthController : ControllerBase
{
    private readonly UserService _service;

    public AuthController(UserService service) => _service = service;

    // ユーザー登録
    [HttpPost("api/auth/register")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Register(RegisterUserRequest request)
    {
        var result = await _service.RegisterAsync(request);

        // 同じメールアドレス（大文字小文字の違いを含む）のユーザーがすでにいれば409
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        // 201 Created で返す。ほかの人の情報（メールアドレス）を返す取得 API は作らないので、Location ヘッダーは付けない
        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    // ログイン。成功したら Access Token と Refresh Token を返す
    [HttpPost("api/auth/login")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request)
    {
        var result = await _service.LoginAsync(request);

        // メールアドレスかパスワードが違えば 401（どちらが違ったかは区別しない）
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        return Ok(result.Value);
    }

    // Refresh Token で、新しい Access Token と Refresh Token をもらう（ローテーション。ADR0006）。
    // Access Token の期限が切れてから呼ぶので、[Authorize] は付けない（Refresh Token そのものが本人の証明）
    [HttpPost("api/auth/refresh")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Refresh(RefreshRequest request)
    {
        var result = await _service.RefreshAsync(request);

        // Refresh Token が見つからない・使えなくなっている・期限が切れていれば 401
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        return Ok(result.Value);
    }

    // ログアウト。Refresh Token の系列を止める（ADR0006）。
    // Access Token の期限が切れていてもログアウトできるように、[Authorize] は付けない（Refresh Token そのものが本人の証明）
    [HttpPost("api/auth/logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Logout(LogoutRequest request)
    {
        await _service.LogoutAsync(request);

        // 見つからないトークンや、ログアウト済みのトークンでも 204（RFC7009 2.2 と同じ考え方）
        return NoContent();
    }
}
