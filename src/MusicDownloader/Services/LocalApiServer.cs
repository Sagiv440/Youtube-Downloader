using System.Net;
using System.Text;
using System.Text.Json;

namespace MusicDownloader.Services;

// Loopback-only HTTP server the companion browser extension POSTs a video URL to via /add.
public sealed class LocalApiServer : IDisposable
{
    public const int Port = 8642;

    private readonly HttpListener _listener = new();
    private readonly Func<string, Task> _onVideoUrlReceived;
    private CancellationTokenSource? _cts;

    public LocalApiServer(Func<string, Task> onVideoUrlReceived)
    {
        _onVideoUrlReceived = onVideoUrlReceived;
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _listener.Start();
        _ = ListenLoopAsync(_cts.Token);
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch
            {
                // Listener was stopped/disposed (app shutting down); exit quietly.
                return;
            }

            _ = HandleRequestAsync(context);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var response = context.Response;

        // The extension's background service worker still triggers a browser-level preflight
        // (both regular CORS, since the request has a JSON Content-Type, and Chrome's Private
        // Network Access check, since this is a loopback target) before it'll send the real POST
        // — even though host_permissions exempts it from normal cross-origin response checks.
        // Without answering that preflight, the browser reports a generic failed fetch that looks
        // identical to "the app isn't running," even though it definitely is.
        response.AddHeader("Access-Control-Allow-Origin", "*");
        response.AddHeader("Access-Control-Allow-Methods", "POST, OPTIONS");
        response.AddHeader("Access-Control-Allow-Headers", "Content-Type");
        response.AddHeader("Access-Control-Allow-Private-Network", "true");

        try
        {
            if (context.Request.HttpMethod == "OPTIONS")
            {
                response.StatusCode = 204;
                return;
            }

            if (context.Request.HttpMethod != "POST" || context.Request.Url?.AbsolutePath != "/add")
            {
                response.StatusCode = 404;
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var payload = JsonSerializer.Deserialize<AddRequest>(body, JsonOptions);

            if (string.IsNullOrWhiteSpace(payload?.Url))
            {
                response.StatusCode = 400;
                return;
            }

            await _onVideoUrlReceived(payload.Url);

            response.StatusCode = 200;
            response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes("""{"ok":true}""");
            await response.OutputStream.WriteAsync(bytes);
        }
        catch
        {
            response.StatusCode = 500;
        }
        finally
        {
            response.Close();
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        if (_listener.IsListening)
            _listener.Stop();
        _listener.Close();
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class AddRequest
    {
        public string? Url { get; set; }
    }
}
