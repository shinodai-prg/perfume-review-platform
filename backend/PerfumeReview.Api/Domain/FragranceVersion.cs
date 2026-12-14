namespace PerfumeReview.Api.Domain;

public class FragranceVersion
{
    // 処方版の ID
    public long Id { get; set; }

    // 濃度の管理単位の ID
    public long FragranceConcentrationId { get; set; }

    // 最初の処方か（true / false / 不明は null）
    public bool? IsInitial { get; set; }

    // 処方変更年（不明・最初の処方は null）
    public int? ReformulationYear { get; set; }

    // 版を見分ける補足
    public string? Description { get; set; }

    // 直前の版の ID（不明・未登録なら null）
    public long? PreviousVersionId { get; set; }

    // アーカイブ中か
    public bool IsArchived { get; set; }

    // この版が属する濃度の管理単位
    public FragranceConcentration FragranceConcentration { get; set; } = null!;
}
