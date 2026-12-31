using Microsoft.AspNetCore.Identity;
using PerfumeReview.Api.Auth;
using PerfumeReview.Api.Common;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.Services;

// ユーザーの業務ルールを扱う。DB には IUserRepository を通してだけアクセスする。
// 想定内の失敗（登録済みなど）は Result で返し、HTTP でどう表すかは Controller に任せる。
// こうしておくと、登録済みのときの応答を変える（ADR0005）ときも、変わるのは Controller だけになる
public class UserService
{
    private readonly IUserRepository _repository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly AccessTokenIssuer _tokenIssuer;
    private readonly RefreshTokenGenerator _refreshTokenGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly IBreachedPasswordChecker _breachedPasswordChecker;
    private readonly ILogger<UserService> _logger;

    // 未登録のメールアドレスでも、パスワードの検証と同じ時間をかけるためのダミーのハッシュ（タイミング攻撃の対策）。
    // 今の設定（反復回数など）で作らないと時間がそろわないので、コードに貼らず、最初に要ったときに1回だけ作る。
    // UserService はリクエストごとに作られるので、使い回せるように static にする
    private static string? _dummyPasswordHash;

    private string DummyPasswordHash
        => _dummyPasswordHash ??= _passwordHasher.HashPassword(new User(), "dummy-password-for-timing");

    // ハッシュ化の方式はインターフェース越しに受け取る。方式を乗り換えるときは、Program.cs の登録を差し替える。
    // 今の時刻は TimeProvider から取る（Refresh Token の有効期限の計算に使う。AccessTokenIssuer と同じ）。
    // 漏えい済みパスワードの照合もインターフェース越しに受け取る（テストでは HIBP を呼ばない偽物に差し替える）
    public UserService(
        IUserRepository repository,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher<User> passwordHasher,
        AccessTokenIssuer tokenIssuer,
        RefreshTokenGenerator refreshTokenGenerator,
        TimeProvider timeProvider,
        IBreachedPasswordChecker breachedPasswordChecker,
        ILogger<UserService> logger)
    {
        _repository = repository;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _tokenIssuer = tokenIssuer;
        _refreshTokenGenerator = refreshTokenGenerator;
        _timeProvider = timeProvider;
        _breachedPasswordChecker = breachedPasswordChecker;
        _logger = logger;
    }

    // ユーザーを登録する。漏えい済みのパスワードなら PasswordBreached、
    // 同じメールアドレスのユーザーがすでにいれば EmailDuplicated
    public async Task<Result<UserResponse>> RegisterAsync(RegisterUserRequest request)
    {
        // 漏えい済みパスワードの一覧と照合する（ADR0007）。
        // ハッシュ化（わざと遅い計算）や DB への保存より先に行い、断るなら無駄な処理をしない
        var breachCheck = await _breachedPasswordChecker.CheckAsync(request.Password);

        if (breachCheck == BreachCheckResult.Breached)
        {
            return Result<UserResponse>.Failure(UserErrors.PasswordBreached);
        }

        // HIBP が応答しなかった。HIBP の障害で登録を止めたくないので、照合を飛ばして登録を続ける（fail-open）。
        // 照合しないまま登録した件数を後から追えるように、警告を残す。
        // ログに出してよいもの（ADR0004 の許可リスト）に沿って、メールアドレスやパスワードは書かない
        if (breachCheck == BreachCheckResult.Unavailable)
        {
            _logger.LogWarning("漏えい済みパスワードの照合先（HIBP）が応答しなかったため、照合を飛ばして登録を続けます。");
        }

        // NotBreached と Unavailable は、このまま下の登録へ進む

        // 受け取った内容から、保存するエンティティを作る（IDは設定しない）
        var user = new User { Email = request.Email, DisplayName = request.DisplayName };

        // パスワードをハッシュ化して入れる。平文のパスワードは User に入れず、どこにも保存しない。
        // HashPassword が User を受け取るのは、ユーザーごとに方式を変える実装にも差し替えられるようにするため
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        // 同じメールアドレスのユーザーがいれば追加されない
        if (!await _repository.AddIfEmailNotDuplicatedAsync(user))
        {
            return Result<UserResponse>.Failure(UserErrors.EmailDuplicated);
        }

        // 追加後の user には、DB が振ったIDが入っている
        return Result<UserResponse>.Success(ToResponse(user));
    }

    // メールアドレスとパスワードを確かめて、Access Token と、新しい系列の Refresh Token を発行する。
    // メールアドレスとパスワードのどちらが違っても InvalidCredentials（どちらが違ったかは区別しない）
    public async Task<Result<TokenResponse>> LoginAsync(LoginRequest request)
    {
        var user = await _repository.FindByEmailAsync(request.Email);

        if (user == null)
        {
            // user が見つからないときも、ダミーのハッシュで検証して時間をそろえる。
            // 呼ばないと応答が速くなり、その差でメールアドレスが登録されているかどうかがばれてしまう（タイミング攻撃）
            _passwordHasher.VerifyHashedPassword(new User(), DummyPasswordHash, request.Password);
            return Result<TokenResponse>.Failure(UserErrors.InvalidCredentials);
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidCredentials);
        }

        // パスワードは合っているが、ハッシュの方式や回数が古い。
        // 平文のパスワードが手に入るのはログインのときだけなので、ここで今の方式で作り直す
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var newHash = _passwordHasher.HashPassword(user, request.Password);
            await _repository.UpdatePasswordHashAsync(user, newHash);
        }

        // ログインのたびに、新しい系列を始める（ADR0006）。
        // 系列の有効期限（30日）はここで決まり、更新しても延びない
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var refreshToken = _refreshTokenGenerator.Generate();
        await _refreshTokenRepository.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            FamilyId = Guid.NewGuid(),
            TokenHash = _refreshTokenGenerator.Hash(refreshToken),
            ExpiresAt = now + _refreshTokenGenerator.Lifetime,
            FamilyExpiresAt = now + _refreshTokenGenerator.FamilyLifetime,
            CreatedAt = now,
        });

        return Result<TokenResponse>.Success(ToTokenResponse(user.Id, refreshToken));
    }

    // Refresh Token を確かめて、新しい Access Token と Refresh Token を返す（ローテーション。ADR0006）。
    // 見つからない・使えなくなっている・期限が切れているときは InvalidRefreshToken。
    // 使用済みのトークンが届いたら、盗まれたとみなしてその系列をまとめて止める（使い回しの検知）
    public async Task<Result<TokenResponse>> RefreshAsync(RefreshRequest request)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // DB にはハッシュしか無いので、届いたトークンも同じ方法でハッシュにしてから探す
        var used = await _refreshTokenRepository.FindByHashAsync(_refreshTokenGenerator.Hash(request.RefreshToken));

        // 3つの失敗は、どれも同じ InvalidRefreshToken で返す。
        // 理由をクライアントに教えると、攻撃者に「使い回しがばれた」と知らせてしまうため
        if (used == null)
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidRefreshToken);
        }

        // 使用済みのトークンが届いた。正しいユーザーは更新のたびに新しいトークンへ乗り換えるので、
        // 誰かがコピーを持っている（盗まれた）証拠になる。送ってきたのが正しいユーザーか攻撃者か分からないので、
        // 同じ系列のまだ使えるトークンも止めて、両方を締め出す（正しいユーザーは再ログインで戻れる）。
        // 期限が切れていても盗まれた証拠であることは変わらないので、期限切れより先に判定する
        if (used.RevokedAt != null)
        {
            await _refreshTokenRepository.RevokeFamilyAsync(used.FamilyId, now);
            return Result<TokenResponse>.Failure(UserErrors.InvalidRefreshToken);
        }

        if (used.ExpiresAt <= now)
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidRefreshToken);
        }

        // 新しいトークンを作る。ここでは作るだけで、まだ保存しない。
        // 保存は次の RotateAsync で、古いトークンを使えなくするのと1つのトランザクションでまとめて行う
        var refreshToken = _refreshTokenGenerator.Generate();
        var slidingExpiresAt = now + _refreshTokenGenerator.Lifetime;
        var next = new RefreshToken
        {
            // 持ち主と系列は、使われたトークンから引き継ぐ
            UserId = used.UserId,
            FamilyId = used.FamilyId,
            TokenHash = _refreshTokenGenerator.Hash(refreshToken),
            // 「今から7日」と「系列の有効期限」の早いほう。系列の上限は越えない
            ExpiresAt = slidingExpiresAt < used.FamilyExpiresAt ? slidingExpiresAt : used.FamilyExpiresAt,
            // 系列の有効期限は、ログインのときに決めた値のまま延ばさない
            FamilyExpiresAt = used.FamilyExpiresAt,
            CreatedAt = now,
        };

        // 古いトークンを使えなくして、新しいトークンを保存する。
        // false は、確かめた後に別のリクエストが先に同じトークンを使ったということ（同時に更新されたとき）。
        // ここで止めないと、1本のトークンから有効なトークンが2本できてしまう。
        // 同じトークンが2回使われたことは上の「使用済み」と変わらないので、こちらでも系列を止める。
        // 正しいクライアントの二重送信でも再ログインになるが、猶予期間は今は設けない（ADR0006）
        if (!await _refreshTokenRepository.RotateAsync(used, next, now))
        {
            await _refreshTokenRepository.RevokeFamilyAsync(used.FamilyId, now);
            return Result<TokenResponse>.Failure(UserErrors.InvalidRefreshToken);
        }

        return Result<TokenResponse>.Success(ToTokenResponse(used.UserId, refreshToken));
    }

    // ログアウト。届いた Refresh Token の系列を止める（ADR0006）。
    // 見つからなくても、使用済みや期限切れでも失敗にしない（何回呼んでも結果が同じ）ので、Result は返さない。
    // Access Token は止めないので、有効期限（最大15分）までは使える
    public async Task LogoutAsync(LogoutRequest request)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var token = await _refreshTokenRepository.FindByHashAsync(_refreshTokenGenerator.Hash(request.RefreshToken));

        // 見つからなければ、止めるものが無いので何もしない（失敗にはしない）
        if (token == null)
        {
            return;
        }

        // RefreshAsync と違い、使用済みや期限切れでも系列を止める。
        // 手元に古いトークンしか残っていなくても、その系列からログアウトできるようにするため
        await _refreshTokenRepository.RevokeFamilyAsync(token.FamilyId, now);
    }

    // ID でユーザーの情報を取得する。存在しなければ UserNotFound
    public async Task<Result<UserResponse>> FindByIdAsync(long id)
    {
        var user = await _repository.FindByIdAsync(id);

        if (user == null)
        {
            return Result<UserResponse>.Failure(UserErrors.UserNotFound);
        }

        return Result<UserResponse>.Success(ToResponse(user));
    }

    // Access Token を発行して、受け取った Refresh Token と一緒に返す形にする（ログインと更新で同じ形）
    private TokenResponse ToTokenResponse(long userId, string refreshToken)
    {
        var accessToken = _tokenIssuer.Issue(userId);
        var expiresIn = (int)_tokenIssuer.Lifetime.TotalSeconds;
        return new TokenResponse(accessToken, "Bearer", expiresIn, refreshToken);
    }

    // エンティティを DTO に変換する（パスワードのハッシュは含めない）
    private static UserResponse ToResponse(User user)
        => new UserResponse(user.Id, user.Email, user.DisplayName);
}
