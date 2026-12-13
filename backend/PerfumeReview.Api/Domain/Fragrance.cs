namespace PerfumeReview.Api.Domain;

public class Fragrance : IHasTimestamps
{
    // 香水ID
    public long Id { get; set; }

    // ブランドID
    public long BrandId { get; set; }

    // 香水名
    public string Name { get; set; } = null!;

    // 発売年
    public int? ReleaseYear { get; set; }

    // 作成日時
    public DateTime CreatedAt { get; set; }

    // 更新日時
    public DateTime UpdatedAt { get; set; }

    // この香水のブランド
    public Brand Brand { get; set; } = null!;

    // この香水の濃度の管理単位の一覧
    public List<FragranceConcentration> Concentrations { get; set; } = [];
}
