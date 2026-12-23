using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Services;

// ブランドまわりの想定内の失敗の一覧
public static class BrandErrors
{
    // ブランドが存在しない
    public static readonly Error BrandNotFound =
        new("brand_not_found", "ブランドが見つかりません。", ErrorType.NotFound);

    // 同じ名前のブランドがすでにある（大文字小文字と、前後・連続した空白の違いは同じ名前とみなす）
    public static readonly Error BrandNameDuplicated =
        new("brand_name_duplicated", "同じ名前のブランドがすでに登録されています。", ErrorType.Conflict);
}
