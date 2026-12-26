namespace PerfumeReview.Api.Domain;

public class User : IHasTimestamps
{
    // ユーザーID
    public long Id { get; set; }

    // メールアドレス（ログインID）。入力されたまま保存し、大文字小文字の違いは DB の一意インデックスが同じとみなす
    public string Email { get; set; } = null!;

    // PasswordHasher<T> が返したハッシュの文字列。方式の印・繰り返しの回数・ソルト・ハッシュが1つに入っている
    public string PasswordHash { get; set; } = null!;

    // レビューに表示する名前。ほかのユーザーと同じでもよい
    public string DisplayName { get; set; } = null!;

    // 作成日時
    public DateTime CreatedAt { get; set; }

    // 更新日時
    public DateTime UpdatedAt { get; set; }
}
