# ログ設計（Phase 1）

## 目的

ログの出し方と、ログに記録してよい情報をまとめる。障害が起きたときに、利用者から聞いた `traceId` で、そのリクエストのログをたどれるようにする。

この文書は「今どうなっているか」を書く。「なぜこの方針にしたか」は [ADR 0004](../adr/0004-logging-design.md) に書く。ログの設定や、記録してよい情報を変えたら、この文書も更新する。

## 出力の形

.NET 標準のログ（`ILogger<T>`）を使い、コンソールに JSON で1行ずつ出す。設定は `appsettings.json` の `Logging:Console` にある。

```json
{
  "Timestamp": "2026-12-20T16:25:26.108Z",
  "EventId": 1,
  "LogLevel": "Information",
  "Category": "Microsoft.AspNetCore.Hosting.Diagnostics",
  "Message": "Request starting HTTP/1.1 GET http://localhost:5299/api/reviews/abc - - -",
  "State": { "Method": "GET", "Path": "/api/reviews/abc", "{OriginalFormat}": "Request starting {Protocol} {Method} ..." },
  "Scopes": [
    { "TraceId": "4776f6eba3ee6735bfc3d132c23de970", "SpanId": "3d3d064fa7cd33fb", "ParentId": "0000000000000000" },
    { "ConnectionId": "0HNQUMNDB03OB" },
    { "RequestId": "0HNQUMNDB03OB:00000001", "RequestPath": "/api/reviews/abc" }
  ]
}
```

（実際は1行。読みやすくするため改行し、一部を省いている）

| 設定 | 値 | 意味 |
| :--- | :--- | :--- |
| `FormatterName` | `json` | JSON で出す。メッセージのテンプレートの値（`{address}` など）が `State` に項目として残る |
| `TimestampFormat` | `yyyy-MM-ddTHH:mm:ss.fffZ` | 時刻を ISO 8601 形式で出す |
| `UseUtcTimestamp` | `true` | 時刻は UTC |
| `IncludeScopes` | `true` | リクエストごとのスコープ（TraceId など）を `Scopes` に出す |

環境ごとに変えたいときは、`appsettings.{環境名}.json` か環境変数（例：`Logging__Console__FormatterName=simple`）で上書きする。今はすべての環境で JSON。

## TraceId

- ASP.NET Core は、リクエストごとに Activity を作り、W3C Trace Context の TraceId（32桁の16進数）を付ける
- `IncludeScopes: true` にしているので、リクエスト中に出たログには、すべて `Scopes` に同じ `TraceId` が付く
- エラーレスポンスの `traceId` も、同じ32桁の値にしている。ASP.NET Core の既定は W3C の traceparent の形（`00-TraceId-SpanId-フラグ`）なので、`Program.cs` の `CustomizeProblemDetails` で上書きしている

障害を調べるときは、利用者から聞いた `traceId` で、ログの `TraceId` をそのまま検索する。

## 記録してよい情報（許可リスト）

ログには、**ここに書いたものだけ**を出す。ここに無い項目を出したくなったら、先にこの表に足す。

| 種類 | 例 |
| :--- | :--- |
| 識別子 | レビューの ID、処方版の ID、TraceId |
| リクエストの情報 | HTTP メソッド、パス、ステータスコード |
| 量と時間 | 件数、処理時間 |
| エラーの情報 | エラーコード（`review_not_found` など）、例外の型とスタックトレース |

名前やコメントの中身が必要なときは、ログに出した ID から DB を引いて確かめる。

### 記録しない情報の例

許可リストに無いものは、すべて記録しない。とくに注意するもの：

| 種類 | 今あるもの | 今後増えそうなもの |
| :--- | :--- | :--- |
| 秘密情報 | 接続文字列（とくにパスワード） | 認証トークン、API キー |
| 個人情報 | レビューの `ReviewerName`、`Comment`（自由に書けるので、何が書かれるか分からない） | メールアドレス、IP アドレス |

## うっかり漏らしやすいところ

既定の動きでは、上の情報はログに出ない（2026-12-21 に確認：レビューを投稿しても、名前とコメントはログに出ず、EF Core の SQL ログのパラメーターは `?` に伏せられていた）。守りを自分で外さないように、次のことをしない。

| しないこと | 漏れるもの |
| :--- | :--- |
| EF Core の `EnableSensitiveDataLogging()` を有効にする | SQL のパラメーターの値（名前やコメント） |
| HTTP Logging で、リクエストの本文やヘッダーを記録する | 本文の個人情報、`Authorization` ヘッダーのトークン |
| ログにエンティティや DTO を丸ごと渡す（例：`{@Review}`） | 名前やコメントを含む全項目 |
| 例外のメッセージに、利用者の入力をそのまま入れる | 入力された値 |

## ログを書くときのルール

- `ILogger<T>` をコンストラクターで受け取って使う
- メッセージはテンプレートで書く。文字列補間（`$"..."`）は使わない。補間すると値が項目として残らない

```csharp
// ○ ReviewId が State に項目として残る
_logger.LogInformation("レビュー {ReviewId} を作成しました", review.Id);

// × ただの文章になり、項目が消える
_logger.LogInformation($"レビュー {review.Id} を作成しました");
```

- 値には、許可リストにあるものだけを渡す

## 未決事項

- Serilog を試す（標準のログの次に試すと決めている。同じ Issue でやるか、別の Issue にするかは未定）
- ログレベルの使い分けと、リクエストごとのログ（今は `Microsoft.AspNetCore` が `Warning` なので、リクエストの開始と終了のログは出ない）
- ログの保存先（今はコンソールだけ）
- IP アドレスをセキュリティ目的で記録するか（デプロイ先や認証ができたときに決める。記録するなら、目的・保存期間・見られる人を決めてから許可リストに足す。ロードバランサーの後ろでは `ForwardedHeaders` の設定も要る）
- 「記録しない情報がログに出ていない」ことを、テストで確かめるかどうか
