using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Services;

// ブランドまわりの想定内の失敗の一覧
public static class BrandErrors
{
    // ブランドが存在しない
    public static readonly Error BrandNotFound =
        new("brand_not_found", "ブランドが見つかりません。", ErrorType.NotFound);
}
