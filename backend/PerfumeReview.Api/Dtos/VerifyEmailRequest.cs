using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ユーザー登録の2つ目（確認コードを入力して登録を済ませる）で受け取る内容（ADR0008）。
// パスワードはここで初めて受け取るので、別の人のコードを入力してしまっても、パスワードを決めるのは入力した本人になる
public record VerifyEmailRequest
{
    // 登録の1つ目で送ったメールアドレス。大文字小文字の違いは同じとみなして探す
    [Required]
    public string Email { get; init; } = "";

    // メールで届いた6桁の確認コード。
    // \d は全角数字など ASCII 以外の数字にも当たるので、[0-9] で半角数字だけにする
    [Required]
    [RegularExpression("^[0-9]{6}$")]
    public string Code { get; init; } = "";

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
