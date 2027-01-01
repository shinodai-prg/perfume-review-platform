using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PerfumeReview.Api.Auth;

namespace PerfumeReview.Api.IntegrationTests;

// 確認コードの作成とハッシュ化のテスト（ADR0008）。DB も API も使わず、クラスだけを試す
public class VerificationCodeGeneratorTests
{
    private const string Key = "test-hmac-key-0123456789abcdefghij";

    private static VerificationCodeGenerator CreateGenerator(string key = Key)
        => new(Options.Create(new VerificationCodeOptions { HmacKey = key }));

    [Fact]
    public void Generateは6桁の半角数字を返す()
    {
        var generator = CreateGenerator();

        for (var i = 0; i < 1000; i++)
        {
            Assert.Matches("^[0-9]{6}$", generator.Generate());
        }
    }

    [Fact]
    public void Generateは先頭が0のコードも6桁で返す()
    {
        // 先頭が0になる確率は10分の1なので、1000回作れば（ほぼ確実に）含まれる。
        // ToString() だけだと「012345」が「12345」の5桁になってしまうので、そうなっていないかを確かめる
        var generator = CreateGenerator();

        var codes = Enumerable.Range(0, 1000).Select(_ => generator.Generate()).ToList();

        Assert.Contains(codes, c => c.StartsWith('0'));
        Assert.All(codes, c => Assert.Equal(VerificationCodeGenerator.CodeLength, c.Length));
    }

    [Fact]
    public void Generateは000000から999999まで全体から選ぶ()
    {
        // 乱数の範囲を間違えて GetInt32(100_000) にすると、先頭がいつも0になり、10万通りに減ってしまう（当てやすくなる）。
        // 先頭の1文字が0〜9のどれもそろえば、100万通り全体から選べている。1000回作れば、10通りがそろわない確率はほぼ0
        var generator = CreateGenerator();

        var firstDigits = Enumerable.Range(0, 1000).Select(_ => generator.Generate()[0]).Distinct().Order();

        Assert.Equal("0123456789", string.Concat(firstDigits));
    }

    [Fact]
    public void Generateは毎回違うコードを返す()
    {
        // 100万通りから1000回作ると、同じものが少し混ざることはある（誕生日のパラドックス）。
        // 全部同じ・ほとんど同じ、になっていないか（乱数を使えているか）を確かめる
        var generator = CreateGenerator();

        var codes = Enumerable.Range(0, 1000).Select(_ => generator.Generate()).ToList();

        Assert.True(codes.Distinct().Count() > 990);
    }

    [Fact]
    public void Hashは鍵を使ったHMACSHA256の32バイトを返す()
    {
        var generator = CreateGenerator();

        var hash = generator.Hash("012345");

        Assert.Equal(32, hash.Length);
        Assert.Equal(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Key), Encoding.UTF8.GetBytes("012345")), hash);
    }

    [Fact]
    public void Hashは鍵が違うと違う値になる()
    {
        // 鍵を知らなければ、100万通りのコードを全部ハッシュにして見比べることができない
        var hash1 = CreateGenerator(Key).Hash("012345");
        var hash2 = CreateGenerator(Key + "-other").Hash("012345");

        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void Matchesは同じコードならtrueで違うコードならfalse()
    {
        var generator = CreateGenerator();
        var hash = generator.Hash("012345");

        Assert.True(generator.Matches("012345", hash));
        Assert.False(generator.Matches("012346", hash));
        Assert.False(generator.Matches("12345", hash));
    }
}
