namespace PerfumeReview.Api.IntegrationTests;

// HttpClient が実際に通信する部分（ハンドラー）の偽物。
// 外へは通信せず、渡された関数で応答を作る。届いたリクエストは、後から確かめられるように残しておく
public class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

    public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        _respond = respond;
    }

    // 最後に届いたリクエスト
    public HttpRequestMessage? LastRequest { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return _respond(request, cancellationToken);
    }
}
