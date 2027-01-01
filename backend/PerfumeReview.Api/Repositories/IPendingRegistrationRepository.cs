using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// 確認前の登録の読み書きの約束。Service はこのインターフェースだけに依存する
public interface IPendingRegistrationRepository
{
    // 同じメールアドレス（大文字小文字の違いを含む）の行があれば上書きし、なければ作る（upsert）。
    // 上書きすると試した回数は0に戻り、古いコードは使えなくなる。
    // 同時に呼ばれても、DB の一意インデックス（lower(email)）が1行にそろえる
    public Task UpsertAsync(PendingRegistration registration);

    // メールアドレスで1件取得する。大文字小文字の違いは同じとみなす。見つからなければ null
    public Task<PendingRegistration?> FindByEmailAsync(string email);

    // 試した回数を1増やす。すでに上限（maxAttempts）に達していたら何もせず false を返す。
    // 間に新しい登録で上書きされていたら（コードのハッシュが変わっていたら）、それも false
    public Task<bool> TryUseAttemptAsync(PendingRegistration registration, int maxAttempts);

    // 確認前の行を消して、user を追加する。2つは1つのトランザクションで行う。
    // 行がもう無いか上書きされていた（同じコードで同時に確認された、など）、
    // または同じメールアドレスのユーザーがすでにいたら、何もせず false を返す（user に DB が振ったIDが入るのは true のときだけ）
    public Task<bool> CompleteAsync(PendingRegistration registration, User user);
}
