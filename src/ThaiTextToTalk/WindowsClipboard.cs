using System.Runtime.InteropServices;

namespace ThaiTextToTalk;

// Non-destructive, bounded Unicode read. Never writes or clears the clipboard.
// Called only from the framework thread, in opt-in modes and with visible dialogue.
internal static class WindowsClipboard
{
    private const uint UnicodeText = 13;
    private const int MaxCharacters = 32000;
    [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr memory);

    // False = transient clipboard contention; retry on the next poll.
    // True = clipboard inspected, whether or not a valid Unicode record exists.
    internal static unsafe bool TryRead(out string? text)
    {
        text = null;
        if (!OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            var handle = GetClipboardData(UnicodeText);
            if (handle == IntPtr.Zero) return true;
            var size = GlobalSize(handle);
            if (size < 2 || size > (nuint)((MaxCharacters + 1) * 2)) return true;
            var ptr = GlobalLock(handle);
            if (ptr == IntPtr.Zero) return false;
            try
            {
                var span = new ReadOnlySpan<char>((void*)ptr, (int)(size / 2));
                int end = span.IndexOf('\0');
                if (end >= 0 && end <= MaxCharacters) text = new string(span[..end]);
                return true;
            }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }
}
