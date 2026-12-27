using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ログインで受け取る内容。
// パスワードの長さのルール（15〜128文字）は登録のときだけ確かめる。ログインで確かめると、
// 400 と 401 の違いから「ルールに合っているか」が分かってしまい、ルールを変えたあとに古いパスワードの人がログインできなくなるため
public record LoginRequest
{
    // メールアドレス。大文字小文字の違いは同じとみなして探す
    [Required]
    public string Email { get; init; } = "";

    // パスワード（平文）
    [Required]
    public string Password { get; init; } = "";
}
