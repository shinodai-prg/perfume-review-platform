using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PerfumeReview");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("接続文字列 'PerfumeReview' が設定されていません。");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());

builder.Services.AddOpenApi();

var app = builder.Build();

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

app.Run();
