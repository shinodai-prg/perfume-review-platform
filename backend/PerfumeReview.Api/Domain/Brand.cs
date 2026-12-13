namespace PerfumeReview.Api.Domain;

public class Brand
{
    // ブランドID
    public long Id { get; set; }

    // ブランド名
    public string Name { get; set; } = null!;

    // このブランドの旧名称の一覧
    public List<BrandPreviousName> PreviousNames { get; set; } = [];

    // このブランドの香水の一覧
    public List<Fragrance> Fragrances { get; set; } = [];
}
