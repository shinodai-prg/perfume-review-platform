namespace PerfumeReview.Api.Domain;

public class FragranceConcentration
{
    // 濃度の管理単位のID
    public long Id { get; set; }

    // 香水ID
    public long FragranceId { get; set; }

    // 濃度
    public Concentration Concentration { get; set; }

    // Otherの具体的な濃度名
    public string? OtherConcentrationName { get; set; }

    // 廃盤状態
    public bool? IsDiscontinued { get; set; }

    // この管理単位が属する香水
    public Fragrance Fragrance { get; set; } = null!;
}
