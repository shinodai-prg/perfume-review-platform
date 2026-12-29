namespace PerfumeReview.Api.Domain;

// 発行した Refresh Token の記録（ADR0006）。
// トークンそのものは保存せず、SHA-256 のハッシュだけを持つ。
// 使い終わった行も消さずに revoked_at を入れて残し、使い回しの検知に使う
public class RefreshToken
{
    // Refresh Token のID
    public long Id { get; set; }

    // 誰の Refresh Token か
    public long UserId { get; set; }

    // 系列のID。ログインのときに作り、更新しても引き継ぐ。使い回しを検知したら、同じ系列をまとめて止める
    public Guid FamilyId { get; set; }

    // トークンの SHA-256（32バイト）。届いたトークンをハッシュにして、この値で探す
    public byte[] TokenHash { get; set; } = null!;

    // このトークンの有効期限。発行した時から7日。ただし FamilyExpiresAt を超えない
    public DateTime ExpiresAt { get; set; }

    // 系列の有効期限。系列で最初のログインから30日。更新しても延びない（あとから変わらない値なので、各行に写す）
    public DateTime FamilyExpiresAt { get; set; }

    // 使えなくした日時。null なら使える
    public DateTime? RevokedAt { get; set; }

    // 作成日時。期限の計算と同じ時刻にそろえるため、IHasTimestamps ではなく Service が TimeProvider の時刻で入れる
    public DateTime CreatedAt { get; set; }
}
