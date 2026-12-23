using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ブランドの登録で受け取る内容。ID はサーバーが決めるので受け取らない
public record CreateBrandRequest
{
    // ブランド名。表示用に、入力されたままの形で保存する。
    // [Required] は空文字と空白だけの文字列も弾く
    [Required]
    public string Name { get; init; } = "";
}
