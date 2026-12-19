using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Repositories;
using PerfumeReview.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PerfumeReview");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("接続文字列 'PerfumeReview' が設定されていません。");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());

// Controller を使えるようにする
builder.Services.AddControllers();

// レビューの Repository と Service（リクエストごとに1つ作る。AppDbContext と同じ寿命）
builder.Services.AddScoped<IReviewRepository, ReviewRepository>();
builder.Services.AddScoped<ReviewService>();

builder.Services.AddOpenApi();

// エラーの本文を Problem Details（RFC 9457）の JSON で作る部品を登録する
builder.Services.AddProblemDetails();

var app = builder.Build();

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
