using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// 登録・ログインの API。HTTP の入出力だけを担当し、業務ルールは UserService に任せる。
// ログイン（PR2）も、この Controller に足す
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
}
