using System.Diagnostics.CodeAnalysis;

namespace PerfumeReview.Api.Common;

// 処理の結果。成功か、想定内の失敗（Error）かのどちらかを表す。
// 想定外の失敗（DB が落ちたなど）は、Result ではなく例外で表す
public class Result
{
    protected Result(Error? error) => Error = error;

    // 失敗の理由。成功なら null
    public Error? Error { get; }

    // 成功したか。false なら Error は null ではない（コンパイラーにそう伝える）
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error == null;

    // 値を返さない処理（削除など）の成功・失敗を作る
    public static Result Success() => new(null);
    public static Result Failure(Error error) => new(error);
}

// 値を返す処理の結果。成功なら Value を持つ
public class Result<T> : Result
{
    private Result(T? value, Error? error) : base(error) => Value = value;

    // 成功したときの値。失敗なら default（参照型なら null）
    public T? Value { get; }

    public static Result<T> Success(T value) => new(value, null);

    // 親クラスの Failure と同じ名前なので、new で「こちらを使う」と明示する
    public static new Result<T> Failure(Error error) => new(default, error);
}
