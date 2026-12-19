using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Common;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// レビューの API。HTTP の入出力だけを担当し、業務ルールは ReviewService に任せる。
// Service の Result を、成功なら 200 などに、失敗なら Problem Details に変換する
[ApiController]
public class ReviewsController : ControllerBase
{
    private readonly ReviewService _service;

    public ReviewsController(ReviewService service) => _service = service;

    // 処方版のレビュー一覧
    [HttpGet("api/fragrance-versions/{fragranceVersionId:long}/reviews")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<ReviewResponse>>> ListByFragranceVersion(long fragranceVersionId)
    {
        var result = await _service.ListByFragranceVersionIdAsync(fragranceVersionId);

        // 処方版が存在しない・アーカイブ済みなら 404
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error);
        }

        return Ok(result.Value);
    }

    // レビューの詳細
    [HttpGet("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> GetById(long id)
    {
        var result = await _service.FindByIdAsync(id);

        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error);
        }

        return Ok(result.Value);
    }

    // レビューの投稿
    [HttpPost("api/fragrance-versions/{fragranceVersionId:long}/reviews")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> Create(long fragranceVersionId, CreateReviewRequest request)
    {
        var result = await _service.CreateAsync(fragranceVersionId, request);

        // 処方版が存在しない・アーカイブ済みなら 404
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error);
        }

        // 201 Created で返す。Location ヘッダーには、詳細（GetById）の URL が入る。
        // 成功なので Value は null ではない（! でコンパイラーに伝える）
        var review = result.Value!;
        return CreatedAtAction(nameof(GetById), new { id = review.Id }, review);
    }

    // レビューの更新（評価と本文を丸ごと置き換える）
    [HttpPut("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> Update(long id, UpdateReviewRequest request)
    {
        var result = await _service.UpdateAsync(id, request);

        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error);
        }

        // 200 OK で、更新後のレビューを返す
        return Ok(result.Value);
    }

    // レビューの削除
    [HttpDelete("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id)
    {
        var result = await _service.DeleteAsync(id);

        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error);
        }

        // 204 No Content で返す。消したものは返さない
        return NoContent();
    }

    // 想定内の失敗を、Problem Details のレスポンスに変換する。
    // 失敗の種類 → HTTP のステータスコードの対応は、ここ1か所で決める
    private ObjectResult ToProblem(Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            // 種類を増やしたのに対応を書き忘れたら、想定外の失敗として例外にする（500になる）
            _ => throw new ArgumentOutOfRangeException(nameof(error), error.Type, "HTTP のステータスコードへの対応がない ErrorType です。"),
        };

        // detail には人が読むための説明を入れる。
        // 作る途中で CustomizeProblemDetails が呼ばれ、種類だけのコードが先に付く
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, statusCode: statusCode, detail: error.Message);

        // 業務の理由ごとのコードで上書きする。
        // Problem() の extensions 引数は後から Add するので、同じキーがあると例外になる
        problem.Extensions["code"] = error.Code;

        return new ObjectResult(problem) { StatusCode = statusCode };
    }
}
