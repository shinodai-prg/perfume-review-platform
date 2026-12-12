# DB 設計（Phase 1 v1）

## 目的

香水レビューサイトの最小スキーマを定義する。Phase 1 ではレビュー CRUD が動くことに絞り、認証（User）や香水の詳細属性（香調・ノート等）は Phase 2 以降で拡張する。

## ER 図

```mermaid
erDiagram
    fragrances ||--o{ reviews : "1 香水に 0..n レビュー"

    fragrances {
        bigint id PK
        text brand "ブランド名"
        text name "香水名"
        int release_year "発売年（任意）"
        timestamptz created_at
        timestamptz updated_at
    }

    reviews {
        bigint id PK
        bigint fragrance_id FK
        smallint rating "評価 1〜5"
        text comment "レビュー本文"
        text reviewer_name "投稿者名（Phase 1 の暫定）"
        timestamptz created_at
        timestamptz updated_at
    }
```

## テーブル定義の意図

### fragrances

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | サロゲートキー。UUID ではなく bigint: 学習上のシンプルさと B+Tree インデックスの効率（連番はページ分裂が少ない）を優先。公開 API で ID を見せたくない場合は Phase 2 以降に再検討 |
| brand | text | NOT NULL | ブランド名。検索・フィルタの主軸になる予定（Phase 2） |
| name | text | NOT NULL | 香水名 |
| release_year | int | NULL 可 | 任意情報。不明な香水もあるため NULL 許容 |
| created_at / updated_at | timestamptz | NOT NULL | 監査用。タイムゾーン付きで保存 |

- **ユニーク制約:** `(brand, name)` に UNIQUE。同一ブランドの同名香水の重複登録を防ぐ

### reviews

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | fragrances と同じ方針 |
| fragrance_id | bigint | FK → fragrances(id), ON DELETE CASCADE | 香水が消えたらレビューも消す（レビュー単体で存在する意味がないため） |
| rating | smallint | NOT NULL, CHECK (1〜5) | DB レベルで値域を保証 |
| comment | text | NOT NULL | 本文 |
| reviewer_name | text | NOT NULL | **暫定措置。** Phase 2 で JWT 認証を導入したら `user_id`（FK → users）に置き換える |
| created_at / updated_at | timestamptz | NOT NULL | 一覧の並び順（新着順）にも使用 |

### ドメインルールとの対応

- **「1 ユーザー × 1 香水につきレビュー 1 件」**: Phase 1 ではユーザー概念がないため未適用。Phase 2 で `users` テーブル導入時に `(user_id, fragrance_id)` の UNIQUE 制約として実装する（Issue #2 に記録済み）

## インデックス設計

| インデックス | 対象 | 意図 |
| :--- | :--- | :--- |
| PK（自動） | fragrances(id), reviews(id) | B+Tree。主キー参照用 |
| FK インデックス | reviews(fragrance_id) | PostgreSQL は FK に自動でインデックスを作らないため明示的に作成。香水ごとのレビュー一覧取得で使用 |
| ユニーク（自動） | fragrances(brand, name) | 重複チェック + ブランド・名前での検索 |

- 一覧取得の `ORDER BY created_at DESC` が遅くなった場合、`reviews(fragrance_id, created_at DESC)` への拡張を Phase 2 の SQL チューニング（10 万件検証）で計測して判断する。Phase 1 では過剰なインデックスを張らない（書き込みコストと学習の観測対象を残すため）

## 正規化について

- 第 3 正規形を基本とする
- 現時点で非正規化すべき集計値（平均評価など）は持たない。Phase 3 の集計機能で「都度計算 vs 非正規化 vs 非同期集計」を比較検討する（ADR 候補）

## マイグレーション運用

- EF Core マイグレーションで管理し、SQL をリポジトリでレビュー可能な形にする
- 本番適用の方式（expand/contract 等）は Phase 3 の ADR-0011 で決定
