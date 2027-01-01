# Architecture Decision Records (ADR)

設計判断を記録します。**却下した案とその理由**を必ず含め、決定したその週に書きます。
状態: Proposed / Accepted / Superseded

## フォーマット

各 ADR は `NNNN-タイトル.md`（例: `0001-monorepo-and-branch-strategy.md`）として作成し、以下を含めます。

- 状態 / 日付
- コンテキスト（何が課題か）
- 検討した選択肢（却下案を含む）
- 決定内容
- 根拠とトレードオフ
- 影響

## 一覧

| No | テーマ | 状態 |
| :--- | :--- | :--- |
| 0001 | モノレポ構成・ブランチ戦略 | [Accepted](0001-monorepo-and-branch-strategy.md) |
| 0002 | PostgreSQL / EF Core の採用 | [Accepted](0002-postgresql-and-efcore.md) |
| 0003 | エラー表現 | [Accepted](0003-error-representation.md) |
| 0004 | ログ設計 | [Accepted](0004-logging-design.md) |
| 0005 | 認証方式 | [Accepted](0005-authentication-method.md) |
| 0006 | トークン設計（Refresh Token） | [Accepted](0006-token-design.md) |
| 0007 | 漏えい済みパスワードとの照合 | [Accepted](0007-breached-password-check.md) |
| 0008 | メールアドレスの確認と、登録の列挙対策 | [Proposed](0008-email-verification.md) |
