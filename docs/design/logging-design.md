# ログ設計（Phase 1）

## 目的

ログの出し方と、ログに記録してよい情報をまとめる。障害が起きたときに、利用者から聞いた `traceId` で、そのリクエストのログをたどれるようにする。

この文書は「今どうなっているか」を書く。「なぜこの方針にしたか」は [ADR 0004](../adr/0004-logging-design.md) に書く。ログの設定や、記録してよい情報を変えたら、この文書も更新する。

## 出力の形

ログは `ILogger<T>` で書き、**Serilog** がコンソールに JSON で1行ずつ出す。設定は `appsettings.json` の `Serilog` セクションにあり、`Program.cs` の `AddSerilog` で読み込む。.NET 標準の `Logging` セクションは使っていない（書いても効かない）。

```json
{
  "@t": "2026-12-21T15:41:50.2806170Z",
  "@m": "Executed DbCommand (\"18\"ms) [Parameters=[\"@id='?' (DbType = Int64)\"], ...",
  "@i": "0723d8ff",
  "@tr": "dcac1400a53d2f960a1f21583c281d72",
  "@sp": "ce4a8450a1971fdd",
  "elapsed": "18",
  "parameters": "@id='?' (DbType = Int64)",
  "EventId": { "Id": 20101, "Name": "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted" },
  "SourceContext": "Microsoft.EntityFrameworkCore.Database.Command",
  "RequestId": "0HNQVF3MO9EEK:00000001",
  "RequestPath": "/api/reviews/999999",
  "ConnectionId": "0HNQVF3MO9EEK"
}
```

（実際は1行。読みやすくするため改行し、一部を省いている）

形式は Serilog の標準形式 **CLEF**（Compact Log Event Format）で、`RenderedCompactJsonFormatter` で出す。Seq などのログを集める仕組みが、そのまま読める。

| 項目 | 意味 |
| :--- | :--- |
| `@t` | 時刻。ISO 8601 形式の UTC |
| `@m` | 値をはめ込んだ後の文章。文字列の値は `"18"` のように引用符で囲まれる |
| `@l` | レベル。**Information のときは省略**され、Warning 以上だけ出る |
| `@tr` / `@sp` | TraceId / SpanId |
| `@x` | 例外（型、メッセージ、スタックトレース）。例外があるときだけ出る |
| その他 | メッセージのテンプレートの値（`elapsed` など）と、スコープの値（`RequestId` など）が、1段目に独立した項目として並ぶ |

| 設定（`Serilog` セクション） | 値 | 意味 |
| :--- | :--- | :--- |
| `MinimumLevel:Default` | `Information` | Information 以上を出す |
| `MinimumLevel:Override:Microsoft.AspNetCore` | `Warning` | ASP.NET Core 自身のログは Warning 以上だけ |
| `WriteTo` | `Console` + `RenderedCompactJsonFormatter` | 出力先（Sink）はコンソールで、形式は CLEF |

環境ごとに変えたいときは、`appsettings.{環境名}.json` か環境変数で上書きする（例：`Serilog__MinimumLevel__Default=Debug`）。今はすべての環境で同じ設定。出力先（Sink）や、全ログに足す項目（`Serilog__Properties__Application=...`）も、設定だけで増やせる。

## TraceId

- ASP.NET Core は、リクエストごとに Activity を作り、W3C Trace Context の TraceId（32桁の16進数）を付ける
- Serilog はログを出すときの Activity から TraceId を読み、`@tr` に出す。リクエスト中に出たログには、すべて同じ `@tr` が付く
- エラーレスポンスの `traceId` も、同じ32桁の値にしている。ASP.NET Core の既定は W3C の traceparent の形（`00-TraceId-SpanId-フラグ`）なので、`Program.cs` の `CustomizeProblemDetails` で上書きしている

障害を調べるときは、利用者から聞いた `traceId` で、ログの `@tr` をそのまま検索する。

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
// ○ ReviewId が独立した項目として残る
_logger.LogInformation("レビュー {ReviewId} を作成しました", review.Id);

// × ただの文章になり、項目が消える
_logger.LogInformation($"レビュー {review.Id} を作成しました");
```

- 値には、許可リストにあるものだけを渡す

## 未決事項

- ログレベルの使い分けと、リクエストごとのログ（今は `Microsoft.AspNetCore` が `Warning` なので、リクエストの開始と終了のログは出ない）
  - 想定内の DB エラーの扱いも、ここで一緒に決める。ブランド名の重複（409）では、Repository で例外を捕まえても、EF Core が先に Error のログを2行（`CommandError`、`SaveChangesFailed`）書く（ADR 0003 の追記）。候補は、そのままにする、`INSERT ... ON CONFLICT DO NOTHING` で例外を起こさない、先に SELECT して調べる方法と組み合わせる、など
- ログの保存先（今はコンソールだけ。デプロイ先が決まったら、Sink を足すか、コンテナの基盤に集めてもらうかを決める）
- IP アドレスをセキュリティ目的で記録するか（デプロイ先や認証ができたときに決める。記録するなら、目的・保存期間・見られる人を決めてから許可リストに足す。ロードバランサーの後ろでは `ForwardedHeaders` の設定も要る）
- 「記録しない情報がログに出ていない」ことを、テストで確かめるかどうか
