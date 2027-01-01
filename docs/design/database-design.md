# DB 設計（Phase 1 検討案）

## 目的

香水レビューサイトの最小スキーマを検討する。Phase 1 ではレビュー CRUD が動くことを目指し、認証（User）や香水の詳細属性（香調・ノート等）は Phase 2 以降で拡張する。

この文書は壁打ち中の案であり、未決事項を含む。まだ DB にテーブルは作成していない。

## 読み方

| 章 | 内容 |
| :--- | :--- |
| 決定済みのルール | 話し合って決めたルール |
| ER 図・テーブル定義 | ルールを実現する構造の案 |
| 制約の実装方法・同時更新 | ルールを DB とアプリのどちらで、どう守るかの検討 |
| 実装時に確認する例 | 実装時のテスト観点（未実装） |
| 未決事項 | まだ決まっていないこと |

## 構造の全体像

```text
brands（ブランド）
 ├─ brand_previous_names（旧ブランド名）
 └─ fragrances（香水）
     └─ fragrance_concentrations（濃度の管理単位・廃盤状態）
         └─ fragrance_versions（処方版・アーカイブ状態）
             ├─ reviews（レビュー）
             └─ fragrance_version_archive_events（アーカイブの操作履歴）
```

## 決定済みのルール

### Phase 1 の利用範囲

- ローカル学習用に限定し、外部へ公開しない
- ローカル利用でも、ネットワークからの到達可能性を確認し、DB や管理機能を意図せず外部に公開しない
- データ変更はアプリから行い、DBeaver は閲覧用とする。ただし、現時点で DBeaver からの変更を権限で禁止しているわけではない。スキーマのマイグレーションは別途行う
- 管理者を判別する認証・認可がないため、「管理者のみ閲覧」の制限を安全に保証できない。公開前に管理者の認証・認可を導入する

### 名前の比較（重複判定）

次の重複チェックでは、文字列を比較するとき、**大文字小文字と、前後・連続した空白の違いだけを無視する**。

- ブランド名（現在の名称・旧名称）
- 香水名
- `Other` の濃度名
- 同じ条件の処方版の補足

例えば「Chanel No.5」「chanel no.5」「Chanel  No.5」（空白が 2 つ）は、同じ名前として扱う。

- 上記以外の違い（全角と半角、記号・アクセント記号の有無など）は区別する。似た名前は、登録時に人間が確認する
- 比較用に変換した値は保存せず、元の入力を表示用に残す
- 比較用の変換（大文字小文字・空白）は、式インデックス `lower(btrim(regexp_replace(列, '\s+', ' ', 'g')))` で実装する。ブランド名（現在の名称・旧名称）、香水名、`Other` の濃度名に適用済み。全角空白の扱いは未決定

### ブランド

- ブランドは香水とは別に管理し、各香水から参照する
- ブランド名が変更されても旧名称を残し、旧名称から香水を検索できるようにする
- 現在の名称と旧名称は、ブランドに紐付けて別々に保存する案
- 名称変更時の現在名の更新と旧名称の追加は、同じトランザクションで行う
- ある名前が、あるブランドの旧名称であり、別のブランドの現在の名称でもあることを許可する。検索結果には両方を表示し、「旧名称」「現在の名称」の区別を表示する
- 現在の名称どうしの重複は禁止する。名前が同じで別のブランドが現れた場合は、名前に区別できる語を付けて登録する（同名の香水と同じ考え方）

#### 旧名称の期間

- 旧名称ごとに、その名前を使っていた期間（開始年・終了年）を記録する。年単位とし、開始・終了とも不明を許す。現在の名称には期間を持たせない
- 同じブランドが、同じ名前を別の期間に複数回使うことを許可する（X → Y → X と改名した場合など）
- 同じブランドで、名前も期間も同じ旧名称は禁止する（不明どうしも同じ期間として扱う）
- 期間の重なりは検証しない。人間が確認する
- 開始年が終了年より後になる旧名称は登録できない

### 濃度

- 香水の濃度ごとに「濃度の管理単位」を作り、処方版はその管理単位に紐付ける
- 濃度の候補は Parfum、Extrait de Parfum、Eau de Parfum、Eau de Toilette、Eau de Cologne、Other、Unknown の7分類とする。Parfum と Extrait de Parfum は、ボトルの表記どおりに選べるよう分ける
- `Other` を選んだ場合は、具体的な濃度名を必ず入力する。`Other` 以外では、具体的な濃度名を持たない
- 同じ香水に、同じ濃度の管理単位は1つだけ作れる。同じ濃度での違いは、処方版で表す
- 例外として、同じ香水に `Unknown` の管理単位を複数作れる。別の管理単位であることは、実際に異なる濃度だと確定したことを意味しない
- `Other` は、具体的な濃度名が異なれば別の管理単位として複数作れる。具体的な濃度名が同じ（「名前の比較」の規則で同じとみなす）ものは作れない

#### 濃度ごとの廃盤

- 廃盤状態は濃度の管理単位ごとに持つ。例えば同じ香水の EDP が廃盤でも、EDT は販売中と区別できる
- 状態は「廃盤」「廃盤ではない」「不明」の3つ
- 処方版ごとの廃盤フラグは設けない。旧処方かどうかは、記録された前後関係から分かる範囲で扱う
- 廃盤はアーカイブとは別の状態。濃度が廃盤でも、その処方版のレビューの表示・新規投稿はできる（アーカイブ済みの版にはアーカイブの制限が適用される）

#### Unknown の統合

- 濃度が判明して既存の管理単位と統合する場合は、最初の処方の件数や補足など既存ルールとの整合性を確認する。問題があれば内容を表示し、修正後に統合する
- 統合しても、処方版に紐付くレビューは削除しない。統合に伴う変更は同じトランザクションで行う
- 統合元と統合先の廃盤状態が異なる場合は、内容を確認して統合後の状態を選ぶ

### 処方版

- 同じ香水でも濃度や処方が異なれば、別の処方版として登録する
- パッケージだけが異なる限定版は、別の処方版にしない
- レビューは特定の処方版に紐付ける。旧処方のレビューを新処方と混ぜない
- 処方変更年は不明でもよい
- 同じ濃度の管理単位に、同じ年の処方変更の版や、変更年が不明な版を複数登録できる

#### 最初の処方

- 最初の処方と、処方変更年が不明な版は区別する。最初の処方には処方変更年がない
- 最初の処方は、同じ濃度の管理単位につき1件まで
- 最初の処方には、直前の版を指定できない
- 直前の版が未設定というだけでは、最初の処方とは判定しない（最初かどうか不明な版もあるため）
- 処方変更年がある版は、最初の処方ではないことが分かっているため、「最初の処方か」は「いいえ」にする（不明にはしない）。これにより、補足を比較する版の組が、下の表のとおり一意に決まる

#### 補足（description）

同じ濃度の管理単位に属する版どうしが、次の組み合わせになる場合の扱い。補足が必要な場合は、既存の版も含めてすべてに付け、それぞれ異なる内容にする。内容の重複は認めない（比較は「名前の比較（重複判定）」に従う）。

| 版の組み合わせ | 補足 |
| :--- | :--- |
| 変更年が同じ版同士 | 全版に必須 |
| 変更年が不明な後の版同士 | 全版に必須 |
| 最初かどうかも変更年も不明な版同士 | 全版に必須 |
| 最初の処方 と 変更年が不明な後の版 | それだけでは不要（最初かどうかの状態で区別） |
| 最初の処方 と 最初かどうかも変更年も不明な版 | それだけでは不要（状態の違いを表示して区別） |
| 変更年が不明な後の版 と 最初かどうかも変更年も不明な版 | それだけでは不要（状態の違いを表示して区別） |

- 補足のない既存版と同じ条件の版を追加するときは、先に既存版に補足を登録してから、新しい版を追加する
- 補足の重複は DB の一意インデックスで防ぎ、「全版に必須」は、複数の行を確認する必要があるため、管理単位の行ロックの中でアプリが検証する

#### 前後関係

- 処方版ごとに、分かる場合だけ直前の版を1つ記録する
- 直前の版は、同じ濃度の管理単位に属する版に限る
- 未設定は「最初の処方」の確定を意味せず、前の版が不明・未登録の場合も含む
- 変更年が不明でも前後関係が分かる場合があるため、年だけから順序を決めない
- 同じ版を直前の版とする後続版は、複数登録できる（分岐を認める）
- 版自身を直前の版に指定したり、前後関係が循環したりすることはできない

#### 処方版の削除

- レビューや後続版から参照されている版は、物理削除せず、必要に応じてアーカイブする
- どちらからも参照されていない版は、削除できる案とする。その場合、その版のアーカイブ履歴も一緒に削除する

### アーカイブ

- 処方版は `is_archived` フラグで現在のアーカイブ状態を持つ。旧処方であることと、アーカイブするかどうかは別に扱う
- アーカイブ済みの版には、新しいレビューを投稿できない
- アーカイブ済みの版の既存レビューは、更新・削除もできない。一般利用者からは見えないため、存在しないレビューと同じく「見つかりません」として扱う
- 版と既存レビューは DB に残す
- 一般利用者には、検索・一覧・処方履歴・直接アクセスのいずれでも版を表示しない。既存レビューも、検索結果や投稿者のレビュー一覧に表示しない
- アーカイブ済みの版の**存在自体**を、一般利用者には隠す。存在しない版と区別がつかないようにする。このため、投稿しようとした版がアーカイブ済みだった場合（投稿画面を開いたあとにアーカイブされた場合など）も、「見つかりません」と表示する。アーカイブされたことは伝えない
- 「見つかりません」と表示されても、利用者が書いたレビューの本文が失われないようにする工夫は、画面の設計で検討する
- 管理者のみ閲覧できる。管理者の識別・認可は公開前に導入し、Phase 1 ではこの制限を保証できない
- アーカイブと解除の操作履歴を、Phase 1 から日時付きで記録する。解除後も過去の履歴を残す
- 現在の状態の変更と履歴の追加は、同じトランザクションで行う
- すでにアーカイブ済みの版を再度アーカイブする操作、またはアーカイブされていない版を解除する操作は、エラーにして拒否する。この場合、履歴は追加しない
- 操作の理由は任意で記録できる。必須にはしない
- Phase 2 のユーザー導入後に、誰が操作したかの記録を追加することを検討する

### レビュー

- 「1 ユーザー × 1 処方版につき 1 件」とする。同じユーザーでも、濃度や処方が異なる版にはそれぞれレビューできる。同じ版への重複投稿は許さない
- Phase 1 にはユーザー概念がなく、投稿者名だけでは同一ユーザーの判定や重複防止ができない
- Phase 1 のレビューは学習用のテストデータとし、Phase 2 のユーザー導入時に削除する。投稿者名とユーザーの対応づけや、移行前の重複レビューの扱いは不要
- Phase 2 のユーザー導入時に、投稿者名を `user_id` に置き換え、`(user_id, fragrance_version_id)` の一意制約を設ける案
- クローズ済みの Issue #2 は従来の「1 ユーザー × 1 香水」と記載しており、新しい方針との差がある
- 更新できるのは評価と本文だけとする。投稿者名と処方版は変更できない
- Phase 1 には認証がないため、誰でもどのレビューでも更新・削除できる。Phase 2 の認証導入時に、投稿者本人だけに制限する

## ER 図

```mermaid
erDiagram
    brands ||--o{ fragrances : "1 ブランドに 0..n 香水"
    brands ||--o{ brand_previous_names : "1 ブランドに 0..n 旧名称"
    fragrances ||--o{ fragrance_concentrations : "1 香水に 0..n 濃度"
    fragrance_concentrations ||--o{ fragrance_versions : "1 濃度に 0..n 処方版"
    fragrance_versions ||--o{ reviews : "1 処方版に 0..n レビュー"
    fragrance_versions ||--o{ fragrance_version_archive_events : "1 処方版に 0..n 操作履歴"
    fragrance_versions o|--o{ fragrance_versions : "直前の版"

    brands {
        bigint id PK
        text name "現在のブランド名"
    }

    brand_previous_names {
        bigint id PK
        bigint brand_id FK
        text name "旧ブランド名"
        int used_from_year "使用開始年（不明可）"
        int used_until_year "使用終了年（不明可）"
    }

    fragrances {
        bigint id PK
        bigint brand_id FK
        text name "香水名"
        int release_year "発売年（任意）"
        timestamptz created_at
        timestamptz updated_at
    }

    fragrance_concentrations {
        bigint id PK
        bigint fragrance_id FK
        text concentration "濃度"
        text other_concentration_name "Other の具体的な濃度名"
        boolean is_discontinued "廃盤状態（不明可）"
    }

    fragrance_versions {
        bigint id PK
        bigint fragrance_concentration_id FK
        boolean is_initial "最初の処方か（不明可）"
        int reformulation_year "処方変更年（不明可）"
        text description "版を見分ける補足（条件付き必須）"
        bigint previous_version_id FK "直前の版（不明・未登録なら未設定）"
        boolean is_archived "現在のアーカイブ状態"
    }

    reviews {
        bigint id PK
        bigint fragrance_version_id FK
        smallint rating "評価 1〜5"
        text comment "レビュー本文"
        text reviewer_name "投稿者名（Phase 1 の暫定）"
        timestamptz created_at
        timestamptz updated_at
    }

    fragrance_version_archive_events {
        bigint id PK
        bigint fragrance_version_id FK
        text action "Archived または Unarchived"
        text reason "操作の理由（任意）"
        timestamptz occurred_at "操作日時"
    }
```

## テーブル定義の意図

ルールの詳細は「決定済みのルール」を参照。ここでは各カラムの意図と制約の案だけを示す。

### brands / brand_previous_names（ブランドと旧名称）

| テーブル | カラム | 型の案 | 意図 |
| :--- | :--- | :--- | :--- |
| brands | id | bigint | PK。ブランドを識別する |
| brands | name | text | 現在のブランド名。大文字小文字と空白を無視した比較で、重複を禁止する一意インデックスを設ける（確認済み） |
| brand_previous_names | id | bigint | PK。旧名称を識別する |
| brand_previous_names | brand_id | bigint | FK → brands(id)。旧名称のブランドを示す |
| brand_previous_names | name | text | 検索対象となる旧ブランド名 |
| brand_previous_names | used_from_year | int | 使用開始年。不明は NULL |
| brand_previous_names | used_until_year | int | 使用終了年。不明は NULL。`CHECK (used_from_year IS NULL OR used_until_year IS NULL OR used_from_year <= used_until_year)` |

現在の名称と旧名称を別々に保存する案。旧名称は `(brand_id, 正規化した name, used_from_year, used_until_year)` の一意インデックスで、同じ名前・同じ期間の重複を禁止する（`NULLS NOT DISTINCT`、確認済み）。旧名称の検索方法は未決定。

### fragrances

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | サロゲートキー。UUID ではなく bigint: 学習上のシンプルさと B+Tree インデックスの効率（連番はページ分裂が少ない）を優先。公開 API で ID を見せたくない場合は Phase 2 以降に再検討 |
| brand_id | bigint | FK → brands(id) | ブランドを参照する。ブランド名の検索・フィルタは Phase 2 の予定 |
| name | text | NOT NULL | 香水名 |
| release_year | int | NULL 可 | 任意情報。不明な香水もあるため NULL 許容 |
| created_at / updated_at | timestamptz | NOT NULL | 監査用。タイムゾーン付きで保存。アプリが `SaveChanges` の直前に UTC で設定する（下記） |

- **同じブランドの同名の香水は 1 件にまとめる。** 濃度違い・処方違いは、濃度の管理単位と処方版で分ける。名前が同じで別物の香水が現れた場合は、名前に区別できる語を付けて登録する。`(brand_id, 正規化した name)` の一意インデックス `ux_fragrances_brand_name_normalized` で保証する。名前の比較は「名前の比較（重複判定）」に従う
- **作成日時・更新日時は、アプリが一括で設定する。** `IHasTimestamps` を実装したエンティティについて、`AppDbContext` の `SaveChanges` / `SaveChangesAsync` が、追加時に両方を、更新時に更新日時だけを設定する。更新時は作成日時を書き換えない。DB のトリガーは使わないため、直接 SQL で変更した場合は設定されない（アプリのチェックと同じ扱い）

### fragrance_concentrations（香水の濃度）

| カラム | 型の案 | 制約・意図 |
| :--- | :--- | :--- |
| id | bigint | PK。香水の濃度を識別する |
| fragrance_id | bigint | FK → fragrances(id)。どの香水の濃度かを示す |
| concentration | text | NOT NULL。C# の enum `Concentration` のメンバー名を、そのまま文字列で保存する（`Parfum` / `ExtraitDeParfum` / `EDP` / `EDT` / `EDC` / `Other` / `Unknown`）。`CHECK` 制約 `ck_fragrance_concentrations_concentration` で、この7つに限る |
| other_concentration_name | text | `Other` のときは必須、それ以外は NULL。`CHECK ((concentration = 'Other') = (other_concentration_name IS NOT NULL))` で保証する |
| is_discontinued | boolean | `true` は廃盤、`false` は廃盤ではない、`NULL` は不明とする案 |

- 濃度の値は、PostgreSQL の enum 型やマスタテーブルではなく、text と `CHECK` で保存する。DB で値を読めること、値の追加・変更が `CHECK` を変える migration だけで済むことを優先した。enum のメンバー名が保存形式になるため、メンバー名を変える場合は、既存の値を書き換える migration も必要になる
- 同じ香水に同じ濃度の管理単位は1つ。部分ユニークインデックス `ux_fragrance_concentrations_fragrance_concentration`（`(fragrance_id, concentration) WHERE concentration NOT IN ('Other', 'Unknown')`）で保証する
- `Other` の具体的な濃度名の重複は、部分ユニークインデックス `ux_fragrance_concentrations_other_name`（`(fragrance_id, 正規化した other_concentration_name) WHERE concentration = 'Other'`）で禁止する

### fragrance_versions（処方版）

| カラム | 型の案 | 制約・意図 |
| :--- | :--- | :--- |
| id | bigint | PK。処方版ごとに異なる ID |
| fragrance_concentration_id | bigint | FK → fragrance_concentrations(id)。どの香水・濃度の版か |
| is_initial | boolean | `true` は最初の処方、`false` は最初ではない、`NULL` は不明とする案。処方変更年がある版は `false` |
| reformulation_year | int | 処方変更年。不明・最初の処方は NULL。同じ年に複数版を許すため、識別子にはしない |
| description | text | 版を見分ける補足。必要な組み合わせは「補足（description）」の表を参照 |
| previous_version_id | bigint | FK。同じ濃度の管理単位の直前の版を、分かる場合だけ指定。NULL は最初の処方の確定ではない。制約は「制約の実装方法の整理」を参照 |
| is_archived | boolean | `false` はアーカイブされていない、`true` はアーカイブ中 |

- `fragrances.release_year`（香水の発売年）は、処方変更年とは別の情報

### fragrance_version_archive_events（アーカイブ操作履歴）

| カラム | 型の案 | 意図 |
| :--- | :--- | :--- |
| id | bigint | 履歴を識別する ID |
| fragrance_version_id | bigint | 操作対象の処方版を示す FK |
| action | text | NOT NULL。C# の enum `ArchiveAction` のメンバー名を、そのまま文字列で保存する。`Archived`（アーカイブ）または `Unarchived`（解除）のどちらか。`CHECK` 制約 `ck_fragrance_version_archive_events_action`（`action IN ('Archived', 'Unarchived')`）で値を限定する。濃度と同じく、メンバー名を変える場合は既存の値を書き換える migration も必要になる |
| reason | text | NULL 可。操作の理由。任意 |
| occurred_at | timestamptz | NOT NULL。操作日時 |

現在の状態は `fragrance_versions.is_archived` を参照する。操作のたびに履歴を追加し、過去の変化をたどる。`is_archived` と、履歴の最新の `action` は一致させる。一致の維持は、同じトランザクションでの更新と、処方版の行ロックで行う。DB の制約だけでは保証できない。

### 削除時の外部キー制約

使い捨ての PostgreSQL 16 のデータベースで、次のとおり働くことを確認した。

- レビューから処方版への外部キーは `ON DELETE RESTRICT` にする。レビューが参照する処方版は削除できない。レビューは利用者の評価として残すため、削除の代わりにアーカイブする。香水 → ブランド、処方版 → 濃度の管理単位とそろえた（ローカルの PostgreSQL 16 で確認済み）
- 後続版から前の版への外部キーも、既定の動作（削除を拒否）のままにする。後続版が参照する版は削除できない
- アーカイブ履歴から処方版への外部キーは `ON DELETE CASCADE` にする。どこからも参照されない版を削除すると、履歴も一緒に削除される。以前の「香水とともにレビューも削除する」案とは異なり、対象は操作履歴だけ
- 旧名称からブランドへの外部キーは `ON DELETE CASCADE` にする。旧名称はブランドに付属する情報で、ブランドがなくなれば残す意味がないため。ブランドを削除すると、旧名称も一緒に削除される（ローカルの PostgreSQL 16 で確認済み）
- 香水からブランドへの外部キーは `ON DELETE RESTRICT` にする。香水が残っているブランドは削除できない（ローカルの PostgreSQL 16 で確認済み）
- 濃度の管理単位から香水への外部キーは `ON DELETE CASCADE` にする。濃度の管理単位は香水の一部として扱う。処方版が参照する管理単位がある場合は、処方版側の外部キーで削除が止まる
- 処方版から濃度の管理単位への外部キーは `ON DELETE RESTRICT` にする。処方版が残っている管理単位は削除できない。香水 → ブランドと同じく、親の削除を拒否する外部キーとしてそろえた（ローカルの PostgreSQL 16 で確認済み）

EF Core は、必須の外部キー（null を許さない FK プロパティ）に、既定で `ON DELETE CASCADE` を設定する。上で「既定の動作（削除を拒否）」とした外部キーは、PostgreSQL の既定の動作を指す。EF Core では、設定クラスで `OnDelete(DeleteBehavior.Restrict)` などを明示する必要がある。

後続版から前の版への外部キーは、EF Core では `DeleteBehavior.ClientNoAction` にする。`DeleteBehavior.NoAction` だと、DbContext が後続版を読み込んでいる場合に、EF Core が後続版の `previous_version_id` を先に NULL にしてから版を削除する。そのため、参照されている版も削除できてしまう（使い捨てのコンソールアプリで確認済み）。`ClientNoAction` は後続版を変更せず、判定を DB の外部キーに任せる。DB に作られる制約は、どちらも `NO ACTION` で同じ。

レビューから処方版への外部キーは必須なので、EF Core が FK を NULL にしてすり抜けることはない。`DeleteBehavior.Restrict` のまま、次のとおり拒否されることを、使い捨てのコンソールアプリで確認した。

- DbContext がレビューを読み込んでいる場合：`Remove()` を呼んだ時点で、EF Core が `InvalidOperationException` を出す。削除の連鎖をその場で処理する設定（`CascadeDeleteTiming` の既定値 `Immediate`）のため、`SaveChanges` を待たない
- 読み込んでいない場合：`SaveChanges()` で DB の外部キー違反（23503）になる

### reviews

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | fragrances と同じ方針 |
| fragrance_version_id | bigint | FK → fragrance_versions(id), ON DELETE RESTRICT | レビュー対象の処方版を示す。処方版の削除でレビューを自動削除しない |
| rating | smallint | NOT NULL, CHECK (1〜5) | DB レベルで値域を保証。`ck_reviews_rating`（`rating BETWEEN 1 AND 5`）。C# では `short` で表す |
| comment | text | NOT NULL, CHECK（空白だけを拒否） | 本文。`ck_reviews_comment_not_blank`（`comment ~ '\S'`）で、空文字・空白だけの値を拒否する |
| reviewer_name | text | NOT NULL, CHECK（空白だけを拒否） | `ck_reviews_reviewer_name_not_blank`（`reviewer_name ~ '\S'`）で、空文字・空白だけの値を拒否する。**暫定措置。** Phase 2 で JWT 認証を導入したら `user_id`（FK → users）に置き換える。Phase 1 のレビューは、その時点で削除する |
| created_at / updated_at | timestamptz | NOT NULL | 一覧の並び順（新着順）にも使用 |

- 空白の判定（`\S`）は、PostgreSQL の正規表現の空白文字に従う。全角スペース（U+3000）が空白として扱われるかは DB のロケールに依存する。ロケールが `en_US.utf8`（libc）の環境で、全角スペースだけの値が拒否されることを確認した。API の入力チェック（`[Required]`）も、空文字・半角スペース・全角スペース・改行・タブだけの値を 400 で拒否し、DB の判定とずれないことを確認した
- 空白の判定は、名前の比較（重複判定）の正規化（`lower(btrim(regexp_replace(...)))`）とは目的が違う。値を変換せず、空白以外の文字があるかだけを見る

### users

Phase 2（Issue #49）で追加する。認証方式の判断は [ADR 0005](../adr/0005-authentication-method.md) を参照。

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | fragrances と同じ方針 |
| email | text | NOT NULL | ログイン ID。入力されたまま保存する。一意インデックス `ux_users_email_normalized`（`lower(email)`）で、**大文字小文字の違いだけ**を同じとみなして重複を禁止する |
| password_hash | text | NOT NULL | `PasswordHasher<T>` が返す文字列。方式の印・繰り返しの回数・ソルト・ハッシュが1つの値に入っているので、ソルトの列は持たない。平文のパスワードはどこにも保存しない |
| display_name | text | NOT NULL, CHECK（空白だけを拒否） | レビューに表示する名前。`ck_users_display_name_not_blank`（`display_name ~ '\S'`）。**一意にしない**（ログイン ID はメールアドレスで見分けるため） |
| created_at / updated_at | timestamptz | NOT NULL | ほかのテーブルと同じ |

- メールアドレスの比較は、ブランド名などの「名前の比較」と違い、空白の正規化はしない（`lower(email)` だけ）
- Gmail の「`.` を無視する」「`+` 以降を無視する」といった、メールサービスごとのルールは扱わない。ほかのサービスでは別のアドレスになるため
- ロール（管理者かどうか）の列は、ロール別の認可を扱う Issue で追加する
- 行を作るのは、メールアドレスの確認が済んだとき（Issue #59）。確認前の登録は pending_registrations に置く
- レビューの `reviewer_name` を `user_id` に置き換えるのは、Issue #49 の対象外

### refresh_tokens

Phase 2（Issue #52）で追加する。トークンの設計の判断は [ADR 0006](../adr/0006-token-design.md) を参照。

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | fragrances と同じ方針 |
| user_id | bigint | NOT NULL, FK → users(id), ON DELETE CASCADE | 誰の Refresh Token か。ユーザーを削除したら、その Refresh Token も削除する |
| family_id | uuid | NOT NULL | 系列。ログインのときに作り、更新しても引き継ぐ。使い回しを検知したら、同じ系列をまとめて止める（PR 2） |
| token_hash | bytea | NOT NULL, UNIQUE, CHECK（32バイト） | トークンの SHA-256。トークンそのものは保存しない（DB が漏れても使われないため）。一意インデックス `ux_refresh_tokens_token_hash` で、届いたトークンをハッシュにして探す。`ck_refresh_tokens_token_hash_length`（`octet_length(token_hash) = 32`） |
| expires_at | timestamptz | NOT NULL, CHECK（`family_expires_at` 以下） | このトークンの有効期限。作った時から7日（スライディング）。`ck_refresh_tokens_expires_at_within_family`（`expires_at <= family_expires_at`） |
| family_expires_at | timestamptz | NOT NULL | 系列の有効期限。系列で最初のログインから30日。更新しても延びない |
| revoked_at | timestamptz | NULL 可 | 使えなくした日時。NULL なら使える。使い終わった行も消さずに残す（使い回しの検知に使う） |
| created_at | timestamptz | NOT NULL | 作成日時 |

- **系列の有効期限は、系列のテーブルを分けずに各行に写す。** 同じ値が何行にも並ぶが、あとから変わらない値なので、1か所を直したら他とずれるという問題が起きない。別のテーブルにすると、確かめるたびに JOIN が要る
- **`updated_at` は持たず、`IHasTimestamps` も実装しない。** 期限の計算と同じ時刻にそろえるため、`created_at` は Service が `TimeProvider` の時刻で入れる。行が変わるのは `revoked_at` を入れるときだけで、その日時は `revoked_at` 自身に残る
- **使えなくするときは、`UPDATE ... WHERE id = @id AND revoked_at IS NULL` で書き換える。** 同じトークンで同時に更新されても、先に `UPDATE` した方だけが1行を書き換え、後の方は0行になる（後の方は先のコミットを待ってから条件を確かめ直す。Read Committed）。先に読んで「まだ使える」と確かめるだけだと、両方が確かめた後に両方が更新して、使える行が2つできてしまう。使えなくするのと新しい行の追加は、1つのトランザクションで行う
- `family_id` のインデックス `ix_refresh_tokens_family_id` は、同じ系列をまとめて止めるため（使い回しの検知とログアウト）。`user_id` のインデックス `ix_refresh_tokens_user_id` は、EF Core が FK に自動で作る
- 有効期限が切れた行は、今は消さない（ADR 0006）。消すときは、系列ごと期限が切れた行（`family_expires_at` を過ぎた行）だけを消す

### pending_registrations

Phase 2（Issue #59）で追加する。メールアドレスの確認と登録の列挙対策の判断は [ADR 0008](../adr/0008-email-verification.md) を参照。

確認コードを入力してもらうまでの、確認前の登録を置く。確認が済んだら users に行を作り、この行は消す。users には確認済みの人だけが入るので、「確認が済むまでログインできない」がログインのコードを変えずに満たされる。

| カラム | 型 | 制約 | 意図 |
| :--- | :--- | :--- | :--- |
| id | bigint | PK, IDENTITY | fragrances と同じ方針 |
| email | text | NOT NULL | 登録の1つ目で入力されたまま保存する。一意インデックス `ux_pending_registrations_email_normalized`（`lower(email)`）で、1つのメールアドレスに1行だけにする（users と同じ比べ方）。確認できたら、この形のまま users に入れる |
| code_hash | bytea | NOT NULL, CHECK（32バイト） | 確認コードの HMAC-SHA256。コードそのものは保存しない。6桁のコードは100万通りしかなく、ただの SHA-256 だと DB が漏れたときに全部試して当てられるので、サーバーだけが持つ鍵を混ぜる。`ck_pending_registrations_code_hash_length`（`octet_length(code_hash) = 32`） |
| attempt_count | integer | NOT NULL, CHECK（0以上） | このコードを試した回数。上限（5回）に達したら使えない。`ck_pending_registrations_attempt_count_not_negative`（`attempt_count >= 0`） |
| expires_at | timestamptz | NOT NULL | コードの有効期限。作った時から10分 |
| created_at | timestamptz | NOT NULL | このコードを作った日時 |

- **パスワードと表示名の列は持たない。** 登録の2つ目（コードの入力）で初めて受け取る。確認前の行にパスワードが無いので、別の人のコードを入力してしまっても、パスワードを決めるのは入力した本人になる（乗っ取られない）
- **新しく登録が来たら、`INSERT ... ON CONFLICT (lower(email)) DO UPDATE` で上書きする。** コードのハッシュ・期限・作った日時を新しくし、`attempt_count` を0に戻す。使えるコードはいつも1つになる。先回り登録された行も、本人の登録で上書きされるので、本人は締め出されない。「探してから INSERT か UPDATE」と2回に分けると、同時に来た2つがどちらも「ない」と判断してしまうので、1文にする
- **試した回数は、コードを比べる前に `UPDATE ... SET attempt_count = attempt_count + 1 WHERE id = @id AND code_hash = @hash AND attempt_count < 5` で数える。** 比べてから「違ったら数える」にすると、同時にたくさん送られたときにどれも数える前の回数を見て、上限を超えて試せてしまう。0行なら、上限に達していた（または間に上書きされた）
- **確認できたら、`DELETE ... WHERE id = @id AND code_hash = @hash` と users への追加を、1つのトランザクションで行う。** 同じコードで同時に確認されても、先に `DELETE` した方だけが1行を消し、後の方は0行になる（refresh_tokens の使えなくする処理と同じ考え方）
- `updated_at` は持たず、`IHasTimestamps` も実装しない。期限の計算と同じ時刻にそろえるため、`created_at` は Service が `TimeProvider` の時刻で入れる（refresh_tokens と同じ）
- 期限が切れた行は、今は消さない（ADR 0008 の対象外）。同じメールアドレスでもう一度登録すれば上書きされる

## 制約の実装方法の整理

| 守りたいルール | 実装方法の検討 |
| :--- | :--- |
| 評価は 1〜5 | `CHECK` 制約 `ck_reviews_rating` で保証する |
| レビューの本文・投稿者名は空白だけにしない | `CHECK` 制約 `ck_reviews_comment_not_blank` / `ck_reviews_reviewer_name_not_blank`（`~ '\S'`）で保証する |
| レビューは存在する処方版に紐付く | 外部キーで参照先の存在を保証する |
| 最初の処方は濃度の管理単位につき1件まで | `fragrance_concentration_id` を必須とし、`is_initial` が `true` の行だけを対象にした部分ユニークインデックス `(fragrance_concentration_id) WHERE is_initial` で保証する |
| 最初の処方は前の版・処方変更年を持たない | `CHECK (NOT (is_initial IS TRUE AND (previous_version_id IS NOT NULL OR reformulation_year IS NOT NULL)))` のような行内の `CHECK` で保証する |
| 版自身を直前の版に指定しない | `CHECK (previous_version_id IS DISTINCT FROM id)` で保証する |
| 直前の版は同じ濃度の管理単位に限る | `(id, fragrance_concentration_id)` に UNIQUE を付け、`(previous_version_id, fragrance_concentration_id)` から `(id, fragrance_concentration_id)` への複合外部キーで保証する。`previous_version_id` が NULL の行は検査されない |
| 前後関係は循環させない | 複数行にまたがるため、上の制約では防げない。管理単位の行ロックの中で、アプリが検証する。DB のトリガーでの検証は、公開前に見直す |
| 同じ条件の版で、補足が重複しない | 版の組ごとに補足の重複を禁止する一意インデックスで保証する。キーは `(fragrance_concentration_id, is_initial, reformulation_year, 正規化した description)`。`NULL` 同士を同じ値として比較する（`NULLS NOT DISTINCT`、PostgreSQL 15 以降）。`description` が NULL の行は対象外。同時登録でも、後から確定した側が一意違反になることを確認した |
| 同じ条件の版が複数ある場合、全版に補足を付ける | 複数行を確認する必要があるため、管理単位の行ロックの中でアプリが検証する |
| 処方変更年がある版は「最初の処方か」が「いいえ」 | `CHECK (reformulation_year IS NULL OR is_initial IS FALSE)` で保証する |
| アーカイブ済みの版には新規レビューを投稿できない | 投稿のトランザクションの中で、処方版の行を `FOR SHARE` でロックしてから `is_archived` を確認する（「同時更新への対策候補」を参照）。`ReviewRepository.AddIfFragranceVersionVisibleAsync` で実装した |
| アーカイブ済みの版のレビューは更新・削除できない | 更新・削除のトランザクションの中で、レビューの行を `FOR UPDATE`、処方版の行を `FOR SHARE` の順でロックしてから `is_archived` を確認する。`ReviewRepository.UpdateIfFragranceVersionVisibleAsync` / `DeleteIfFragranceVersionVisibleAsync` で実装した |
| アーカイブ操作履歴の値は 2 種類に限る | `CHECK (action IN ('Archived', 'Unarchived'))` で保証する |
| レビューや後続版から参照される版は削除できない | 外部キーで保証する。レビューは `ON DELETE RESTRICT`、後続版は既定の動作（`NO ACTION`） |
| すでにアーカイブ済みの版は再度アーカイブできない（解除も同様） | 状態の更新時に、行ロックの中で現在の状態を確認し、条件に合わなければエラーにする |

アプリの入力チェックは利用者に分かりやすいエラーを返すために有用だが、チェック後に別の操作が同じデータを変更する可能性がある。複数行にまたがるルールは、チェックだけでなくトランザクションや同時更新の扱いも含めて実装方法を決める。直接 SQL でデータを変更した場合はアプリのチェックを通らない。

処方版の前後関係に関する制約（上の表の 4 行）は、使い捨ての PostgreSQL 16 のデータベースで、期待どおりに働くことを確認した。ただし、循環（版 2 の前が版 3、版 3 の前が版 2）は、これらの制約では防げず、そのまま登録できた。

### 同時更新への対策候補

例えば同じ濃度に同じ条件の版を2件同時に追加すると、両方が「まだ他の版はない」と判断し、補足のない版を2件登録してしまう可能性がある。DB のトランザクションでまとめるだけでは、この競合を必ず防げるとは限らない。

処方版の補足や前後関係など、濃度の管理単位内で確認するルールには、**管理単位の行をロックする案**を採用する方針。

- 関連する登録・更新・削除・統合は、トランザクション内で対象の濃度の行をロックしてから、最新の処方版を読み直して検証・更新する。PostgreSQL の Read Committed を使う案
- 統合など複数の管理単位を扱う場合は、対象を一定の順序でロックし、ロック後に対象が変わっていないか確認する。デッドロックや更新の競合が起きた場合の処理は実装時に検討する
- すべての関連操作が同じロック手順に従う必要がある。直接 SQL での変更など、手順を通らない操作はこの仕組みだけでは防げない
- レビュー投稿とアーカイブ（解除を含む）は、同じ処方版の行を使って順番を付ける。レビュー投稿は、版の行を `SELECT ... FOR SHARE` でロックしてから `is_archived` を確認し、アーカイブ済みなら拒否する。アーカイブ・解除は、版の行を更新（または `FOR UPDATE` でロックして現在の状態を確認してから更新）し、履歴を追加する
- レビュー投稿が先に確定した場合は、レビューを残したままアーカイブされる。アーカイブが先に確定した場合は、投稿者のロックが待たされ、確定後の `is_archived = true` を見て、新規投稿を拒否する
- 複数のレビュー投稿どうしは、`FOR SHARE` が共有できるため、互いを待たない。外部キー（`reviews` → 処方版）だけでは、この順番付けにならない。外部キーが取るロックはアーカイブの更新と衝突せず、アーカイブ済みの版にレビューが登録されることを、使い捨ての PostgreSQL 16 のデータベースで確認した
- 投稿の API で実装し、アーカイブの更新中に投稿すると、投稿が待たされてから確定後の状態で判定されること（コミットなら 404、ロールバックなら 201）、投稿どうしは待たないことを確認した
- レビューの更新・削除も、同じ処方版の行を `FOR SHARE` でロックして、アーカイブと順番を付ける。加えて、同じレビューへの更新・削除どうしの順番を付けるため、先にレビューの行を `FOR UPDATE` でロックする。ロックの順番は「レビュー → 処方版」とする（処方版の ID はレビューから読むため）。アーカイブ・解除は処方版の行しかロックしないため、アーカイブとの間ではデッドロックは起きない
- 処方版の削除とは、デッドロックが起こりうる。削除は「処方版 → レビュー（外部キーの `RESTRICT` の確認で `FOR KEY SHARE`）」の順にロックし、更新・削除と向きが逆になるため。使い捨てのデータで、更新と同じ手順のロック中に版を削除すると、PostgreSQL が `deadlock detected` を検出して片方を中止することを確認した。どちらが中止されるかは決まっておらず、API 側が中止されると 500 になる。ただし、レビューのある版の削除はもともと `RESTRICT` で拒否される操作で、Phase 1 では管理者が SQL で直接行うだけのため、影響は小さい
- レビューの行をロックしない場合、読んだ後に別の削除が確定すると、EF Core の `SaveChanges` が対象0行を検出して `DbUpdateConcurrencyException` になる。ロックすると、後から来た側は先の確定を待ってから読み直す（Read Committed）ため、すでに削除されていれば例外ではなく 404 になる
- 更新・削除の API で、同じレビューの削除の確定を待ってからの削除は 404、ロールバックを待ってからの更新は 200、アーカイブのロールバックを待ってからの更新は 200、アーカイブのコミットを待ってからの更新は 404（レビューは変わらない）になることを確認した
- ロックの待ち時間の上限は、今は設けない（PostgreSQL の既定値のまま）。Npgsql のコマンドタイムアウト（既定 30 秒）を超えると、問い合わせが取り消されて 500 になる。Phase 1 にはアーカイブの API がなく、アーカイブは管理者が SQL で直接行うため、長い待ちは起きにくい。上限（`SET LOCAL lock_timeout` など）と、待ちきれなかった場合の HTTP の応答は、アーカイブの API を作るときに、エラー設計（ADR 0003）とあわせて決める

比較候補として、関連する書き込みや整合性を必要とする読み取りに Serializable トランザクションを適用し、競合で中断された処理をトランザクション全体から再試行する方法もある。参考: [PostgreSQL 16: アプリケーションレベルの整合性](https://www.postgresql.org/docs/16/applevel-consistency.html)、[部分インデックス](https://www.postgresql.org/docs/16/indexes-partial.html)。

## 実装時に確認する例

以下は決定済みのルールを具体化した例であり、まだ実装・テストはしていない。

| 状況・操作 | 期待する結果 |
| :--- | :--- |
| ブランド名を変更する | 以前の名称が残り、旧名称からも香水を検索できる |
| ブランド X が Y に改名し、別のブランド X が現在の名称として登録される | 登録できる。「X」の検索結果に両方が表示され、旧名称と現在の名称が区別できる |
| 現在の名称が「Alpha」のブランドがある状態で、別のブランドを「alpha 」（小文字・末尾の空白）で登録する | 登録できない |
| ブランドが X → Y → X と改名し、旧名称「X」を別の期間で 2 回登録する | 登録できる |
| 同じブランドに、名前も期間も同じ旧名称を 2 回登録する（期間が不明どうしでも同様） | 2 回目は登録できない |
| 使用開始年が使用終了年より後の旧名称を登録する | 登録できない |
| 同じブランドに「Chanel No.5」と「chanel  no.5」を登録する | 同じ香水として扱い、2 件目は登録できない |
| 同じブランドに「Chanel No.5」と「Chanel No 5」を登録する | 記号の違いは区別するため登録できる。似た名前として、人間が確認する |
| 同じ香水の EDP を廃盤、EDT を廃盤ではない状態にする | それぞれの濃度で異なる廃盤状態を管理できる |
| 廃盤状態が不明な濃度を登録する | 廃盤または廃盤ではないと決めつけず、不明として扱う |
| 「補足（description）」の表の各組み合わせで版を登録する | 表のとおり、補足の要否が判定される |
| 同じ組の版に、大文字小文字・空白だけ違う補足を登録する | 登録できない（同時登録でも、後から確定した側が拒否される） |
| 処方変更年のある版を、「最初の処方か」を不明にして登録する | 登録できない |
| 同じ濃度の管理単位に2件目の最初の処方を登録する | 登録できない |
| 最初の処方に直前の版または処方変更年を指定する | 登録・更新できない |
| 同じ香水に、濃度が不明な管理単位を複数登録する | 登録できる。それぞれが実際に異なる濃度だとは断定しない |
| 濃度に Other を選び、具体的な濃度名を入力しない | 登録できない |
| 濃度に EDT などを選び、具体的な濃度名を入力する | 登録できない |
| 同じ香水に EDP の管理単位を2つ登録する | 2つ目は登録できない |
| 同じ香水に、Other「Eau Fraiche」と Other「eau  fraiche」を登録する | 2つ目は登録できない |
| 同じ濃度の管理単位・変更年の後の処方を、補足のない既存版がある状態で追加する | 先に既存版に補足を登録する必要がある。新しい版にも異なる補足が必要 |
| Unknown を既存の EDP に統合すると、同じ変更年の版の補足が重複する | 問題を表示し、補足の修正後に統合する。レビューは削除しない |
| Unknown を既存の EDP に統合すると、最初の処方が2件になる | 問題を表示し、修正後に統合する。レビューは削除しない |
| 統合元と統合先の廃盤状態が異なる | 内容を確認し、統合後の廃盤状態を選ぶ |
| 異なる濃度の管理単位に属する版を直前の版に指定する | 登録・更新できない |
| 前後関係が循環するように直前の版を指定する | 登録・更新できない |
| 同じ濃度に、同じ条件で補足のない版を同時に2件追加する | 両方の登録が成功して補足のない版が2件残ることはない |
| 廃盤の濃度にある、アーカイブされていない処方版にレビューする | レビューを表示・新規投稿できる |
| アーカイブされた版にレビューする | 新規投稿できない。一般利用者には「見つかりません」と表示され、存在しない版と区別がつかない。公開時の一般利用者からの非表示も必要だが、Phase 1 は認証・認可がないため閲覧制限を安全に保証できない |
| レビュー投稿とアーカイブを同時に行い、アーカイブが先に完了する | レビューの新規投稿は拒否される。一般利用者には「見つかりません」と表示される |
| レビュー投稿とアーカイブを同時に行い、レビュー投稿が先に完了する | 投稿されたレビューを残したままアーカイブされる |
| アーカイブされた版のレビューを更新・削除する | 更新・削除できない。一般利用者には「見つかりません」と表示される |
| レビューの更新とアーカイブを同時に行い、アーカイブが先に完了する | 更新は拒否され、レビューは変わらない。一般利用者には「見つかりません」と表示される |
| 同じレビューを同時に2回削除する | 先の削除だけが成功し、後の削除は「見つかりません」になる（エラーにはならない） |
| アーカイブ済みの版を、もう一度アーカイブする | エラーになり、履歴は追加されない |
| アーカイブされていない版を解除する | エラーになり、履歴は追加されない |
| レビューや後続版から参照されている版を削除する | 拒否される。必要ならアーカイブする |
| どこからも参照されない版を削除する | 削除でき、その版のアーカイブ履歴も一緒に削除される |
| Phase 2 で、同じユーザーが同じ処方版に2件目のレビューを投稿する | 登録できない。別の濃度や処方版には投稿できる |

## インデックス設計

| インデックス | 対象 | 意図 |
| :--- | :--- | :--- |
| PK（自動） | brands(id), brand_previous_names(id), fragrances(id), fragrance_concentrations(id), fragrance_versions(id), reviews(id), fragrance_version_archive_events(id) | B+Tree。主キー参照用 |
| FK インデックスの案 | brand_previous_names(brand_id), fragrances(brand_id), fragrance_concentrations(fragrance_id), fragrance_versions(fragrance_concentration_id), reviews(fragrance_version_id), fragrance_version_archive_events(fragrance_version_id) | PostgreSQL は FK に自動でインデックスを作らない。関連する旧名称・香水・濃度・版・レビュー・履歴の取得に向けて検討する |
| ユニーク（式インデックス） | fragrances(brand_id, 正規化した name) | 同じブランドの同名の香水を 1 件にまとめる。比較は「名前の比較（重複判定）」に従う |
| ユニーク（部分インデックス） | fragrance_concentrations(fragrance_id, concentration)、fragrance_concentrations(fragrance_id, 正規化した other_concentration_name) | 同じ香水の同じ濃度、同じ名前の `Other` を 1 つにする。対象の行は `WHERE` で絞る |

- 一覧取得の `ORDER BY created_at DESC` が遅くなった場合、`reviews(fragrance_version_id, created_at DESC)` の複合インデックスを Phase 2 の SQL チューニング（10 万件検証）で計測して判断する

## 未決事項

- 処方版の前後関係について、公開前に DB のトリガーでの循環の検証を追加するか
- 管理者向け認証・認可の具体的な方法（公開前に導入する）
- ブランドの旧名称の検索方法（部分一致を使うかなど。検索機能は Phase 2 で実装）
- 名前の比較で、全角空白を空白として扱うか
- 版の削除の API を作るときに、レビューの更新・削除とロックの順番（今は「レビュー → 処方版」）をそろえるか
- レビューの投稿・更新・削除とアーカイブの順番付けのうち、ロック待ち時間の上限と、待ちきれなかった場合の扱い（今は Npgsql のコマンドタイムアウト 30 秒で 500。アーカイブの API を作るときに決める）

## 正規化について

- 第 3 正規形を基本とする
- 現時点で非正規化すべき集計値（平均評価など）は持たない。Phase 3 の集計機能で「都度計算 vs 非正規化 vs 非同期集計」を比較検討する（ADR 候補）

## マイグレーション運用

- EF Core マイグレーションで管理し、SQL をリポジトリでレビュー可能な形にする
- 本番適用の方式（expand/contract 等）は Phase 3 の ADR-0011 で決定
