using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// ユーザーの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IUserRepository
{
    // 同じメールアドレスのユーザーがいなければ、ユーザーを追加する。追加できたら true（user に DB が振ったIDが入る）
    // 同じかどうかは DB の一意インデックス（lower(email)）が判定するので、同時に登録されても重複は入らない
    public Task<bool> AddIfEmailNotDuplicatedAsync(User user);

    // ID でユーザーを1件取得する。見つからなければ null
    public Task<User?> FindByIdAsync(long id);

    // メールアドレスでユーザーを1件取得する。大文字小文字の違いは同じとみなす。見つからなければ null
    public Task<User?> FindByEmailAsync(string email);

    // パスワードのハッシュを新しい値に置き換えて保存する（ハッシュの方式や回数を変えたあとの作り直し）
    public Task UpdatePasswordHashAsync(User user, string passwordHash);
}
