using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Obriy;

public sealed record LaunchRequest(string[] Urls, bool Private);

/// <summary>Один процес на профіль: повторний запуск передає адреси вже відкритому браузеру.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();
    public bool IsFirst { get; }

    public SingleInstance(string dataDir)
    {
        var key = Environment.UserName + "|" + Path.GetFullPath(dataDir).ToUpperInvariant();
        _pipeName = "Obriy-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24];
        _mutex = new Mutex(true, "Local\\" + _pipeName, out var created);
        IsFirst = created;
    }

    public bool Send(LaunchRequest request)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(4000);
            pipe.Write(JsonSerializer.SerializeToUtf8Bytes(request));
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    public async Task ListenAsync(Action<LaunchRequest> received)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);
                if (await JsonSerializer.DeserializeAsync<LaunchRequest>(pipe, cancellationToken: _stop.Token) is { } request)
                    received(request);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is IOException or JsonException) { }
        }
    }

    public void Dispose() { _stop.Cancel(); _mutex.Dispose(); }
}
