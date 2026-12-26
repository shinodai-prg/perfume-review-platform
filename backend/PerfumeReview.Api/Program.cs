using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;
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
builder.Services.AddScoped<UserService>();

// パスワードのハッシュ化の方式（ADR0005）。Service は IPasswordHasher<User> だけを知っているので、
// 別の方式（Argon2 など）に乗り換えるときは、ここの実装のクラスを差し替える
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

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

// Controller の [HttpGet(...)] の URL を受け付ける
app.MapControllers();

app.Run();
