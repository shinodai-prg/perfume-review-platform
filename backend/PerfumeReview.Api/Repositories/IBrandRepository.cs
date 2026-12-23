using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// ブランドの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IBrandRepository
{
    // ID でブランドを1件取得する。見つからなければ null
    public Task<Brand?> FindByIdAsync(long id);

    // ブランドを追加する。追加後の brand には、DB が振った ID が入る
    public Task AddAsync(Brand brand);
}
