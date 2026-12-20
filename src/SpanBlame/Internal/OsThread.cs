using System.Runtime.InteropServices;

namespace SpanBlame.Internal;

/// <summary>
/// Resolves the operating-system thread id, which is what EventPipe events report
/// (managed thread ids are not interchangeable with it).
/// </summary>
internal static class OsThread
{
    [ThreadStatic]
    private static int s_cachedId;

    public static int GetCurrentThreadId()
    {
        var id = s_cachedId;
        if (id == 0)
        {
            id = ReadNativeThreadId();
            s_cachedId = id;
        }

        return id;
    }

    private static int ReadNativeThreadId()
    {
        if (OperatingSystem.IsWindows())
        {
            return (int)GetCurrentThreadIdWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return GetTidLinux();
        }

        if (OperatingSystem.IsMacOS())
        {
            return pthread_threadid_np(IntPtr.Zero, out var tid) == 0 ? (int)tid : Environment.CurrentManagedThreadId;
        }

        return Environment.CurrentManagedThreadId;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
    private static extern uint GetCurrentThreadIdWindows();

    [DllImport("libc", EntryPoint = "gettid")]
    private static extern int GetTidLinux();

    [DllImport("libSystem.dylib", EntryPoint = "pthread_threadid_np")]
    private static extern int pthread_threadid_np(IntPtr thread, out ulong tid);
}
