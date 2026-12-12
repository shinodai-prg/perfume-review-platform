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

## セットアップ

（Phase 1 で記載予定）
