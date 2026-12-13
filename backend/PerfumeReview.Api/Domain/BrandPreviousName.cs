namespace PerfumeReview.Api.Domain;

public class BrandPreviousName
{
    // 旧名称のブランドID
    public long Id { get; set; }

    // ブランドID
    public long BrandId { get; set; }

    // 旧ブランド名
    public string Name { get; set; } = null!;

    // 使用開始年
    public int? UsedFromYear { get; set; }

    // 使用終了年
    public int? UsedUntilYear { get; set; }

    // このブランド名が属するブランド
    public Brand Brand { get; set; } = null!;
}
