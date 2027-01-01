using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PerfumeReview.Api.Auth;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Email;
using Testcontainers.PostgreSql;

namespace PerfumeReview.Api.IntegrationTests;

// テスト用に API を起動する。テストクラスごとに、使い捨ての PostgreSQL コンテナを1つ起動する
public class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // 本番と同じ PostgreSQL 16 のコンテナ（ここではまだ起動しない）
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:16").Build();

    // テスト用の JWT の署名の鍵。テストクラスごとにランダムに作る（テストでトークンを自分で作るときにも使う）
    public string JwtSigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    // テスト用の確認コードの HMAC の鍵。JWT の鍵と同じく、テストクラスごとにランダムに作る
    public string VerificationCodeHmacKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    // 漏えい済みパスワードの照合の偽物。テストから、照合が呼ばれたかを確かめるときに使う
    public FakeBreachedPasswordChecker BreachedPasswordChecker { get; } = new();

    // メール送信の偽物。テストから、送ろうとしたメールを確かめるときに使う
    public FakeEmailSender EmailSender { get; } = new();

    // API を組み立てるときに呼ばれる。テスト用の設定はここで差し替える
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // 環境を Testing にする。User Secrets が読まれないので、差し替えが効かなくても開発用 DB にはつながらない
        builder.UseEnvironment("Testing");

        // 接続文字列をコンテナのものに差し替える。
        // UseSetting は、Program.cs が Build() の前に接続文字列を読む時点で反映されている
        builder.UseSetting("ConnectionStrings:PerfumeReview", _db.GetConnectionString());

        // JWT の署名の鍵も、接続文字列と同じく Build() の前に読まれるので UseSetting で渡す
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);

        // 確認コードの HMAC の鍵も、無いと起動の時点で止まる（Program.cs の ValidateOnStart）
        builder.UseSetting("VerificationCode:HmacKey", VerificationCodeHmacKey);

        // メールの送り先は、無いと起動の時点で止まる（Program.cs の ValidateOnStart）。
        // 送信は下で偽物に差し替えるので、この値に実際に送ることはない
        builder.UseSetting("Smtp:Host", "localhost");

        // 本物の HIBP を呼ばないように、照合を偽物に差し替える（どのテストクラスでも、登録すると照合が動くため）。
        // ConfigureTestServices は Program.cs の登録の後に呼ばれるので、本物の登録を消してから偽物を入れる
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBreachedPasswordChecker>();
            services.AddSingleton<IBreachedPasswordChecker>(BreachedPasswordChecker);

            // 本物の SMTP に送らないように、メール送信も偽物に差し替える（照合と同じやり方）
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);
        });
    }

    // テストクラスの最初のテストの前に1回だけ呼ばれる
    public async Task InitializeAsync()
    {
        // コンテナを起動する。Services に触れると ConfigureWebHost が呼ばれるので、必ずその前に起動する
        await _db.StartAsync();

        // AppDbContext は Scoped なので、リクエストの外ではスコープを自分で作って取り出す
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // migration を順番に全部適用する（本番と同じ手順でテーブルを作る）
        await context.Database.MigrateAsync();
    }

    // テストクラスの最後のテストの後に1回だけ呼ばれる。
    // 親クラスにも戻り値が ValueTask の DisposeAsync があるので、IAsyncLifetime の方は明示的に実装して区別する
    async Task IAsyncLifetime.DisposeAsync()
    {
        await _db.DisposeAsync();
        await base.DisposeAsync();
    }
}
