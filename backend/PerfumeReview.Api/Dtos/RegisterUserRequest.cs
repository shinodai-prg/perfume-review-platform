using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ユーザー登録の1つ目（確認コードを送ってもらう）で受け取る内容。
// パスワードと表示名は、コードを入力するとき（VerifyEmailRequest）に受け取る（ADR0008）
public record RegisterUserRequest
{
    // メールアドレス（ログインID）。入力されたまま保存する。
    // [EmailAddress] は「@ が1つあり、先頭と末尾ではない」くらいの緩いチェック。本当に届くかは、確認コードで確かめる
    [Required]
    [EmailAddress]
    public string Email { get; init; } = "";
}
