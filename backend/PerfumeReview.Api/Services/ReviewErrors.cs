using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Services;

// レビューまわりの想定内の失敗の一覧
public static class ReviewErrors
{
    // レビューが存在しない、またはレビューの処方版がアーカイブ済み（両者は区別しない）
    public static readonly Error ReviewNotFound =
        new("review_not_found", "レビューが見つかりません。", ErrorType.NotFound);

    // 処方版が存在しない、またはアーカイブ済み（両者は区別しない）
    public static readonly Error FragranceVersionNotFound =
        new("fragrance_version_not_found", "処方版が見つかりません。", ErrorType.NotFound);
}
