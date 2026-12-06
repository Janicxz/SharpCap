using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;

namespace SharpCap;

internal static class ImageHandoffSmoke
{
    internal static void Run()
    {
        VerifyRegistryPlan();
        VerifyPipeAsync().GetAwaiter().GetResult();
    }

    private static void VerifyRegistryPlan()
    {
        const string appPath = @"C:\Program Files\Kuvat 日本語\SharpCap.exe";
        const string expected = "\"C:\\Program Files\\Kuvat 日本語\\SharpCap.exe\" --open \"%1\"";
        var store = new FakeVerbStore();
        var handoff = new ExplorerHandoff(store);
        Check(!handoff.IsRegistered(), "Explorer integration must start disabled.");
        handoff.Enable(appPath);
        Check(handoff.IsRegistered() && store.Commands.Count == 3 && store.Commands.Values.All(x => x == expected),
            "Enable didn't create exactly the three quoted per-user image verbs.");
        store.Foreign.Add(".jpg");
        handoff.Disable();
        Check(store.Commands.Keys.SequenceEqual([".jpg"]) && store.Foreign.Contains(".jpg"),
            "Disable didn't preserve a foreign entry.");

        try
        {
            handoff.Enable(appPath);
            throw new InvalidDataException("Enable accepted a foreign verb conflict.");
        }
        catch (InvalidOperationException)
        {
            Check(store.Commands.Count == 1, "The conflict caused a partial write.");
        }

        foreach (string invalid in new[] { @"C:\apps\dotnet.exe", @"\\host\share\SharpCap.exe",
            @"C:\apps\%1\SharpCap.exe", "C:\\unsafe\"path\\SharpCap.exe" })
        {
            try
            {
                _ = ExplorerHandoff.BuildCommand(invalid);
                throw new InvalidDataException("An unsuitable Explorer command was accepted.");
            }
            catch (InvalidOperationException) { }
        }
    }

    private static async Task VerifyPipeAsync()
    {
        string pipe = "Janicxz.SharpCap.smoke." + Guid.NewGuid().ToString("N");
        string path = @"C:\Kuvat 日本語\Oma kuva.png";
        int calls = 0;
        using var server = new ImageOpenPipe(pipe, (received, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(received == path ? ImageOpenResponse.Opened : ImageOpenResponse.Busy);
        });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        Check(await ImageOpenPipe.ForwardAsync(pipe, path, deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Opened,
            "The same-user pipe lost the image path.");
        Check(await ImageOpenPipe.ForwardAsync(pipe, @"\\host\share\unwanted.png", deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Rejected,
            "A UNC path reached the instance.");
        Check(await SendRawAsync(pipe, byteLength: 100_000, payload: [], deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Rejected,
            "An oversized message wasn't dropped.");
        byte[] nul = Encoding.UTF8.GetBytes("C:\\file\0.png");
        Check(await SendRawAsync(pipe, nul.Length, nul, deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Rejected,
            "A path with control characters wasn't dropped.");
        byte[] bad = [0xff, 0xff];
        Check(await SendRawAsync(pipe, bad.Length, bad, deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Rejected,
            "Invalid UTF-8 wasn't dropped.");
        Check(Volatile.Read(ref calls) == 1, "An invalid path reached the handler.");
        Check(await ImageOpenPipe.ForwardAsync(pipe, @"C:\other.jpg", deadline.Token).ConfigureAwait(false) == ImageOpenResponse.Busy,
            "The receiver's busy status wasn't returned.");
        Check(Volatile.Read(ref calls) == 2, "A rejected client prevented the next valid request.");
    }

    private static async Task<ImageOpenResponse> SendRawAsync(string name, int byteLength, byte[] payload, CancellationToken token)
    {
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(2500, token).ConfigureAwait(false);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, byteLength);
        await client.WriteAsync(header, token).ConfigureAwait(false);
        if (payload.Length != 0)
            await client.WriteAsync(payload, token).ConfigureAwait(false);
        await client.ReadExactlyAsync(header.AsMemory(0, 1), token).ConfigureAwait(false);
        return (ImageOpenResponse)header[0];
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidDataException(message);
    }

    private sealed class FakeVerbStore : IExplorerVerbStore
    {
        internal readonly Dictionary<string, string> Commands = [];
        internal readonly HashSet<string> Foreign = [];
        public ExplorerVerbState Read(string extension) => Foreign.Contains(extension)
            ? ExplorerVerbState.Foreign
            : Commands.ContainsKey(extension) ? ExplorerVerbState.Owned : ExplorerVerbState.Missing;
        public void Write(string extension, string command) => Commands[extension] = command;
        public void Remove(string extension) => Commands.Remove(extension);
    }
}
