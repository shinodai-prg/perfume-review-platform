using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ユーザー登録で受け取る内容。IDはサーバーが決めるので受け取らない
public record RegisterUserRequest
{
    // メールアドレス（ログインID）。入力されたまま保存する。
    // [EmailAddress] は「@ が1つあり、先頭と末尾ではない」くらいの緩いチェック。本当に届くかは、メールの確認（別の Issue）で確かめる
    [Required]
    [EmailAddress]
    public string Email { get; init; } = "";

    // パスワード（平文）。ハッシュ化して保存し、平文はどこにも保存しない。
    // 長さは15〜128文字（ADR0005）。パスワードだけでログインするときの NIST の基準（15文字以上）を満たし、
    // 極端に長い値でハッシュ化の負荷をかけられないように上限を置く。記号や数字を必須にするルールは付けない。
    // [MinLength] / [MaxLength] は UTF-16 の単位で数えるので、絵文字などは2文字と数える
    [Required]
    [MinLength(15)]
    [MaxLength(128)]
    public string Password { get; init; } = "";

    // レビューに表示する名前。[Required] は空文字と空白だけの文字列も弾く
    [Required]
    public string DisplayName { get; init; } = "";
}
