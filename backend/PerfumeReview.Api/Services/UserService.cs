using Microsoft.AspNetCore.Identity;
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

    // ハッシュ化の方式はインターフェース越しに受け取る。方式を乗り換えるときは、Program.cs の登録を差し替える
    public UserService(IUserRepository repository, IPasswordHasher<User> passwordHasher)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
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

    // エンティティを DTO に変換する（パスワードのハッシュは含めない）
    private static UserResponse ToResponse(User user)
        => new UserResponse(user.Id, user.Email, user.DisplayName);
}
