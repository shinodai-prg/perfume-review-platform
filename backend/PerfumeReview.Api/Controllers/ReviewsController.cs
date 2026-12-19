using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// レビューの API。HTTP の入出力だけを担当し、業務ルールは ReviewService に任せる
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
        var reviews = await _service.ListByFragranceVersionIdAsync(fragranceVersionId);

        // 処方版が存在しない・アーカイブ済みなら 404
        if (reviews == null)
        {
            return NotFound();
        }

        return Ok(reviews);
    }

    // レビューの詳細
    [HttpGet("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> GetById(long id)
    {
        var review = await _service.FindByIdAsync(id);

        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (review == null)
        {
            return NotFound();
        }

        return Ok(review);
    }

    // レビューの投稿
    [HttpPost("api/fragrance-versions/{fragranceVersionId:long}/reviews")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> Create(long fragranceVersionId, CreateReviewRequest request)
    {
        var review = await _service.CreateAsync(fragranceVersionId, request);

        // 処方版が存在しない・アーカイブ済みなら 404
        if (review == null)
        {
            return NotFound();
        }

        // 201 Created で返す。Location ヘッダーには、詳細（GetById）の URL が入る
        return CreatedAtAction(nameof(GetById), new { id = review.Id }, review);
    }

    // レビューの更新（評価と本文を丸ごと置き換える）
    [HttpPut("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> Update(long id, UpdateReviewRequest request)
    {
        var review = await _service.UpdateAsync(id, request);

        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (review == null)
        {
            return NotFound();
        }

        // 200 OK で、更新後のレビューを返す
        return Ok(review);
    }

    // レビューの削除
    [HttpDelete("api/reviews/{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id)
    {
        // レビューが存在しない、または処方版がアーカイブ済みなら 404
        if (!await _service.DeleteAsync(id))
        {
            return NotFound();
        }

        // 204 No Content で返す。消したものは返さない
        return NoContent();
    }
}
