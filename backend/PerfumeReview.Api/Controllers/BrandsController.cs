using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Services;

namespace PerfumeReview.Api.Controllers;

// ブランドの API。HTTP の入出力だけを担当し、業務ルールは BrandService に任せる
[ApiController]
public class BrandsController : ControllerBase
{
    private readonly BrandService _service;

    public BrandsController(BrandService service) => _service = service;

    // ブランドの詳細（登録の Location ヘッダーが指す先）
    [HttpGet("api/brands/{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BrandResponse>> GetById(long id)
    {
        var result = await _service.FindByIdAsync(id);

        // ブランドが存在しなければ 404
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        return Ok(result.Value);
    }

    // ブランドの登録
    [HttpPost("api/brands")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BrandResponse>> Create(CreateBrandRequest request)
    {
        var result = await _service.CreateAsync(request);

        // 同じ名前（表記ゆれを含む）のブランドがすでにあれば 409
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        // 201 Created で返す。Location ヘッダーには、詳細（GetById）の URL が入る
        var brand = result.Value!;
        return CreatedAtAction(nameof(GetById), new { id = brand.Id }, brand);
    }
}
