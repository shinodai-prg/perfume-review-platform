# ADR 0003: エラー表現

> この ADR は AI（Claude Code）が書いたたたき台を、ユーザーが確認して Accepted にしたものです。

- 状態: Accepted
- 日付: 2026-12-20
- 追記: 2026-12-24（後回しにしていた「409 の題材と見つけ方」を、ブランドの登録 API（#46）で決めた）

## コンテキスト

レビュー API（#23）を作った時点で、エラーレスポンスの形がそろっていなかった。

- `[ApiController]` の `NotFound()` と入力チェックの400は Problem Details で返っていた
- `/api/reviews/abc` のように、ルートに合わず Controller まで届かない404は、**本文が空**だった
- 予期しない例外は Problem Details にならなかった（統合テストでは、例外がそのままテストまで飛んできた）
- どのエラーも `status` と `title` しか持たず、フロントエンドが「なぜ」失敗したかを区別できなかった

学習計画では、エラー設計について次の方針を立てていた。

- `IExceptionHandler` で一元化する
- 独自のエラーコードを拡張フィールドで返す
- TraceId を含める
- 想定内の業務ルール違反は Result 型、想定外は例外で表す

Issue #4 で、この方針を実装しながら確かめ、決めたことを記録する。各エラーコードの一覧など「今どうなっているか」は[エラー設計書](../design/error-design.md)に書き、この ADR には「なぜそうしたか」を書く。

## 検討した選択肢

### レスポンスの形

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **Problem Details（RFC 9457）** | 採用 | HTTP API のエラーの標準形式。ASP.NET Core が `AddProblemDetails`、`UseExceptionHandler`、`UseStatusCodePages`、`[ApiController]` で標準対応しており、少ないコードですべての経路をそろえられる |
| 独自の形式 | 却下 | 標準対応の仕組みを使えず、すべての経路で自分で変換する必要がある。利用者にとっても、標準形式の方が扱いやすい |

### エラーコードの細かさ

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| 種類だけ（`not_found`、`validation_failed` など） | 却下 | ステータスコードとほぼ同じ情報になり、足す意味が薄い |
| すべてを理由ごと | 却下 | ルートに合わない404や予期しない例外の500は、「何が」原因かがそもそも分からない |
| **組み合わせ**：仕組みが出すエラーは種類だけ、業務のエラーは理由ごと | 採用 | 分かることは細かく、分からないことは無理に分けない |

### コードを付ける場所

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **`CustomizeProblemDetails` と、Controller の `ToProblem` の2か所** | 採用 | `CustomizeProblemDetails` は、Problem Details を作る4つの経路（`UseStatusCodePages`、`UseExceptionHandler`、`[ApiController]` の自動の応答、`ProblemDetailsFactory`）のすべてで呼ばれることを確認した。仕組みが出すエラーのコードは、ここ1か所で付けられる。業務のエラーのコードは、Service の Result を変換する `ToProblem` で付ける |
| `IExceptionHandler` も使う | 却下（今は） | `IExceptionHandler` は、例外の**型ごとに**返すステータスを決めるための仕組み。今の API の例外は「予期しない例外」の1種類だけで、500 に `internal_error` を付ける処理が `CustomizeProblemDetails` と2か所に書かれることになる。**学習計画からの変更** |

### 想定内の失敗の表し方

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| `null` / `bool`（変更前） | 却下 | 失敗したことは伝えられるが、理由を伝えられない。Controller は理由を知らないまま404を返すしかない |
| 例外 | 却下 | 想定内の失敗（レビューが無い）を例外にすると、想定外の失敗と区別しにくくなる。メソッドの戻り値の型から、失敗しうることが読み取れない |
| **Result 型** | 採用 | 戻り値の型で「失敗しうる」ことが分かり、失敗の理由（`Error`）を Controller まで運べる。想定外の失敗は、これまでどおり例外で表す |

### Result 型の作り方

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **自作** | 採用 | 30行ほどで、中身をすべて読んで説明できる |
| ライブラリ（`ErrorOr`、`FluentResults` など） | 却下 | 機能は多いが、中身が見えず、覚えることが増える。必要な機能は「成功なら値、失敗なら理由」だけ |

### HTTP のステータスコードを決める場所

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **`Error` は失敗の種類（`ErrorType`）を持ち、Controller が変換する** | 採用 | 責務を分離する。Service は「レビューが無い」という業務の事実だけを返し、HTTP でどう表すかは Controller が決める。クリーンアーキテクチャへの移行（学習計画の M5〜6）で、業務の層が HTTP を知らない形のまま持っていける |
| `Error` がステータスコードを直接持つ | 却下 | 書く量は少ないが、Service が HTTP に依存する |

### 409 Conflict

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| 業務ルールを足す（同じ投稿者は同じ処方版に1件だけ） | 却下 | 投稿者名は認証までの仮の値で、ルールとして不自然。Phase 2 で作り直しになる |
| 楽観的同時実行制御（`xmin` で版を比べ、古ければ409） | 却下（今は） | API の形が変わる（版をレスポンスに含め、更新で送り返す）。409 を作るために仕様を足すことになる |
| **後回し** | 採用 | 自然な題材が将来ある。ブランドの登録 API を作るとき、表記ゆれの重複を防ぐ式インデックスに当たれば409になる。無理に作った題材より、本物の題材で実装する方が学びになる |

### 409 の見つけ方（2026-12-24 追記）

ブランドの登録 API で、表記ゆれを含めて同じ名前を登録すると、DB の一意インデックス `ux_brands_name_normalized` に当たる。何もしないと、EF Core の `DbUpdateException`（中身は Npgsql の `PostgresException`、`SqlState` は一意制約違反の `23505`）が捕まえられずに500になることを確認した。

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| Service で先に SELECT して調べる | 却下 | 2つのリクエストが同時に来ると、両方が「まだ無い」と判断して追加に進み、片方は結局500になる。比較のルール（小文字化・空白の詰め）を、インデックスとは別にもう1回書くことになる |
| **Repository で一意制約違反の例外を捕まえる** | 採用 | 安心で業務のエラーも返せるので（ユーザーの判断）。同時に来ても DB が必ず止める。比較のルールは DB のインデックスの1か所だけ。EF Core と Npgsql の例外を知るのは Repository だけで済み、業務のエラーは Service の Result で返せる |
| `IExceptionHandler` で例外を捕まえて409にする | 却下 | 1か所に書けばどのテーブルの重複も409にできるが、`brand_name_duplicated` のような業務の理由ごとのコードを付けるには、例外処理が「どのインデックスが、どの業務エラーか」を知る必要がある。「業務のエラーは Service の Result で返す」という決定とも外れる |

### Repository から Service への伝え方（2026-12-24 追記）

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **`bool` を返す（`AddIfNameNotDuplicatedAsync`）** | 採用 | 他と同じ形にしたいため（ユーザーの判断）。レビューの `AddIfFragranceVersionVisibleAsync` と同じ形で読める。失敗の理由は「重複」の1つだけなので `bool` で足りる |
| 自作の例外に包み直して投げる | 却下 | 「想定内の失敗は例外ではなく Result で表す」という決定と合わない |
| Repository も Result を返す | 却下 | Repository が業務のエラー（`BrandErrors`）を知ることになり、層の役割が混ざる |

## 決定内容

- すべてのエラーを **Problem Details** で返す。`Program.cs` で `AddProblemDetails`、`UseExceptionHandler`、`UseStatusCodePages` を設定し、2つのミドルウェアはパイプラインの先頭に置く（自分より後ろで起きたことしか扱えないため）
- 拡張フィールド **`code`** に、機械が読むためのエラーコードを入れる。書式は小文字のスネークケース
  - 仕組みが出すエラー（`validation_failed`、`route_not_found`、`not_found`、`internal_error`）は `CustomizeProblemDetails` で付ける
  - 業務のエラー（`review_not_found` など）は、Controller の `ToProblem` で付ける
- **`traceId`** を含める（ASP.NET Core の既定の動き）。予期しない例外の詳細はレスポンスに含めず、サーバーのログに出す。両者を `traceId` で結びつける
- **想定内の失敗は Result 型、想定外の失敗は例外**で表す。Result 型は自作する
- `Error` は `ErrorType` を持ち、`ErrorType` から HTTP のステータスコードへの対応は Controller の `ToProblem` の1か所で決める
- `IExceptionHandler` は**今は使わない**
- 409 は**後回し**にする。方針として、競合は `ErrorType.Conflict` を追加して409に対応させる（2026-12-24 の追記で実装した）
- （2026-12-24 追記）一意制約違反は、**Repository で `DbUpdateException` を捕まえて**見分ける。中身が `PostgresException` で、`SqlState` が `23505`、`ConstraintName` が対象のインデックスのときだけ `false` を返し、Service が `ErrorType.Conflict` の `Error`（`brand_name_duplicated`）を返す。条件に合わない例外は捕まえない（500のまま）。`IExceptionHandler` は引き続き使わない

## 根拠とトレードオフ

- **`code` を付ける順番**：`CustomizeProblemDetails` は Problem Details を作る**途中で**呼ばれるので、業務のエラーでも先に種類だけのコード（404なら `not_found`）が付く。`ToProblem` は作った後にインデクサーで上書きする。`ControllerBase.Problem()` の `extensions` 引数は、作った後で `Add` するため、同じキーの例外になることを確認した。そのため使わない
- **2か所で付ける**ので、どちらで付くかを知らないと読みにくい。エラー設計書に役割分担と順番を書いて補う
- **Result 型の記述量**：`Result<List<ReviewResponse>>.Failure(...)` のように型名が長くなる。暗黙の型変換を足せば短くできるが、中身を説明しやすいことを優先して、今は足さない
- **アーカイブ済みと存在しないを同じコードにする**（`review_not_found` など）。「見えないものは無いものとして扱う」という404の方針を、コードでも変えないため
- **（追記）インデックス名に依存する**：`catch` の条件はインデックス名（`ux_brands_name_normalized`）で見分けるので、migration でインデックス名を変えると、409ではなく500に戻る。統合テスト（表記ゆれの重複で409）が落ちるので気づける
- **（追記）想定内の重複でも Error のログが出る**：EF Core は、例外を投げる前に `CommandError`（20102）と `SaveChangesFailed`（10000）を Error で書く。Repository で捕まえてもログは残る。Error のログを通知に使うと誤報になるので、ログ設計の未決事項（ログレベルの使い分け）で見直す。例外を起こさない `INSERT ... ON CONFLICT DO NOTHING`、先に SELECT して調べる方法との組み合わせも、その時の候補にする
- **（追記）失敗した追加は AppDbContext から外す**：`SaveChangesAsync` が失敗しても、追加しようとした `Brand` は「追加する予定」のまま残る。同じリクエストで後から `SaveChangesAsync` を呼んだときに、もう一度追加しようとしないように `Detached` にする
- **テスト**：統合テストで、ステータスコード・`Content-Type`・`code` を確かめる。予期しない例外は、`ConfigureTestServices` で `IReviewRepository` を例外を投げる偽物に差し替えて起こす（本物の経路を通り、本番のコードを変えずに済む）

## 影響

- Issue #4 の完了条件「400/404/409/500 がテストで確認されている」から、409 を外す（409 は題材ができたときに追加する）
- 例外の型ごとに返すステータスを変えたくなったら（楽観的同時実行制御の `DbUpdateConcurrencyException` を409にする、DB のタイムアウトを503にする、など）、`IExceptionHandler` を入れる。この ADR を見直す
- ブランドの登録 API を作るときに、409（`ErrorType.Conflict`）を実装する（2026-12-24 の追記で実装した。#46）
- （追記）ほかの表記ゆれの一意インデックス（旧名称、香水名、`Other` の濃度名、処方版の補足）の登録 API を作るときは、同じ形（Repository で捕まえて `bool`、Service で `Conflict`）が使える。理由が2つ以上に増えたら、`bool` から enum などに変えることを検討する
- 新しい業務のエラーを足すときは、`Error` を定義し、エラー設計書の一覧を更新する
- `traceId` とログの結びつけ方の詳細は、ログ設計（ADR 0004）で決める
