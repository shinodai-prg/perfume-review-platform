# perfume-review-platform

香水レビューサイトのバックエンド API ポートフォリオ（モノレポ構成）。

C# / ASP.NET Core を主軸に、設計判断を ADR として記録し、クラウドデプロイ・運用まで通しで実践することを目標としています。

## リポジトリ構成

```
perfume-review-platform/
├── backend/              # ASP.NET Core Web API（主対象）
├── frontend/             # （将来）フロントエンド
├── infra/                # IaC（Terraform）
├── load-tests/           # 負荷テスト（k6）
├── docs/
│   ├── adr/              # Architecture Decision Record
│   ├── design/           # ER図・エラー設計・ログ設計など
│   ├── runbooks/         # 復旧・ロールバック・復元の手順書
│   ├── postmortems/      # 障害演習のポストモーテム
│   └── slo.md            # SLO 定義（Phase 4 で作成）
├── .github/workflows/    # CI/CD
└── README.md
```

## ドメインルール（概要）

- 1 ユーザー × 1 処方版につきレビューは 1 件まで（ユーザー導入後に適用）
- レビューは評価 1〜5、コメント、作成日時を持つ
- 管理者は不適切なレビューを非公開にできる

## アーキテクチャの進め方

| フェーズ | 構成 |
| :--- | :--- |
| Phase 1 | `PerfumeReview.Api` 1 プロジェクトのレイヤード構成（Controller → Service → Repository） |
| Phase 2 | Api / Application / Domain / Infrastructure の 4 プロジェクトのクリーンアーキテクチャへ移行し、DDD の戦術的パターン（値オブジェクト、集約など）で Domain 層を作り直す |

最初から複雑な構成にせず、機能とルールが増えてから構造を進化させます。移行した理由・コスト・効果は ADR に記録します。

## セットアップ

### 1コマンドで起動する（API + DB）

1. `.env.example` を `.env` にコピーし、`POSTGRES_PASSWORD` に自分で決めたパスワードを設定する。`.env` は Git に含めない（パスワードは接続文字列に埋め込むため、`;` を含めない）
   - `JWT_SIGNING_KEY` には、JWT の署名の鍵として `openssl rand -base64 48` の出力を設定する（32バイト以上のランダムな値。無い・短いと API が起動しない）
   - `VERIFICATION_CODE_HMAC_KEY` には、登録の確認コードのハッシュに使う鍵として、同じ作り方で**別の**値を設定する（無い・短いと API が起動しない）
2. Docker Desktop の起動後、リポジトリのルートで `docker compose up -d --build` を実行する
3. ブラウザで http://localhost:8080/swagger を開く。ユーザー登録の確認コードのメールは、開発用のメールサーバー（Mailpit）の http://localhost:8025 に届く

API は開発環境（Development）として起動し、起動時に次のことを自動で行う。本番ではどちらも行わない。

- 未適用のマイグレーションを適用する
- DB が空なら、レビューを試すためのサンプルのマスタデータ（ブランド・香水・濃度・処方版）を入れる。新しい DB では処方版の ID は `1` と `2` になる

API と DB は、ホストの `127.0.0.1`（API は `8080`、DB は `5432`）だけで公開される（他の端末からは接続できない）。

### API をコンテナの外で動かす（デバッグ用）

1. `docker compose up -d db mailpit` で DB と開発用のメールサーバーだけを起動する（登録の確認コードは Mailpit に届き、http://localhost:8025 で見られる）
2. 接続文字列を User Secrets に設定する（初回だけ）

   ```sh
   dotnet user-secrets set "ConnectionStrings:PerfumeReview" "Host=localhost;Port=5432;Database=perfume_review;Username=prp;Password=<.env のパスワード>" --project backend/PerfumeReview.Api
   ```

3. JWT の署名の鍵を User Secrets に設定する（初回だけ）

   ```sh
   dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project backend/PerfumeReview.Api
   ```

4. 確認コードの HMAC の鍵を User Secrets に設定する（初回だけ。JWT の鍵とは別の値にする）

   ```sh
   dotnet user-secrets set "VerificationCode:HmacKey" "$(openssl rand -base64 48)" --project backend/PerfumeReview.Api
   ```

5. `dotnet run --project backend/PerfumeReview.Api` で起動し、http://localhost:5222/swagger を開く

### テスト

`dotnet test backend/PerfumeReview.slnx` で実行する。統合テストは Testcontainers でテスト用の PostgreSQL を起動するので、Docker Desktop の起動が必要。

### DB に接続する

DBeaver の PostgreSQL 接続には、ホスト `127.0.0.1`、ポート `5432`、データベース `perfume_review`、ユーザー `prp`、`.env` に設定したパスワードを指定する。

`POSTGRES_PASSWORD` は、DB のデータが空のときの初回起動時だけ反映される。作成済みのボリュームがある場合、`.env` を変えても既存 DB のパスワードは変わらない（API は `.env` の新しいパスワードで接続しようとして失敗する）。既存 DB のパスワードを変えるときは、`docker compose exec db psql -U prp -d perfume_review` で接続し、`\password prp` を実行する。
