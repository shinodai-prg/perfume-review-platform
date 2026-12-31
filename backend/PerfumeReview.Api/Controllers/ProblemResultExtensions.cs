using Microsoft.AspNetCore.Mvc;
using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Controllers;

// 想定内の失敗（Error）を Problem Details のレスポンスに変換する、Controller 共通の拡張メソッド
public static class ProblemResultExtensions
{
    // 失敗の種類 → HTTP のステータスコードの対応は、ここ1か所で決める
    public static ObjectResult ToProblem(this ControllerBase controller, Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Invalid => StatusCodes.Status400BadRequest,
            // 種類を増やしたのに対応を書き忘れたら、想定外の失敗として例外にする（500になる）
            _ => throw new ArgumentOutOfRangeException(nameof(error), error.Type, "HTTP のステータスコードへの対応がない ErrorType です。"),
        };

        // detail には人が読むための説明を入れる。
        // 作る途中で CustomizeProblemDetails が呼ばれ、種類だけのコードが先に付く
        var problem = controller.ProblemDetailsFactory.CreateProblemDetails(
            controller.HttpContext, statusCode: statusCode, detail: error.Message);

        // 業務の理由ごとのコードで上書きする。
        // Problem() の extensions 引数は後から Add するので、同じキーがあると例外になる
        problem.Extensions["code"] = error.Code;

        return new ObjectResult(problem) { StatusCode = statusCode };
    }
}
