using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// ユーザーの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IUserRepository
{
    // 同じメールアドレスのユーザーがいなければ、ユーザーを追加する。追加できたら true（user に DB が振ったIDが入る）
    // 同じかどうかは DB の一意インデックス（lower(email)）が判定するので、同時に登録されても重複は入らない
    public Task<bool> AddIfEmailNotDuplicatedAsync(User user);
}
