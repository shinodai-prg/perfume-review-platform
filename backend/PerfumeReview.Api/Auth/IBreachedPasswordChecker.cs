namespace PerfumeReview.Api.Auth;

// 漏えい済みパスワードの一覧と照合した結果（ADR0007）
public enum BreachCheckResult
{
    // 一覧に載っていない
    NotBreached,

    // 一覧に載っている（漏えいデータに1回以上出てきた）
    Breached,

    // 照合先が応答しない・エラーを返したので、確かめられなかった。
    // どう扱うか（fail-open）は呼び出す側（UserService）が決める
    Unavailable,
}

// パスワードを漏えい済みパスワードの一覧と照合する。
// Service はこのインターフェースだけを知っているので、テストでは本物の HIBP を呼ばない偽物に差し替える
public interface IBreachedPasswordChecker
{
    Task<BreachCheckResult> CheckAsync(string password, CancellationToken cancellationToken = default);
}
