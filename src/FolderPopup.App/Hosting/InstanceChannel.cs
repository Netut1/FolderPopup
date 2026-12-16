using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FolderPopup.Application;

namespace FolderPopup.Presentation;

/// <summary>
/// Один резидентный процесс на пользователя. Новые запуски (ярлык попапа, установщик) только передают ему команду
/// по именованному каналу и завершаются. Канал доступен лишь текущему пользователю (PipeOptions.CurrentUserOnly),
/// команды из него проверяются (HostCommand.Deserialize) и не могут запустить ничего, кроме открытия окон.
/// </summary>
public sealed class InstanceChannel : IDisposable
{
    readonly Mutex _mutex;
    readonly string _pipe;
    readonly CancellationTokenSource _cts = new();
    Task? _loop;

    public bool IsHost { get; }

    InstanceChannel(Mutex m, bool host, string pipe) { _mutex = m; IsHost = host; _pipe = pipe; }

    static string Suffix()
    {
        string who;
        try { who = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName; }
        catch (Exception ex) when (ex is System.Security.SecurityException or InvalidOperationException) { who = Environment.UserName; }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(who))).Substring(0, 12);
    }

    public static InstanceChannel Acquire()
    {
        var s = Suffix();
        var m = new Mutex(true, "Local\\FolderPopup.Host." + s, out bool created);
        return new InstanceChannel(m, created, "FolderPopup.Pipe." + s);
    }

    /// <summary>Ждёт, пока прежний хозяин освободит мьютекс (нужно, например, перед удалением данных).</summary>
    public static bool WaitUntilFree(int timeoutMs)
    {
        var s = Suffix();
        var until = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            using var m = new Mutex(true, "Local\\FolderPopup.Host." + s, out bool created);
            if (created) { m.ReleaseMutex(); return true; }
            if (Environment.TickCount64 > until) return false;
            Thread.Sleep(100);
        }
    }

    // ---------- сервер ----------

    public void StartServer(Action<HostCommand> onCommand)
    {
        if (!IsHost || _loop != null) return;
        var ct = _cts.Token;
        _loop = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var srv = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 4,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await srv.WaitForConnectionAsync(ct).ConfigureAwait(false);

                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(3000);   // зависший или молчащий клиент не должен занимать канал
                    using var reader = new StreamReader(srv, Encoding.UTF8, false, 4096, leaveOpen: true);
                    var line = await reader.ReadLineAsync(limit.Token).ConfigureAwait(false);

                    var cmd = HostCommand.Deserialize(line);
                    if (cmd != null) onCommand(cmd);
                    var ack = Encoding.UTF8.GetBytes(cmd != null ? "ok\n" : "bad\n");
                    await srv.WriteAsync(ack, ct).ConfigureAwait(false);
                    await srv.FlushAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (OperationCanceledException) { }          // клиент замолчал: слушаем дальше
                catch (IOException) { await Task.Delay(100, CancellationToken.None).ConfigureAwait(false); }
            }
        });
    }

    // ---------- клиент ----------

    /// <summary>Передаёт команду работающему процессу. false, если за отведённое время связаться не удалось.</summary>
    public static bool Send(HostCommand cmd, int timeoutMs)
    {
        var pipe = "FolderPopup.Pipe." + Suffix();
        var until = Environment.TickCount64 + timeoutMs;
        NativeApp.AllowSetForegroundWindow(NativeApp.ASFW_ANY);   // окно хозяина сможет выйти на передний план
        while (true)
        {
            try
            {
                using var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                c.Connect(Math.Max(100, (int)Math.Min(1000, until - Environment.TickCount64)));
                var data = Encoding.UTF8.GetBytes(cmd.Serialize() + "\n");
                c.Write(data, 0, data.Length);
                c.Flush();
                using var r = new StreamReader(c, Encoding.UTF8);
                return r.ReadLine() == "ok";
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { }
            if (Environment.TickCount64 > until) return false;
            Thread.Sleep(100);   // хозяин ещё запускается
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { if (IsHost) _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
        _cts.Dispose();
    }
}
