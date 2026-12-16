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

### ローカル DB

1. `.env.example` を `.env` にコピーし、`POSTGRES_PASSWORD` に自分で決めたパスワードを設定する。`.env` は Git に含めない
2. Docker Desktop の起動後、リポジトリのルートで `docker compose up -d db` を実行する。DB はホストの `127.0.0.1:5432` だけで公開される（他の端末からは接続できない）

DBeaver の PostgreSQL 接続には、ホスト `127.0.0.1`、ポート `5432`、データベース `perfume_review`、ユーザー `prp`、`.env` に設定したパスワードを指定する。

`POSTGRES_PASSWORD` は、DB のデータが空のときの初回起動時だけ反映される。作成済みのボリュームがある場合、`.env` を変えても既存 DB のパスワードは変わらない。既存 DB のパスワードを変えるときは、`docker compose exec db psql -U prp -d perfume_review` で接続し、`\password prp` を実行する。

その他のセットアップは Phase 1 で記載予定。
