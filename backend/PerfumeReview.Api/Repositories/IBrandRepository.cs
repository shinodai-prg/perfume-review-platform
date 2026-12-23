using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// ブランドの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IBrandRepository
{
    // ID でブランドを1件取得する。見つからなければ null
    public Task<Brand?> FindByIdAsync(long id);

    // 同じ名前のブランドが無ければ、ブランドを追加する。追加できたら true（brand に DB が振った ID が入る）
    // 同じ名前かどうかは DB の一意インデックスが判定するので、同時に登録されても重複は入らない
    public Task<bool> AddIfNameNotDuplicatedAsync(Brand brand);
}
