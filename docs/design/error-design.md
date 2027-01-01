# エラー設計（Phase 1）

## 目的

API のエラーレスポンスの形と、エラーコードの一覧をまとめる。フロントエンドなど API の利用者が、エラーの種類を `code` で判別できるようにする。

この文書は「今どうなっているか」を書く。「なぜこの方針にしたか」は [ADR 0003](../adr/0003-error-representation.md) に書く。エラーコードを追加・変更したら、この文書も更新する。

## レスポンスの形

すべてのエラーを Problem Details（RFC 9457）で返す。`Content-Type` は `application/problem+json`。

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "レビューが見つかりません。",
  "traceId": "bf1435d7d8aeb197d1d0dfa6b817d638",
  "code": "review_not_found"
}
```

| フィールド | 読む人 | 内容 |
| :--- | :--- | :--- |
| `status` | 機械 | HTTP のステータスコード |
| `title` | 人 | ステータスの短い説明。言い回しは変わりうる |
| `detail` | 人 | 業務のエラーのときだけ入る、具体的な説明。言い回しは変わりうる |
| `traceId` | 開発者 | ログの `TraceId` と同じ32桁の値。利用者から traceId を聞けば、そのままログを検索して原因を探せる。ASP.NET Core の既定は W3C の traceparent の形（`00-TraceId-SpanId-フラグ`）なので、`CustomizeProblemDetails` で TraceId だけに上書きしている（理由は [ADR 0004](../adr/0004-logging-design.md)） |
| `code` | 機械 | **変えないことを約束する値。** フロントエンドは `code` を見て表示や動きを決める |
| `errors` | 人・機械 | 入力チェックの400のときだけ入る、項目ごとのエラー |

予期しない例外の500では、例外のメッセージやスタックトレースをレスポンスに含めない（サーバーのログには出す）。

## エラーコード一覧

書式は小文字のスネークケース。

### 仕組みが出すエラー（種類だけ）

原因が「何か」までは分からないので、種類だけを表す。

| `code` | ステータス | 意味 |
| :--- | :--- | :--- |
| `validation_failed` | 400 | 入力チェックに失敗した（`errors` に項目ごとの理由が入る） |
| `unauthorized` | 401 | `[Authorize]` の付いた API で、Access Token が無い・正しくない（署名・発行元・宛先・有効期限・`alg` のどれかが合わない）。どれが合わなかったかは返さない |
| `route_not_found` | 404 | どの URL にも当てはまらない（`/api/reviews/abc` のように、ルートの型に合わない場合も含む） |
| `not_found` | 404 | 業務の理由を付けずに返された404。今の API では使っていない（念のための受け皿） |
| `internal_error` | 500 | 予期しない例外が起きた |

### 業務のエラー（理由ごと）

Service が Result で返す、想定内の失敗。

| `code` | ステータス | 意味 | 返す API |
| :--- | :--- | :--- | :--- |
| `review_not_found` | 404 | レビューが存在しない、またはレビューの処方版がアーカイブ済み（両者は区別しない） | レビューの詳細・更新・削除 |
| `fragrance_version_not_found` | 404 | 処方版が存在しない、またはアーカイブ済み（両者は区別しない） | レビューの一覧・投稿 |
| `brand_not_found` | 404 | ブランドが存在しない | ブランドの詳細 |
| `brand_name_duplicated` | 409 | 同じ名前のブランドがすでにある（大文字小文字と、前後・連続した空白の違いは同じ名前とみなす） | ブランドの登録 |
| `password_breached` | 400 | パスワードが漏えい済みパスワードの一覧（HIBP の Pwned Passwords）に載っている。`detail` で断った理由と選び直すときの案内を伝え、漏えいデータに出てきた回数は伝えない（ADR 0007）。HIBP が応答しないときはこのエラーにせず、照合を飛ばして登録する（fail-open） | ユーザー登録の2つ目（`/api/auth/verify-email`） |
| `invalid_verification_code` | 400 | 確認コードで登録を済ませられなかった。確認前の登録が無い・コードが違う・期限切れ（10分）・試した回数が上限（5回）・同時の確認で先を越された、のどれに当たったかは区別しない（「確認前の登録が無い」を区別すると、登録済みのメールアドレスでは確認前の登録を作らないので、登録済みかどうかが分かってしまうため。ADR 0008） | ユーザー登録の2つ目（`/api/auth/verify-email`）。登録の1つ目（`/api/auth/register`）は、登録済みかどうかにかかわらず業務のエラーを返さず、いつも 202 |
| `invalid_credentials` | 401 | メールアドレスかパスワードが違う。どちらが違ったかは区別せず、応答の時間もそろえる（アカウントの列挙を防ぐため。ADR 0005） | ログイン |
| `invalid_refresh_token` | 401 | Refresh Token が見つからない・使えなくなっている（使用済み・同時の更新で先を越された・ログアウト済み）・期限が切れている。どれに当たったかは区別しない（クライアントがすることは「ログインし直す」で同じため。使い回しを検知したことを攻撃者に知らせないため。ADR 0006）。使用済みのときは、同じ系列の Refresh Token もすべて止める | トークンの更新（`/api/auth/refresh`）。ログアウト（`/api/auth/logout`）は無効なトークンでもエラーにせず 204 を返す |
| `user_not_found` | 404 | トークンは正しいが、`sub` のユーザーが存在しない（トークンの発行後に消えた場合など） | 自分の情報（`/api/users/me`） |

## 失敗の分類

| 分類 | 例 | 表し方 | レスポンス |
| :--- | :--- | :--- | :--- |
| 想定内の失敗（業務ルール） | レビューが無い | Service が `Result.Failure(Error)` を返す | `Error.Type` に応じたステータス、`code` は `Error.Code` |
| 入力の誤り | rating が 1〜5 の範囲外 | データ注釈で検証し、`[ApiController]` が自動で返す | 400、`validation_failed` |
| 想定内の失敗（形は正しいが受け付けない入力） | 漏えい済みのパスワード | Service が外部の一覧と照合し、`Result.Failure(Error)` を返す。形の誤りのデータ注釈より後に確かめる | 400、`code` は `Error.Code` |
| 想定内の失敗（DB の一意制約） | 表記ゆれを含めて同じブランド名 | Repository が一意制約違反の例外を捕まえて `false` を返し、Service が `Result.Failure(Error)` を返す | 409、`code` は `Error.Code` |
| 想定外の失敗 | DB に接続できない | 例外 | 500、`internal_error` |

`Error.Type`（失敗の種類）から HTTP のステータスコードへの対応は、Controller 共通の拡張メソッド `ToProblem`（`Controllers/ProblemResultExtensions.cs`）の1か所で決める。Service は HTTP を知らない。

| `ErrorType` | ステータス |
| :--- | :--- |
| `Invalid` | 400 |
| `Unauthorized` | 401 |
| `NotFound` | 404 |
| `Conflict` | 409 |

## code を付ける仕組み

`code` は2か所で付ける。

| 場所 | 付けるコード | 呼ばれるとき |
| :--- | :--- | :--- |
| `Program.cs` の `CustomizeProblemDetails` | 仕組みが出すエラーのコード（ステータスとエンドポイントの有無から決める） | Problem Details が作られる途中。`UseStatusCodePages`、`UseExceptionHandler`、`[ApiController]` の自動の応答、`ProblemDetailsFactory` のすべてで呼ばれる |
| `ProblemResultExtensions.ToProblem`（各 Controller から `this.ToProblem(...)` で呼ぶ） | 業務のエラーのコード（`Error.Code`） | Service が失敗の Result を返したとき |

**順番に注意する。** `CustomizeProblemDetails` は Problem Details を作る途中で呼ばれるので、業務のエラーでも先に種類だけのコード（404なら `not_found`）が付く。`ToProblem` は、作った後でインデクサー（`Extensions["code"] = ...`）で上書きする。

`ControllerBase.Problem()` の `extensions` 引数は使わない。作った後で `Add` するため、`code` がすでにあると例外（`An item with the same key has already been added`）になる。

## テスト

統合テスト（`backend/PerfumeReview.Api.IntegrationTests`）で、ステータスコード・`Content-Type`・`code` を確かめる。

| テスト | 確かめること |
| :--- | :--- |
| `ErrorResponseTests` | 400（`validation_failed`）、500（`internal_error`、例外のメッセージが漏れない） |
| `ReviewsApiTests` | 404（`route_not_found`、`review_not_found`、`fragrance_version_not_found`） |
| `BrandsApiTests` | 201（Location から取得できる）、400（`validation_failed`）、404（`brand_not_found`）、409（`brand_name_duplicated`。表記ゆれ4通りと、同時に2件登録した場合） |
| `RegisterApiTests` | 202（本文なし。未登録なら確認コードのメール、登録済みなら「すでに登録されています」のメールを送り、応答は同じ。大文字小文字の違い3通りも登録済みとみなす。登録し直すと1行のまま上書きされ、同時に登録しても1行。コードは鍵付きの HMAC で保存される）、400（`validation_failed`。メールアドレスの形。メールは送らない） |
| `VerifyEmailApiTests` | 201（Access Token と Refresh Token。そのトークンで本人の情報を取れ、決めたパスワードでログインでき、パスワードはハッシュで保存される。確認前の登録は消える。4回間違えても5回目に正しければ登録できる）、400（`invalid_verification_code`。コード違い・5回間違えたあと・同時に20件間違えても5回まで・登録し直す前の古いコード・期限切れ・使用済み・別のアドレスのコード・同じコードで同時に5件確認しても201は1件。登録を始めていない・登録済みのアドレスでも、コード違いと同じ応答）、400（`validation_failed`。パスワードの長さ（試した回数は減らない）、コードの形（全角数字を含む）、表示名） |
| `BreachedPasswordApiTests` | 登録の2つ目で照合する。400（`password_breached`。`detail` があり、ユーザーは保存されない。断られたあと同じコードで別のパスワードを選べば登録できる）、201（漏えい済みでなければ照合したうえで登録できる。HIBP が応答しないときも登録できる）、400（`validation_failed`。長さが足りないパスワードは照合しない）、登録の1つ目では照合しない |
| `LoginApiTests` | 200（Access Token の `alg` と6つのクレーム、メールアドレスを含めない。大文字小文字が違ってもログインできる）、400（`validation_failed`。空の項目）、401（`invalid_credentials`。パスワード違いと未登録のメールアドレスで同じ応答） |
| `RefreshApiTests` | 200（新しい Access Token と Refresh Token。古い行に `revoked_at`、新しい行は系列のIDと系列の上限を引き継ぐ。続けて更新できる。系列の上限が近いときは期限をそろえる）、400（`validation_failed`。空の Refresh Token）、401（`invalid_refresh_token`。使用済み・期限切れ・発行していないトークン、同じトークンでの同時の更新は1回だけ成功）、使い回しの検知（使用済みのトークンが届くと同じ系列のまだ使えるトークンも止まる。期限切れでも止める。別の系列は止めない。すでに使えなくなっていた行の `revoked_at` は書き換えない。同時の更新で200になったトークンも止まる） |
| `LogoutApiTests` | 204（その系列で更新できなくなる。使用済みのトークンでも系列を止める。別の系列は止めない。2回目のログアウト・発行していないトークンでも204。Access Token は有効期限まで使える）、400（`validation_failed`。空の Refresh Token） |
| `UsersMeApiTests` | 200（ログインで受け取ったトークン）、401（`unauthorized`。トークン無し・改ざん・別の鍵・発行元違い・宛先違い・期限切れ・署名なし）、404（`user_not_found`） |

500 のテストでは、`ConfigureTestServices` で `IReviewRepository` を必ず例外を投げる偽物に差し替える。漏えい済みパスワードの照合とメールの送信は、すべてのテストクラスで `CustomWebApplicationFactory` が偽物（`FakeBreachedPasswordChecker`・`FakeEmailSender`）に差し替え、本物の HIBP と SMTP は使わない。登録を済ませるテストは、`FakeEmailSender` が記録したメールから確認コードを取り出す。

## 未決事項

- 405・415 など、上の一覧にないステータスには `code` を付けていない。付けるかどうか
- `detail` の言語（今は日本語）。多言語対応するかどうか
- 入力チェックの400で、項目ごとのエラー（`errors`）にもコードを付けるかどうか
