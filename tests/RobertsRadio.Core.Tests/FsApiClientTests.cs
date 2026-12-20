using System.Net;
using RobertsRadio.Core.FsApi;

namespace RobertsRadio.Core.Tests;

public class FsApiClientTests
{
    [Test]
    public async Task CreateSessionAsync_ReadsSessionIdElement()
    {
        var handler = new StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<fsapiResponse><status>FS_OK</status><sessionId>1650522428</sessionId></fsapiResponse>")
            });

        using var http = new HttpClient(handler);
        using var client = new FsApiClient(new Uri("http://10.0.0.36/fsapi"), http);

        var sid = await client.CreateSessionAsync("1234");

        Assert.That(sid, Is.EqualTo("1650522428"));
        Assert.That(client.SessionId, Is.EqualTo("1650522428"));
        Assert.That(handler.Requests.Single().RequestUri!.ToString(), Does.Contain("/CREATE_SESSION?pin=1234"));
    }

    [Test]
    public async Task GetAsync_IncludesPinAndSid_AndParsesValue()
    {
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("CREATE_SESSION"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<fsapiResponse><status>FS_OK</status><sessionId>42</sessionId></fsapiResponse>") };
            if (url.Contains("GET/netRemote.sys.mode"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<fsapiResponse><status>FS_OK</status><value><u32>3</u32></value></fsapiResponse>") };
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        });

        using var http = new HttpClient(handler);
        using var client = new FsApiClient(new Uri("http://10.0.0.36/fsapi"), http);
        await client.CreateSessionAsync("1234");

        var value = await client.GetAsync(FsApiNodes.Sys.Mode.CURRENT);

        Assert.That(value!.AsInt32(), Is.EqualTo(3));
        Assert.That(handler.Requests.Last().RequestUri!.Query, Does.Contain("pin=1234"));
        Assert.That(handler.Requests.Last().RequestUri!.Query, Does.Contain("sid=42"));
    }

    [Test]
    public async Task GetAsync_RecreatesSessionAfterSessionExpired()
    {
        var sessions = 0;
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("CREATE_SESSION"))
            {
                sessions++;
                var sid = sessions == 1 ? "old" : "new";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<fsapiResponse><status>FS_OK</status><sessionId>{sid}</sessionId></fsapiResponse>")
                };
            }
            if (url.Contains("GET/netRemote.sys.mode"))
            {
                var status = url.Contains("sid=old")
                    ? "<status>FS_SESSION_EXPIRED</status>"
                    : "<status>FS_OK</status><value><u32>3</u32></value>";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<fsapiResponse>{status}</fsapiResponse>")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        });

        using var http = new HttpClient(handler);
        using var client = new FsApiClient(new Uri("http://10.0.0.36/fsapi"), http);
        await client.CreateSessionAsync("1234");

        var value = await client.GetAsync(FsApiNodes.Sys.Mode.CURRENT);

        Assert.That(sessions, Is.EqualTo(2));
        Assert.That(value!.AsInt32(), Is.EqualTo(3));
        Assert.That(handler.Requests.Last().RequestUri!.Query, Does.Contain("sid=new"));
    }

    [Test]
    public async Task GetAsync_RecreatesSessionAfterHttp404()
    {
        var sessions = 0;
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("CREATE_SESSION"))
            {
                sessions++;
                var sid = sessions == 1 ? "old" : "new";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<fsapiResponse><status>FS_OK</status><sessionId>{sid}</sessionId></fsapiResponse>")
                };
            }
            if (url.Contains("GET/netRemote.sys.mode"))
            {
                // The 93i returns a bare HTTP 404 for an expired sid.
                return url.Contains("sid=old")
                    ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") }
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<fsapiResponse><status>FS_OK</status><value><u32>3</u32></value></fsapiResponse>")
                    };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        });

        using var http = new HttpClient(handler);
        using var client = new FsApiClient(new Uri("http://10.0.0.36/fsapi"), http);
        await client.CreateSessionAsync("1234");

        var value = await client.GetAsync(FsApiNodes.Sys.Mode.CURRENT);

        Assert.That(sessions, Is.EqualTo(2));
        Assert.That(value!.AsInt32(), Is.EqualTo(3));
        Assert.That(handler.Requests.Last().RequestUri!.Query, Does.Contain("sid=new"));
    }

    [Test]
    public async Task ListGetNextAsync_RecreatesSessionAfterInvalidSession()
    {
        var sessions = 0;
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("CREATE_SESSION"))
            {
                sessions++;
                var sid = sessions == 1 ? "old" : "new";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<fsapiResponse><status>FS_OK</status><sessionId>{sid}</sessionId></fsapiResponse>")
                };
            }
            if (url.Contains("LIST_GET_NEXT"))
            {
                var body = url.Contains("sid=old")
                    ? "<fsapiResponse><status>FS_INVALID_SESSION</status></fsapiResponse>"
                    : "<fsapiResponse><status>FS_OK</status><item key=\"0\"><field name=\"name\"><c8_array>Station</c8_array></field></item></fsapiResponse>";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        });

        using var http = new HttpClient(handler);
        using var client = new FsApiClient(new Uri("http://10.0.0.36/fsapi"), http);
        await client.CreateSessionAsync("1234");

        var list = await client.ListGetNextAsync(FsApiNodes.Nav.LIST);

        Assert.That(sessions, Is.EqualTo(2));
        Assert.That(list.Items.Single().Fields["name"].AsString(), Is.EqualTo("Station"));
        Assert.That(handler.Requests.Last().RequestUri!.Query, Does.Contain("sid=new"));
    }

    sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(responder(request));
        }
    }
}
