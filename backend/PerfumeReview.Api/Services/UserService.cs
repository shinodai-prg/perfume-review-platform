using Microsoft.AspNetCore.Identity;
using PerfumeReview.Api.Auth;
using PerfumeReview.Api.Common;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Email;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.Services;

// ユーザーの業務ルールを扱う。DB には IUserRepository を通してだけアクセスする。
// 想定内の失敗（コードが違うなど）は Result で返し、HTTP でどう表すかは Controller に任せる
public class UserService
{
    private readonly IUserRepository _repository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPendingRegistrationRepository _pendingRegistrationRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly AccessTokenIssuer _tokenIssuer;
    private readonly RefreshTokenGenerator _refreshTokenGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly IBreachedPasswordChecker _breachedPasswordChecker;
    private readonly VerificationCodeGenerator _verificationCodeGenerator;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<UserService> _logger;

    // 未登録のメールアドレスでも、パスワードの検証と同じ時間をかけるためのダミーのハッシュ（タイミング攻撃の対策）。
    // 今の設定（反復回数など）で作らないと時間がそろわないので、コードに貼らず、最初に要ったときに1回だけ作る。
    // UserService はリクエストごとに作られるので、使い回せるように static にする
    private static string? _dummyPasswordHash;

    private string DummyPasswordHash
        => _dummyPasswordHash ??= _passwordHasher.HashPassword(new User(), "dummy-password-for-timing");

    // ハッシュ化の方式はインターフェース越しに受け取る。方式を乗り換えるときは、Program.cs の登録を差し替える。
    // 今の時刻は TimeProvider から取る（Refresh Token と確認コードの有効期限の計算に使う。AccessTokenIssuer と同じ）。
    // 漏えい済みパスワードの照合とメールの送信もインターフェース越しに受け取る（テストでは偽物に差し替える）
    public UserService(
        IUserRepository repository,
        IRefreshTokenRepository refreshTokenRepository,
        IPendingRegistrationRepository pendingRegistrationRepository,
        IPasswordHasher<User> passwordHasher,
        AccessTokenIssuer tokenIssuer,
        RefreshTokenGenerator refreshTokenGenerator,
        TimeProvider timeProvider,
        IBreachedPasswordChecker breachedPasswordChecker,
        VerificationCodeGenerator verificationCodeGenerator,
        IEmailSender emailSender,
        ILogger<UserService> logger)
    {
        _repository = repository;
        _refreshTokenRepository = refreshTokenRepository;
        _pendingRegistrationRepository = pendingRegistrationRepository;
        _passwordHasher = passwordHasher;
        _tokenIssuer = tokenIssuer;
        _refreshTokenGenerator = refreshTokenGenerator;
        _timeProvider = timeProvider;
        _breachedPasswordChecker = breachedPasswordChecker;
        _verificationCodeGenerator = verificationCodeGenerator;
        _emailSender = emailSender;
        _logger = logger;
    }

    // 登録の1つ目（ADR0008）。メールアドレスが未登録なら確認コードを、登録済みなら「すでに登録されています」をメールで送る。
    // どちらの場合も同じ結果（202）にするので、Result は返さない。登録済みかどうかを知れるのは、メールを読める本人だけ。
    // メールが送れなかったときは例外をそのまま外へ出す（500）。未登録でも登録済みでも同じように失敗するので、列挙には使えない
    public async Task RegisterAsync(RegisterUserRequest request)
    {
        // ステップ1：すでに登録されているか確かめる
        if (await _repository.FindByEmailAsync(request.Email) != null)
        {
            // 登録済み。確認前の登録は作らずに、知らせのメールだけ送る
            await _emailSender.SendAsync(RegistrationEmails.AlreadyRegistered(request.Email));
            return;
        }

        // ステップ2：コードを作り、ハッシュにして確認前の登録に保存する（同じメールアドレスの行があれば上書き）。
        // 有効期限は、作った時刻から数える（Refresh Token と同じく TimeProvider の時刻を使う）
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var code = _verificationCodeGenerator.Generate();
        await _pendingRegistrationRepository.UpsertAsync(new PendingRegistration
        {
            Email = request.Email,
            CodeHash = _verificationCodeGenerator.Hash(code),
            ExpiresAt = now + _verificationCodeGenerator.Lifetime,
            CreatedAt = now,
        });

        // ステップ3：コードをメールで送る。コードそのもの（ハッシュにする前の値）を外に出すのは、このメールだけ
        await _emailSender.SendAsync(
            RegistrationEmails.VerificationCode(request.Email, code, _verificationCodeGenerator.Lifetime));
    }

    // 登録の2つ目（ADR0008）。確認コードを確かめて users に行を作り、Access Token と Refresh Token を発行する。
    // 漏えい済みのパスワードなら PasswordBreached。
    // 確認前の登録が無い・期限切れ・試した回数が上限・コードが違う、はどれも InvalidVerificationCode（区別しない）
    public async Task<Result<TokenResponse>> VerifyEmailAsync(VerifyEmailRequest request)
    {
        // ステップ1：漏えい済みパスワードの一覧と照合する（ADR0007）。
        // コードを確かめる前に行い、パスワードを選び直してもらうときに、試せる回数を減らさない
        var breachCheck = await _breachedPasswordChecker.CheckAsync(request.Password);

        if (breachCheck == BreachCheckResult.Breached)
        {
            return Result<TokenResponse>.Failure(UserErrors.PasswordBreached);
        }

        // HIBP が応答しなかった。HIBP の障害で登録を止めたくないので、照合を飛ばして登録を続ける（fail-open）。
        // 照合しないまま登録した件数を後から追えるように、警告を残す。
        // ログに出してよいもの（ADR0004 の許可リスト）に沿って、メールアドレスやパスワードは書かない
        if (breachCheck == BreachCheckResult.Unavailable)
        {
            _logger.LogWarning("漏えい済みパスワードの照合先（HIBP）が応答しなかったため、照合を飛ばして登録を続けます。");
        }

        // ステップ2：確認前の登録を探し、使えるかを確かめる。
        // ここから下の失敗は、どれも同じ InvalidVerificationCode で返す（理由は UserErrors を参照）
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var pending = await _pendingRegistrationRepository.FindByEmailAsync(request.Email);

        if (pending == null || pending.ExpiresAt <= now)
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidVerificationCode);
        }

        // ステップ3：試した回数を先に数えてから、コードを比べる。
        // 比べてから「違ったら数える」にすると、同時にたくさん送られたときに、どれも数える前の回数を見て比べてしまい、
        // 上限を超えて試せる。先に条件付きの UPDATE で1回分を使い、使えなかった（上限に達していた）ら比べない
        if (!await _pendingRegistrationRepository.TryUseAttemptAsync(pending, _verificationCodeGenerator.MaxAttempts))
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidVerificationCode);
        }

        if (!_verificationCodeGenerator.Matches(request.Code, pending.CodeHash))
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidVerificationCode);
        }

        // ステップ4：ユーザーを作り、確認前の登録を消す。
        // メールアドレスは、コードを受け取った（1つ目で入力された）形で保存する。
        // パスワードのハッシュ化（わざと遅い計算）は、コードが合ってから行う
        var user = new User { Email = pending.Email, DisplayName = request.DisplayName };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        // false は、確かめた後に別のリクエストが先に同じコードで登録を済ませた、
        // または新しい登録で上書きされた（同時に来たとき）ということ
        if (!await _pendingRegistrationRepository.CompleteAsync(pending, user))
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidVerificationCode);
        }

        // ステップ5：ログイン状態にする
        var refreshToken = await StartRefreshTokenFamilyAsync(user.Id);
        return Result<TokenResponse>.Success(ToTokenResponse(user.Id, refreshToken));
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

        // ログインのたびに、新しい系列を始める（ADR0006）
        var refreshToken = await StartRefreshTokenFamilyAsync(user.Id);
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

    // 新しい系列の Refresh Token を作って保存し、クライアントに渡す文字列を返す（ログインと、登録を済ませたとき）。
    // 系列の有効期限（30日）はここで決まり、更新しても延びない（ADR0006）
    private async Task<string> StartRefreshTokenFamilyAsync(long userId)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var refreshToken = _refreshTokenGenerator.Generate();
        await _refreshTokenRepository.AddAsync(new RefreshToken
        {
            UserId = userId,
            FamilyId = Guid.NewGuid(),
            TokenHash = _refreshTokenGenerator.Hash(refreshToken),
            ExpiresAt = now + _refreshTokenGenerator.Lifetime,
            FamilyExpiresAt = now + _refreshTokenGenerator.FamilyLifetime,
            CreatedAt = now,
        });

        return refreshToken;
    }

    // Access Token を発行して、受け取った Refresh Token と一緒に返す形にする（ログイン・更新・登録で同じ形）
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
