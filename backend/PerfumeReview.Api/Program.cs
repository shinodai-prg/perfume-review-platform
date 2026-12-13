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
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.Run();
