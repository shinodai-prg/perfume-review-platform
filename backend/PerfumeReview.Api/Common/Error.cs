namespace PerfumeReview.Api.Common;

// 失敗の種類。HTTP のステータスコードへの変換は Controller が行うので、ここでは HTTP を知らない
public enum ErrorType
{
    // 対象が存在しない、または一般利用者には見せられない
    NotFound,

    // 今のデータと矛盾するので受け付けられない（同じ名前がすでにある、など）
    Conflict,

    // 本人であることを確かめられなかった（メールアドレスかパスワードが違う、など）
    Unauthorized,

    // 入力の形は正しいが、業務のルールで受け付けられない（漏えい済みのパスワード、など）。
    // 形の誤り（長さが足りない、など）はデータ注釈で確かめるので、ここには入れない
    Invalid,
}

// 想定内の失敗の理由。
// Code はフロントエンドが読むための変えない値、Message は人が読むための説明
public record Error(string Code, string Message, ErrorType Type);
