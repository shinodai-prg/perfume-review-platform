namespace PerfumeReview.Api.Domain;

// 確認が済む前の登録（ADR0008）。確認コードを入力してもらうまで、ここに置く。
// users とは別のテーブルにするので、他人が先に登録だけしておいても（先回り登録）、本人の登録は止まらない。
// 1つのメールアドレスに1行だけ。新しく登録が来たら上書きするので、使えるコードはいつも1つ。
// パスワードと表示名は、コードを入力するときに初めて受け取るので、ここには持たない
public class PendingRegistration
{
    // 確認前の登録のID
    public long Id { get; set; }

    // メールアドレス。入力されたまま保存し、大文字小文字の違いは DB の一意インデックス（lower(email)）が同じとみなす
    public string Email { get; set; } = null!;

    // 確認コードの HMAC-SHA256（32バイト）。コードそのものは保存しない。
    // 6桁のコードは100万通りしかないので、ただの SHA-256 だと DB が漏れたときに全部試されてしまう。
    // サーバーだけが持つ鍵を混ぜておけば、鍵も盗まれない限り試せない
    public byte[] CodeHash { get; set; } = null!;

    // このコードを試した回数。コードを比べる前に数える（同時にたくさん送られても、上限を超えて試させないため）。
    // 上限（5回）に達したら、このコードはもう使えない
    public int AttemptCount { get; set; }

    // コードの有効期限（作ってから10分）
    public DateTime ExpiresAt { get; set; }

    // このコードを作った日時。期限の計算と同じ時刻にそろえるため、IHasTimestamps ではなく Service が TimeProvider の時刻で入れる
    public DateTime CreatedAt { get; set; }
}
