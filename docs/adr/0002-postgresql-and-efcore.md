# ADR 0002: PostgreSQL / EF Core の採用

- 状態: Accepted
- 日付: 2026-12-13

## コンテキスト

香水レビューサイトのバックエンド API（ASP.NET Core、`net10.0`）の永続化に使う DB と、アクセス方法を決める。

[DB 設計](../design/database-design.md)では、ルールの多くを DB 側の機能で守る方針にした。使い捨ての PostgreSQL 16 のデータベースで、次の機能が期待どおり働くことを確認している。

- 部分ユニークインデックス（最初の処方は濃度の管理単位につき 1 件）
- 式インデックス（大文字小文字・空白を無視した名前の重複判定）と、`NULL` 同士を同じ値として比較する一意インデックス（`NULLS NOT DISTINCT`）
- 複合外部キーと `CHECK` 制約
- 行ロック（`SELECT ... FOR SHARE`）によるレビュー投稿とアーカイブの順番付け

つまり、選ぶ DB と、その DB へのアクセス方法は、これらを無理なく使えることが条件になる。

## 検討した選択肢

### DB

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **PostgreSQL** | 採用 | 上記の機能を、実際に動かして確認済み。ローカルの Docker（`postgres:16`）で稼働しており、学習計画のクラウド候補（AWS の RDS、Azure Database for PostgreSQL）にもマネージドサービスがある。OSS で無償 |
| MySQL / MariaDB | 却下 | 設計時点から PostgreSQL を前提に進めており、必要な機能は PostgreSQL で動くことを確認済み。そのため、他の DB との詳しい比較はしていない |
| SQL Server | 却下 | 同上 |
| SQLite | 却下 | 同時更新を前提にした行ロックの検証（レビュー投稿とアーカイブ）が、本番相当の DB で確認できなくなる |
| ドキュメント DB（MongoDB など） | 却下 | 外部キー・制約・トランザクションに基づく設計（処方版、濃度の管理単位）と相性が悪い |

### アクセス方法

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **EF Core（Npgsql プロバイダー）を主に使い、足りない部分は生 SQL で補う** | 採用 | マイグレーション、モデルの管理、CRUD の記述量を抑えられる。学習計画の対象（EF Core、マイグレーション運用）でもある |
| Dapper（または ADO.NET）のみ | 却下 | このプロジェクトの目的の1つは EF Core を学習し、マイグレーションやモデル管理の利便性を活かすこと。Dapper のみでは、その目的を達成できない |

### EF Core / Npgsql のバージョン

| 選択肢 | 採否 | 理由 |
| :--- | :--- | :--- |
| **EF Core 10.0.x + Npgsql.EntityFrameworkCore.PostgreSQL 10.0.x** | 採用 | プロジェクトは `net10.0`（LTS、サポート期間は 2028-11-14 まで）。EF Core 10.0.16 は `net10.0` 向け、Npgsql 10.0.4 は EF Core `[10.0.15, 11.0.0)` に依存する |
| EF Core 11 + Npgsql 11 | 却下 | EF Core 11.0.1 は `net11.0` 向けのみで、現在のプロジェクトでは使えない。.NET 11 への移行時に、改めて検討する |

## 決定内容

- DB は **PostgreSQL**（ローカルは `postgres:16`）を使う
- アクセス方法は **EF Core 10.0.x + Npgsql.EntityFrameworkCore.PostgreSQL 10.0.x** を使う。`dotnet-ef` ツールも 10.x にそろえる
- EF Core のモデルで表現できない DB の機能は、**生 SQL で補う**（マイグレーション内の `migrationBuilder.Sql`、クエリの `FromSql` / `ExecuteSql`）

## 根拠とトレードオフ

EF Core で書ける機能と、書けない機能は次のとおり。

| 設計で使う機能 | EF Core での扱い |
| :--- | :--- |
| 部分ユニークインデックス | モデルで書ける（`HasFilter`） |
| `CHECK` 制約、複合外部キー | モデルで書ける |
| `NULLS NOT DISTINCT` の一意インデックス | Npgsql プロバイダーのモデルで書ける（`AreNullsDistinct(false)`）。PostgreSQL 15 以降が必要 |
| 式インデックス（`lower(btrim(...))`） | **書けない。** dotnet/efcore#28360、npgsql/efcore.pg#119 が未解決（2026-12-13 時点）。マイグレーションに生 SQL を書く |
| 行ロック（`FOR SHARE` / `FOR UPDATE`） | **書けない。** dotnet/efcore#26042、npgsql/efcore.pg#2049 が未解決（同）。生 SQL で書く |

- 生 SQL で作ったインデックスは EF Core が把握していないので、マイグレーションを使わずに作った DB（`EnsureCreated()` など）には、そのインデックスが無いという問題が起きうる。だから、テストはマイグレーションで作った DB で行う（Issue #6 の統合テスト基盤を使う）
- 生 SQL は文字列なので、列名や表名の間違いに、実行するまで気づけない。だから、生 SQL は行ロックと式インデックスに限り、使う理由をコメントに残す
- PostgreSQL の機能（`NULLS NOT DISTINCT`、部分インデックスなど）を使うので、他の DB への移行は難しい。PostgreSQL を前提に設計すると決めたので、これは受け入れる

## 影響

- 次の作業（EF Core の導入）では、上記のバージョンでパッケージとツールを導入する。`backend/dotnet-tools.json` の `dotnet-ef`（現在は 11.0.1）は、10.x に合わせて直す
- 接続文字列は、`.env` やユーザーシークレットから読み、コミットしない
- 将来、.NET 11 へ移行する際は、EF Core 11 の採用と、式インデックス・行ロックの対応状況を再確認する。決定が変わる場合は、新しい ADR で、この ADR を置き換える（Superseded）
- DB のマイグレーションの本番適用の方式は、別の ADR（0011）で決める

## 確認が必要な点

- EF Core のマイグレーションに、式インデックスの生 SQL を書いたとき、スナップショットとのずれを、どう検出するか（Issue #6 で検討する）
