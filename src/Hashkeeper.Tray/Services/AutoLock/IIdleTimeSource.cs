using System.Runtime.InteropServices;

namespace Hashkeeper.Tray.Services.AutoLock;

/// <summary>How long the user has not touched the keyboard or mouse anywhere in Windows.</summary>
public interface IIdleTimeSource
{
    TimeSpan GetIdleTime();
}

/// <summary>Reads the system-wide idle time with <c>GetLastInputInfo</c>.</summary>
public sealed class Win32IdleTimeSource : IIdleTimeSource
{
    public TimeSpan GetIdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info))
        {
            // Unknown: report "just active", so a failing call never locks the vault by mistake.
            return TimeSpan.Zero;
        }

        // Both values are milliseconds since boot as 32-bit counters; unsigned subtraction handles the wrap after ~49 days.
        var idleMs = unchecked((uint)Environment.TickCount - info.Time);
        return TimeSpan.FromMilliseconds(idleMs);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
