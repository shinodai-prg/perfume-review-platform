using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// Refresh Token の読み書きの約束。Service はこのインターフェースだけに依存する
public interface IRefreshTokenRepository
{
    // Refresh Token を追加する（ログインで新しい系列を始めるとき）
    public Task AddAsync(RefreshToken token);

    // トークンのハッシュで1件取得する。見つからなければ null
    public Task<RefreshToken?> FindByHashAsync(byte[] tokenHash);

    // used を使えなくして（revoked_at = revokedAt）、next を追加する。2つは1つのトランザクションで行う。
    // used がすでに使えなくなっていたら（同時に同じトークンで更新された、など）何もせず false を返す
    public Task<bool> RotateAsync(RefreshToken used, RefreshToken next, DateTime revokedAt);

    // 系列（familyId）のうち、まだ使える Refresh Token をすべて使えなくする（revoked_at = revokedAt）。
    // 使い回しを検知したときと、ログアウトのときに使う。すでに使えなくなっている行は書き換えない
    public Task RevokeFamilyAsync(Guid familyId, DateTime revokedAt);
}
