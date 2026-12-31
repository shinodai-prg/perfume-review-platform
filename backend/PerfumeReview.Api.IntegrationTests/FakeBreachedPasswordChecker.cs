using System.Collections.Concurrent;
using PerfumeReview.Api.Auth;

namespace PerfumeReview.Api.IntegrationTests;

// 本物の HIBP を呼ばない、テスト用の照合の偽物。
// テストのたびに外部へ通信すると、ネットワークや HIBP の状態でテストの結果が変わってしまうため（ADR0007）。
// どの結果を返すかは、パスワードで決める（同じクラスのテストが1つの偽物を共有するため、状態を切り替えない）
public class FakeBreachedPasswordChecker : IBreachedPasswordChecker
{
    // 漏えい済みとして扱うパスワード（長さのルール15〜128文字を満たす値）
    public const string BreachedPassword = "passwordpassword";

    // HIBP が応答しなかったことにするパスワード
    public const string UnavailablePassword = "hibp-is-not-responding";

    // 照合に渡されたパスワード（照合が呼ばれたかを確かめるため）。テストが並んで動いても壊れないように Concurrent にする
    public ConcurrentBag<string> CheckedPasswords { get; } = new();

    public Task<BreachCheckResult> CheckAsync(string password, CancellationToken cancellationToken = default)
    {
        CheckedPasswords.Add(password);

        var result = password switch
        {
            BreachedPassword => BreachCheckResult.Breached,
            UnavailablePassword => BreachCheckResult.Unavailable,
            _ => BreachCheckResult.NotBreached,
        };
        return Task.FromResult(result);
    }
}
