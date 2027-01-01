using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PerfumeReview.Api.Auth;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Email;
using PerfumeReview.Api.Repositories;
using PerfumeReview.Api.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ログを出す側を、標準のプロバイダーから Serilog に差し替える。
// 書く側（ILogger<T>）はそのままなので、Controller や Service は変えなくてよい。
// 設定（レベル、出力先、形式）は環境ごとに切り替えられるように、appsettings.json の "Serilog" セクションから読む
builder.Services.AddSerilog(configuration => configuration
    .ReadFrom.Configuration(builder.Configuration));

var connectionString = builder.Configuration.GetConnectionString("PerfumeReview");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("接続文字列 'PerfumeReview' が設定されていません。");
}

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

    // 開発環境だけ、マイグレーションの適用後に、レビューを試すためのマスタデータを入れる。
    // テスト（Testing 環境）は各テストが自分でデータを用意するので、ここでは入れない
    if (builder.Environment.IsDevelopment())
    {
        options.UseSeeding((context, _) => DevelopmentDataSeeder.Seed(context))
               .UseAsyncSeeding((context, _, cancellationToken) =>
                   DevelopmentDataSeeder.SeedAsync(context, cancellationToken));
    }
});

// Controller を使えるようにする
builder.Services.AddControllers();

// レビューの Repository と Service（リクエストごとに1つ作る。AppDbContext と同じ寿命）
builder.Services.AddScoped<IReviewRepository, ReviewRepository>();
builder.Services.AddScoped<ReviewService>();

// ブランドの Repository と Service（寿命はレビューと同じ）
builder.Services.AddScoped<IBrandRepository, BrandRepository>();
builder.Services.AddScoped<BrandService>();

// ユーザーの Repository と Service（寿命はレビューと同じ）
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IPendingRegistrationRepository, PendingRegistrationRepository>();
builder.Services.AddScoped<UserService>();

// パスワードのハッシュ化の方式（ADR0005）。Service は IPasswordHasher<User> だけを知っているので、
// 別の方式（Argon2 など）に乗り換えるときは、ここの実装のクラスを差し替える
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// JWT の設定（ADR0005）。署名の鍵は秘密なので、appsettings.json ではなく User Secrets / 環境変数から渡す。
// 接続文字列と同じく Build() の前に読むので、テストは UseSetting で差し替える
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

// 鍵が無い・短いまま起動すると、推測しやすい鍵で署名することになるので、起動を止める
if (Encoding.UTF8.GetByteCount(jwtOptions.SigningKey) < JwtOptions.MinSigningKeyBytes)
{
    throw new InvalidOperationException(
        $"JWT の署名の鍵 'Jwt:SigningKey' が設定されていないか、{JwtOptions.MinSigningKeyBytes}バイトより短いです。");
}

builder.Services.Configure<JwtOptions>(jwtSection);

// 今の時刻を取る部品。Access Token の発行時刻と有効期限に使う
builder.Services.AddSingleton(TimeProvider.System);

// Access Token の発行（状態を持たないので、アプリ全体で1つ）
builder.Services.AddSingleton<AccessTokenIssuer>();

// Refresh Token の有効期限の設定と、文字列の作成・ハッシュ化（ADR0006）。秘密の値は無いので appsettings.json に書く
builder.Services.Configure<RefreshTokenOptions>(builder.Configuration.GetSection(RefreshTokenOptions.SectionName));
builder.Services.AddSingleton<RefreshTokenGenerator>();

// 確認コードの有効期限・試せる回数と、コードの作成・ハッシュ化（ADR0008）。
// HMAC の鍵は秘密なので、JWT の鍵と同じく User Secrets / 環境変数から渡す。
// 鍵が無い・短いまま起動すると、DB が漏れたときにコードを総当たりで当てられてしまうので、起動の時点で止める
builder.Services.AddOptions<VerificationCodeOptions>()
    .Bind(builder.Configuration.GetSection(VerificationCodeOptions.SectionName))
    .Validate(options => Encoding.UTF8.GetByteCount(options.HmacKey) >= VerificationCodeOptions.MinHmacKeyBytes,
        $"確認コードの HMAC の鍵 '{VerificationCodeOptions.SectionName}:HmacKey' が設定されていないか、{VerificationCodeOptions.MinHmacKeyBytes}バイトより短いです。")
    .ValidateOnStart();
builder.Services.AddSingleton<VerificationCodeGenerator>();

// 漏えい済みパスワードの照合（ADR0007）。HttpClient は自分で new せず、AddHttpClient で作ってもらう。
// 接続を使い回しつつ、DNS の変化にも追いつけるように、HttpClientFactory が中身（ハンドラー）の寿命を管理する
builder.Services.AddHttpClient<IBreachedPasswordChecker, HibpPasswordChecker>(client =>
{
    client.BaseAddress = new Uri("https://api.pwnedpasswords.com/");
    // 応答しないとみなすまでの時間。既定の100秒だと、HIBP の障害のときに登録が100秒止まってしまう。
    // ふだんの応答には十分で、待たせすぎない3秒にする（ADR0007）。過ぎたら照合を飛ばして登録を続ける（fail-open）
    client.Timeout = TimeSpan.FromSeconds(3);
    // HttpClient は User-Agent を付けずに送るので、アプリ名とバージョンを名乗る（HIBP の勧め。ADR0007）。
    // 連絡先などは入れない
    client.DefaultRequestHeaders.UserAgent.ParseAdd("PerfumeReview/1.0");
})
// HttpClientFactory は、送ったリクエストの URL を自動でログに出す。この URL にはパスワードの SHA-1 の先頭5文字が入る。
// ログと DB の両方が漏れると、速い SHA-1 で候補を約100万分の1に絞ってから、遅い PBKDF2 を試せてしまう。
// 設定ファイルで出し直されないように、コードでこの HttpClient のログを止める（ADR0007）。
// 照合できなかったときは、UserService が警告のログを残す
.RemoveAllLoggers();

// メールの送信（ADR0008）。送り先の設定は appsettings.json の "Smtp" セクションから読む。
// 送り先が無いまま起動すると、登録のたびに送信で失敗するので、起動の時点で止める
builder.Services.AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection(SmtpOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.Host) && !string.IsNullOrWhiteSpace(options.FromAddress),
        $"メールの送り先 '{SmtpOptions.SectionName}:Host' か、送信元 '{SmtpOptions.SectionName}:FromAddress' が設定されていません。")
    .ValidateOnStart();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

// リクエストの Authorization: Bearer <トークン> を検証して、ログインしている人（ClaimsPrincipal）を作る
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // クレームの名前を、.NET 独自の長い名前（ClaimTypes.NameIdentifier など）に置き換えない。
        // sub を sub のまま読めるようにする
        options.MapInboundClaims = false;

        // トークンの検証のルール。発行する側（AccessTokenIssuer）と同じ値で確かめる
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            // 鍵は AccessTokenIssuer と同じく UTF-8 でバイトにする（変換が違うと、正しいトークンも通らない）
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            // HS256 以外の alg のトークンは拒否する（alg: none の署名なしのトークンを通さないため）
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            // 時計のずれを許す幅。既定の5分だと、15分の期限のトークンが20分使えてしまうので、30秒にする（ADR0005）
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

// [Authorize] で、ログインしている人だけに API を使わせる
builder.Services.AddAuthorization();

builder.Services.AddOpenApi();

// エラーの本文を Problem Details（RFC 9457）の JSON で作る部品を登録する。
// 返す直前に、機械が読むためのエラーコード（code）を拡張フィールドに付ける
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        // ルートに合わない URL は、エンドポイントが見つからないまま404になる
        var hasEndpoint = context.HttpContext.GetEndpoint() != null;

        // 仕組みが出すエラーには、種類だけのコードを付ける
        string? code = context.ProblemDetails.Status switch
        {
            StatusCodes.Status400BadRequest => "validation_failed",
            // トークンが無い・正しくないときの401（[Authorize] が返す）。ログインの失敗は、この後で Controller が上書きする
            StatusCodes.Status401Unauthorized => "unauthorized",
            StatusCodes.Status404NotFound when !hasEndpoint => "route_not_found",
            // 業務の理由を付けずに返した404（NotFound() など）。業務のエラーは、この後で Controller が上書きする
            StatusCodes.Status404NotFound => "not_found",
            StatusCodes.Status500InternalServerError => "internal_error",
            _ => null,
        };

        // このフックは Problem Details を作る途中で呼ばれるので、ここで付けるのは種類だけのコード。
        // 業務の理由ごとのコードは、作った後で Controller の ToProblem が上書きする
        if (code != null)
        {
            context.ProblemDetails.Extensions.TryAdd("code", code);
        }

        // 既定の traceId は W3C の traceparent の形（00-TraceId-SpanId-フラグ）で、ログの TraceId（32桁）と形が違う。
        // お問い合わせで受け取った値をそのままログで検索できるように、TraceId だけに上書きする。
        // 万一 Activity が無いとき（ふつうはリクエストごとに作られている）は、既定の値をそのまま残す
        var activity = Activity.Current;
        if (activity != null)
        {
            context.ProblemDetails.Extensions["traceId"] = activity.TraceId.ToHexString();
        }
    };
});

var app = builder.Build();

// 開発環境だけ、起動時に未適用のマイグレーションを適用する（docker compose up の1コマンドでテーブルまでそろえるため）。
// 本番では複数台が同時に適用したり、アプリに強い DB 権限が要ったりするので使わない（本番の適用方法は M9 で決める）
if (app.Environment.IsDevelopment())
{
    // AppDbContext はリクエストごとの寿命（Scoped）なので、リクエストの外では自分でスコープを作って取り出す
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

// 後ろで起きた例外を受け止めて、500 の Problem Details を返す。
// 後ろで起きたことしか扱えないので、パイプラインの先頭に置く
app.UseExceptionHandler();

// 本文の空のエラー（ルートに合わない URL の404など）に、Problem Details の本文を付ける
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // API の定義（JSON）を /openapi/v1.json で公開する
    app.MapOpenApi();

    // その定義を読み込んで、操作できる画面を /swagger に出す（開発環境だけ）
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "v1");
    });
}

app.UseHttpsRedirection();

// トークンを検証して、ログインしている人を決める → その人に API を使わせてよいかを決める（この順番で置く）
app.UseAuthentication();
app.UseAuthorization();

// Controller の [HttpGet(...)] の URL を受け付ける
app.MapControllers();

app.Run();
