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

    // 未登録のメールアドレスでも、パスワードの検証と同じ時間をかけるためのダミーのハッシュ（タイミング攻撃の対策）。
    // 今の設定（反復回数など）で作らないと時間がそろわないので、コードに貼らず、最初に要ったときに1回だけ作る。
    // UserService はリクエストごとに作られるので、使い回せるように static にする
    private static string? _dummyPasswordHash;

    private string DummyPasswordHash
        => _dummyPasswordHash ??= _passwordHasher.HashPassword(new User(), "dummy-password-for-timing");

    // ハッシュ化の方式はインターフェース越しに受け取る。方式を乗り換えるときは、Program.cs の登録を差し替える。
    // 今の時刻は TimeProvider から取る（Refresh Token の有効期限の計算に使う。AccessTokenIssuer と同じ）
    public UserService(
        IUserRepository repository,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher<User> passwordHasher,
        AccessTokenIssuer tokenIssuer,
        RefreshTokenGenerator refreshTokenGenerator,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _tokenIssuer = tokenIssuer;
        _refreshTokenGenerator = refreshTokenGenerator;
        _timeProvider = timeProvider;
    }

    // ユーザーを登録する。同じメールアドレスのユーザーがすでにいれば EmailDuplicated
    public async Task<Result<UserResponse>> RegisterAsync(RegisterUserRequest request)
    {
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
    // 見つからない・使えなくなっている・期限が切れているときは InvalidRefreshToken
    public async Task<Result<TokenResponse>> RefreshAsync(RefreshRequest request)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // DB にはハッシュしか無いので、届いたトークンも同じ方法でハッシュにしてから探す
        var used = await _refreshTokenRepository.FindByHashAsync(_refreshTokenGenerator.Hash(request.RefreshToken));

        // 使い回しの検知は PR2 で足す。今は、使えなくなっているトークンもただの InvalidRefreshToken にする
        if (used == null || used.RevokedAt != null || used.ExpiresAt <= now)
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
        // ここで止めないと、1本のトークンから有効なトークンが2本できてしまう
        if (!await _refreshTokenRepository.RotateAsync(used, next, now))
        {
            return Result<TokenResponse>.Failure(UserErrors.InvalidRefreshToken);
        }

        return Result<TokenResponse>.Success(ToTokenResponse(used.UserId, refreshToken));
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
