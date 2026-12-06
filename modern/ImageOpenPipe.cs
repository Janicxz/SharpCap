using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace SharpCap;

internal enum ImageOpenResponse : byte
{
    Opened = 1,
    Rejected = 2,
    Busy = 3,
}

internal sealed class ImageOpenPipe : IDisposable
{
    private const int MaxPathBytes = 16_384;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;
    private int disposed;

    internal static string InstanceName()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        using Process process = Process.GetCurrentProcess();
        string sid = identity.User?.Value ?? throw new InvalidOperationException("The Windows user could not be identified.");
        return $"Janicxz.SharpCap.{sid}.{process.SessionId}";
    }

    internal ImageOpenPipe(string name, Func<string, CancellationToken, Task<ImageOpenResponse>> open)
    {
        CancellationToken token = stop.Token;
        worker = Task.Run(() => ServeAsync(name, open, token), token);
    }

    internal static async Task<ImageOpenResponse> ForwardAsync(string name, string path, CancellationToken token)
    {
        byte[] bytes = Utf8.GetBytes(path);
        if (!IsSuitablePath(path) || bytes.Length > MaxPathBytes)
            return ImageOpenResponse.Rejected;

        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(2500, token).ConfigureAwait(false);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await pipe.WriteAsync(header, token).ConfigureAwait(false);
        await pipe.WriteAsync(bytes, token).ConfigureAwait(false);
        await pipe.ReadExactlyAsync(header.AsMemory(0, 1), token).ConfigureAwait(false);
        return (ImageOpenResponse)header[0];
    }

    private static async Task ServeAsync(string name, Func<string, CancellationToken, Task<ImageOpenResponse>> open,
        CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(8));

                byte[] header = new byte[4];
                await pipe.ReadExactlyAsync(header, requestTimeout.Token).ConfigureAwait(false);
                int length = BinaryPrimitives.ReadInt32LittleEndian(header);
                ImageOpenResponse response = ImageOpenResponse.Rejected;
                if (length is > 0 and <= MaxPathBytes)
                {
                    byte[] data = new byte[length];
                    await pipe.ReadExactlyAsync(data, requestTimeout.Token).ConfigureAwait(false);
                    string? path = Decode(data);
                    if (path is not null && IsSuitablePath(path))
                        response = await open(path, requestTimeout.Token).ConfigureAwait(false);
                }
                header[0] = (byte)response;
                await pipe.WriteAsync(header.AsMemory(0, 1), requestTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException) { }
            catch (IOException)
            {
                // A disconnected or incomplete message only drops this connection.
                try { await Task.Delay(50, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    private static bool IsSuitablePath(string path)
    {
        if (path.Length == 0 || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.Any(char.IsControl) || !Path.IsPathFullyQualified(path))
            return false;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return extension is ".png" or ".jpg" or ".jpeg";
    }

    private static string? Decode(byte[] data)
    {
        try { return Utf8.GetString(data); }
        catch (DecoderFallbackException) { return null; }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        _ = worker.ContinueWith(task =>
        {
            _ = task.Exception;
            stop.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
