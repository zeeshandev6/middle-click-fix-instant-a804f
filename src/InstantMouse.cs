// Reads the settings of an Instant A804F mouse (USB 30FA:1340) and changes its middle button.
// By design this class cannot change any other setting. C# 5, so Windows' built-in compiler can build it.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

public interface IReports
{
    void Set(byte[] report);
    byte[] Get();
}

public class HidReports : IReports, IDisposable
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ushort[] caps);

    readonly SafeFileHandle handle;

    public HidReports(string path)
    {
        handle = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception();
        IntPtr p;
        if (!HidD_GetPreparsedData(handle, out p)) throw new Win32Exception();
        var caps = new ushort[32]; // usage, usage page, input, output, feature length
        HidP_GetCaps(p, caps);
        HidD_FreePreparsedData(p);
        if (caps[1] != 0xFF01 || caps[0] != 1 || caps[4] != 8)
            throw new InvalidOperationException("This device's settings channel is different, so it is not supported.");
    }

    public void Set(byte[] report) { if (!HidD_SetFeature(handle, report, 8)) throw new Win32Exception(); }

    public byte[] Get()
    {
        var b = new byte[8];
        b[0] = 7;
        if (!HidD_GetFeature(handle, b, 8)) throw new Win32Exception();
        return b;
    }

    public void Dispose() { handle.Dispose(); }
}

public enum WriteResult { AlreadySet, Changed, NotChanged, RolledBack, Damaged }

public class InstantMouse
{
    public const byte ButtonBlock = 0x08, MiddleClick = 0x22;
    public static readonly byte[] Blocks = { 0x08, 0x10, 0x18 };

    readonly IReports io;
    public InstantMouse(IReports io) { this.io = io; }

    void Send(byte command, byte index, byte block, byte value, byte last)
    {
        io.Set(new byte[] { 7, 0x18, command, index, block, 0, value, last });
    }

    byte[] ReadOnce(byte block)
    {
        var result = new byte[8];
        try
        {
            for (byte i = 0; i < 8; i++)
            {
                Send(5, i, block, 0, 7);
                Thread.Sleep(5);
                byte[] reply = io.Get();
                if (reply[0] != 7) throw new InvalidOperationException("The mouse gave an unexpected reply.");
                result[i] = reply[1];
            }
        }
        finally { Send(0, 0, 0, 0, 0); }
        return result;
    }

    // Two reads must agree before the result is trusted.
    public byte[] Read(byte block)
    {
        byte[] a = ReadOnce(block), b = ReadOnce(block);
        if (!Same(a, b)) throw new InvalidOperationException("Two reads of the mouse gave different results.");
        return a;
    }

    // Other gadgets use the same chip, so check for left click, a button code, right click.
    public static bool LooksLikeMouse(byte[] buttons)
    {
        return buttons != null && buttons.Length == 8 && buttons[0] == 0x21 && buttons[2] == 0x23 && IsButtonCode(buttons[1]);
    }

    static bool IsButtonCode(byte code) { return code >= 0x20 && code <= 0x2F; }

    // Changes byte 1 (the middle button) and nothing else. Restores the original if the result is wrong.
    public WriteResult SetMiddle(byte code)
    {
        if (!IsButtonCode(code)) throw new ArgumentException("Not a button code.");
        byte[] before = Read(ButtonBlock);
        if (!LooksLikeMouse(before)) throw new InvalidOperationException("The button settings are not laid out as expected. Nothing was written.");
        if (before[1] == code) return WriteResult.AlreadySet;
        var wanted = (byte[])before.Clone();
        wanted[1] = code;

        // An error here is not final: what matters is what the mouse now holds.
        try { WriteButtons(wanted); } catch (Win32Exception) { }
        Thread.Sleep(300);
        byte[] after = Read(ButtonBlock);
        if (Same(after, wanted)) return WriteResult.Changed;
        if (Same(after, before)) return WriteResult.NotChanged;

        try { WriteButtons(before); } catch (Win32Exception) { }
        Thread.Sleep(300);
        return Same(Read(ButtonBlock), before) ? WriteResult.RolledBack : WriteResult.Damaged;
    }

    // Load 8 bytes, then save them. If loading fails, the save command is never sent.
    void WriteButtons(byte[] data)
    {
        try
        {
            for (byte i = 0; i < 8; i++) { Send(3, i, ButtonBlock, data[i], 7); Thread.Sleep(2); }
            Thread.Sleep(4);
            Send(9, 0, ButtonBlock, 0, 7);
            Thread.Sleep(10);
            Send(0, 0, ButtonBlock, 0, 0);
            Send(0x10, 0, 0, 0, 0);
            Thread.Sleep(20);
        }
        finally { Send(0, 0, 0, 0, 0); }
    }

    static bool Same(byte[] a, byte[] b)
    {
        for (int i = 0; i < 8; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
