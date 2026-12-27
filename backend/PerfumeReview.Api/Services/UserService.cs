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
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly AccessTokenIssuer _tokenIssuer;

    // 未登録のメールアドレスでも、パスワードの検証と同じ時間をかけるためのダミーのハッシュ（タイミング攻撃の対策）。
    // 今の設定（反復回数など）で作らないと時間がそろわないので、コードに貼らず、最初に要ったときに1回だけ作る。
    // UserService はリクエストごとに作られるので、使い回せるように static にする
    private static string? _dummyPasswordHash;

    private string DummyPasswordHash
        => _dummyPasswordHash ??= _passwordHasher.HashPassword(new User(), "dummy-password-for-timing");

    // ハッシュ化の方式はインターフェース越しに受け取る。方式を乗り換えるときは、Program.cs の登録を差し替える
    public UserService(IUserRepository repository, IPasswordHasher<User> passwordHasher, AccessTokenIssuer tokenIssuer)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _tokenIssuer = tokenIssuer;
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

    // メールアドレスとパスワードを確かめて、Access Token を発行する。
    // メールアドレスとパスワードのどちらが違っても InvalidCredentials（どちらが違ったかは区別しない）
    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request)
    {
        var user = await _repository.FindByEmailAsync(request.Email);

        if (user == null)
        {
            // user が見つからないときも、ダミーのハッシュで検証して時間をそろえる。
            // 呼ばないと応答が速くなり、その差でメールアドレスが登録されているかどうかがばれてしまう（タイミング攻撃）
            _passwordHasher.VerifyHashedPassword(new User(), DummyPasswordHash, request.Password);
            return Result<LoginResponse>.Failure(UserErrors.InvalidCredentials);
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return Result<LoginResponse>.Failure(UserErrors.InvalidCredentials);
        }

        // パスワードは合っているが、ハッシュの方式や回数が古い。
        // 平文のパスワードが手に入るのはログインのときだけなので、ここで今の方式で作り直す
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var newHash = _passwordHasher.HashPassword(user, request.Password);
            await _repository.UpdatePasswordHashAsync(user, newHash);
        }

        var accessToken = _tokenIssuer.Issue(user);
        var expiresIn = (int)_tokenIssuer.Lifetime.TotalSeconds;
        return Result<LoginResponse>.Success(new LoginResponse(accessToken, "Bearer", expiresIn));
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

    // エンティティを DTO に変換する（パスワードのハッシュは含めない）
    private static UserResponse ToResponse(User user)
        => new UserResponse(user.Id, user.Email, user.DisplayName);
}
