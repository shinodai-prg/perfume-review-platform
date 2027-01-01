using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// ユーザーの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IUserRepository
{
    // ユーザーの追加は、確認前の登録を消すのと1つのトランザクションで行うので、IPendingRegistrationRepository.CompleteAsync にある

    // ID でユーザーを1件取得する。見つからなければ null
    public Task<User?> FindByIdAsync(long id);

    // メールアドレスでユーザーを1件取得する。大文字小文字の違いは同じとみなす。見つからなければ null
    public Task<User?> FindByEmailAsync(string email);

    // パスワードのハッシュを新しい値に置き換えて保存する（ハッシュの方式や回数を変えたあとの作り直し）
    public Task UpdatePasswordHashAsync(User user, string passwordHash);
}
