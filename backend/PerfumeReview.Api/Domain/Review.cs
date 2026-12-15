namespace PerfumeReview.Api.Domain;

public class Review : IHasTimestamps
{
    // レビューのID
    public long Id { get; set; }

    // 処方版のID
    public long FragranceVersionId { get; set; }

    // 評価（1〜5）
    public short Rating { get; set; }

    // レビュー本文
    public string Comment { get; set; } = null!;

    // 投稿者名（Phase1 の暫定）
    public string ReviewerName { get; set; } = null!;

    // 作成日時
    public DateTime CreatedAt { get; set; }

    // 更新日時
    public DateTime UpdatedAt { get; set; }

    // このレビューの対象の処方版
    public FragranceVersion FragranceVersion { get; set; } = null!;
}
