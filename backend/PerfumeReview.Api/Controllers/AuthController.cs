using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// 登録（コードの送信と確認）・ログイン・トークンの更新・ログアウトの API。HTTP の入出力だけを担当し、業務ルールは UserService に任せる
[ApiController]
public class AuthController : ControllerBase
{
    private readonly UserService _service;

    public AuthController(UserService service) => _service = service;

    // ユーザー登録の1つ目。メールアドレスに確認コードを送る（ADR0008）。
    // 未登録でも登録済みでも、いつも 202 Accepted・本文なしで返す（登録済みかどうかを応答から分からなくするため）。
    // 登録済みのときは、コードの代わりに「すでに登録されています」のメールが届く
    [HttpPost("api/auth/register")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(RegisterUserRequest request)
    {
        await _service.RegisterAsync(request);

        // 受け付けたが、まだ登録は済んでいない（コードの入力が残っている）ので 202
        return Accepted();
    }

    // ユーザー登録の2つ目。確認コードとパスワード・表示名を受け取り、登録を済ませる（ADR0008）。
    // 成功したら、そのままログイン状態にするため、Access Token と Refresh Token を返す
    [HttpPost("api/auth/verify-email")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TokenResponse>> VerifyEmail(VerifyEmailRequest request)
    {
        var result = await _service.VerifyEmailAsync(request);

        // コードが正しくない・使えない、または漏えい済みのパスワードなら 400
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        // users に行を作ったので 201 Created。ほかの人の情報を返す取得 API は作らないので、Location ヘッダーは付けない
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
