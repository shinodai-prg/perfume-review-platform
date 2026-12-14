namespace PerfumeReview.Api.Domain;

public class FragranceVersionArchiveEvent
{
    // 履歴の ID
    public long Id { get; set; }

    // 操作対象の処方版の ID
    public long FragranceVersionId { get; set; }

    // アーカイブしたか、解除したか
    public ArchiveAction Action { get; set; }

    // 操作の理由（任意）
    public string? Reason { get; set; }

    // 操作日時
    public DateTime OccurredAt { get; set; }

    // 操作対象の処方版
    public FragranceVersion FragranceVersion { get; set; } = null!;
}
