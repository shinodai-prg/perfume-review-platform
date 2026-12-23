using PerfumeReview.Api.Common;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.Services;

// ブランドの業務ルールを扱う。DB には IBrandRepository を通してだけアクセスする。
// 想定内の失敗（見つからないなど）は Result で返し、HTTP でどう表すかは Controller に任せる
public class BrandService
{
    private readonly IBrandRepository _repository;

    public BrandService(IBrandRepository repository) => _repository = repository;

    // ブランドの詳細。ブランドが存在しなければ BrandNotFound
    public async Task<Result<BrandResponse>> FindByIdAsync(long id)
    {
        var brand = await _repository.FindByIdAsync(id);

        // ブランドが存在しなければ失敗を返す
        if (brand == null)
        {
            return Result<BrandResponse>.Failure(BrandErrors.BrandNotFound);
        }

        return Result<BrandResponse>.Success(ToResponse(brand));
    }

    // ブランドを登録する。同じ名前のブランドがすでにあれば BrandNameDuplicated。
    // 名前は比較用に変換せず、入力されたまま保存する（表記ゆれの判定は DB の一意インデックスが行う）
    public async Task<Result<BrandResponse>> CreateAsync(CreateBrandRequest request)
    {
        // 受け取った内容から、保存するエンティティを作る（ID は設定しない）
        var brand = new Brand { Name = request.Name };

        // 同じ名前があれば追加されない
        if (!await _repository.AddIfNameNotDuplicatedAsync(brand))
        {
            return Result<BrandResponse>.Failure(BrandErrors.BrandNameDuplicated);
        }

        // 追加後の brand には、DB が振った ID が入っている
        return Result<BrandResponse>.Success(ToResponse(brand));
    }

    // エンティティを DTO に変換する
    private static BrandResponse ToResponse(Brand brand)
        => new BrandResponse(brand.Id, brand.Name);
}
