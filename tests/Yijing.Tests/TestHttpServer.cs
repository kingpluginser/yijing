using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Text;

namespace Yijing.Tests;

internal sealed class TestHttpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Queue<(int Status, string Body, int HeaderDelay, int BodyDelay)> _responses = new();
    private readonly object _gate = new();
    private readonly Task _loop;

    public TestHttpServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseUrl = $"http://127.0.0.1:{port}/v1";
        _loop = Task.Run(LoopAsync);
    }

    public string BaseUrl { get; }
    public string? LastRequest { get; private set; }
    public string? LastAuthorizationHeader { get; private set; }
    public int RequestCount { get; private set; }

    public void Enqueue(int status, string body, int headerDelay = 0, int bodyDelay = 0)
    {
        lock (_gate)
            _responses.Enqueue((status, body, headerDelay, bodyDelay));
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch
            {
                break;
            }

            _ = HandleAsync(client);
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true);
                var requestLine = await reader.ReadLineAsync(_cts.Token) ?? string.Empty;
                var contentLength = 0;
                string? authorizationHeader = null;
                string? line;
                while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(_cts.Token)))
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(line["Content-Length:".Length..].Trim(), out var length))
                        contentLength = length;
                    else if (line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                        authorizationHeader = line["Authorization:".Length..].Trim();
                }

                var body = string.Empty;
                if (contentLength > 0)
                {
                    var buffer = new char[contentLength];
                    var read = 0;
                    while (read < contentLength)
                    {
                        var chunk = await reader.ReadAsync(buffer.AsMemory(read, contentLength - read), _cts.Token);
                        if (chunk == 0)
                            break;
                        read += chunk;
                    }
                    body = new string(buffer, 0, read);
                }

                lock (_gate)
                {
                    LastRequest = requestLine + Environment.NewLine + body;
                    LastAuthorizationHeader = authorizationHeader;
                    RequestCount++;
                }

                (int Status, string Body, int HeaderDelay, int BodyDelay) response;
                lock (_gate)
                    response = _responses.Count > 0
                        ? _responses.Dequeue()
                        : (500, "{\"error\":\"no queued response\"}", 0, 0);

                // Status zero simulates a connection closing before response headers.
                if (response.Status == 0)
                    return;

                var bytes = Encoding.UTF8.GetBytes(response.Body);
                var statusText = response.Status switch
                {
                    200 => "OK",
                    401 => "Unauthorized",
                    429 => "Too Many Requests",
                    500 => "Internal Server Error",
                    _ => "Error"
                };
                var header = $"HTTP/1.1 {response.Status} {statusText}\r\n"
                    + "Content-Type: application/json; charset=utf-8\r\n"
                    + $"Content-Length: {bytes.Length}\r\n"
                    + "Connection: close\r\n\r\n";
                if (response.HeaderDelay > 0)
                    await Task.Delay(response.HeaderDelay, _cts.Token);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header), _cts.Token);
                await stream.FlushAsync(_cts.Token);
                if (response.BodyDelay > 0)
                    await Task.Delay(response.BodyDelay, _cts.Token);
                await stream.WriteAsync(bytes, _cts.Token);
                await stream.FlushAsync(_cts.Token);
            }
            catch
            {
                // Test server failures surface through the assertion under test.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        try
        {
            await _loop;
        }
        catch
        {
        }
        _cts.Dispose();
    }
}
