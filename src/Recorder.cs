// Guided recorder: asks for one mouse button at a time and logs what the mouse really sends.
// Only events from the chosen USB device are recorded, never another keyboard. Nothing is written to the mouse.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

public class Recorder : Form
{
    [StructLayout(LayoutKind.Sequential)] struct RID { public ushort page, usage; public uint flags; public IntPtr hwnd; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint header);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfoW(IntPtr h, uint cmd, StringBuilder data, ref uint size);

    // Middle is last because it is expected to lock the PC.
    static readonly string[] Steps = {
        "Click the LEFT button once",
        "Click the RIGHT button once",
        "Roll the wheel UP one notch",
        "Roll the wheel DOWN one notch",
        "Press the REAR side button once",
        "Press the FRONT side button once",
        "Press the DPI button (behind the wheel) once",
        "Press any OTHER button once",
        "Press the MIDDLE button (wheel) once.\nThe PC may lock: just sign back in."
    };

    readonly string device, log;
    readonly Label title = new Label(), hint = new Label(), result = new Label();
    readonly Button next = new Button();
    readonly Timer timer = new Timer { Interval = 100 };
    readonly Stopwatch clock = Stopwatch.StartNew(), quiet = new Stopwatch(), idle = Stopwatch.StartNew();
    readonly List<string> events = new List<string>();
    int step = -1;

    Recorder(string device, string log)
    {
        this.device = device; this.log = log;
        Text = "Mouse button recorder";
        ClientSize = new Size(720, 420);
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        KeyPreview = true;
        title.SetBounds(20, 20, 680, 110); title.Font = new Font("Segoe UI", 20, FontStyle.Bold);
        hint.SetBounds(20, 135, 680, 60); hint.Font = new Font("Segoe UI", 11);
        result.SetBounds(20, 200, 680, 150); result.Font = new Font("Consolas", 10);
        next.SetBounds(20, 365, 330, 40); next.Font = new Font("Segoe UI", 11);
        next.Text = "Start"; next.TabStop = false;
        next.Click += delegate { if (step < 0) Advance(); };
        Controls.AddRange(new Control[] { title, hint, result, next });
        title.Text = "Ready to record your mouse";
        hint.Text = "Keep the pointer inside this window. Click Start, then press only the button it asks for.\nTo skip one your mouse doesn't have, press Space on the keyboard.";
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Space) return;
            e.Handled = e.SuppressKeyPress = true;
            if (step >= 0 && step < Steps.Length && !quiet.IsRunning) { Write("(skipped)"); Advance(); }
        };
        timer.Tick += delegate
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; // a button may send Win+D
            if (quiet.IsRunning && quiet.ElapsedMilliseconds > 2000) Advance();
            if (idle.Elapsed.TotalMinutes > 8) { Write("(closed after 8 idle minutes)"); Close(); }
        };
        timer.Start();

        uint sink = 0x100, wholePage = 0x20;
        Register(1, 6, sink); Register(1, 2, sink); Register(1, 0x80, sink); Register(0x0C, 1, sink);
        Register(0xFF00, 0, sink | wholePage);
    }

    void Register(ushort page, ushort usage, uint flags)
    {
        var d = new[] { new RID { page = page, usage = usage, flags = flags, hwnd = Handle } };
        if (!RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RID))))
            Write("(cannot listen to page " + page.ToString("X4") + ": error " + Marshal.GetLastWin32Error() + ")");
    }

    void Advance()
    {
        quiet.Reset(); idle.Restart(); events.Clear();
        step++;
        next.Visible = false;
        if (step >= Steps.Length)
        {
            Write("(finished)");
            timer.Stop();
            title.Text = "All done, thank you"; hint.Text = "You can close this window."; result.Text = "";
            var t = new Timer { Interval = 4000 };
            t.Tick += delegate { Close(); };
            t.Start();
            return;
        }
        title.Text = Steps[step];
        hint.Text = "Step " + (step + 1) + " of " + Steps.Length + ". It moves on by itself. Press Space to skip.";
        result.Text = "Waiting...";
        Write("");
        Write("== " + Steps[step].Replace("\n", " "));
    }

    void Got(string text)
    {
        if (step < 0 || step >= Steps.Length) return;
        string line = string.Format("{0,10:0.0} ms  {1}", clock.Elapsed.TotalMilliseconds, text);
        Write(line);
        events.Add(line);
        if (events.Count > 8) events.RemoveAt(0);
        result.Text = string.Join("\n", events);
        quiet.Restart(); idle.Restart();
    }

    void Write(string line) { File.AppendAllText(log, line + Environment.NewLine); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF) Read(m.LParam);
        base.WndProc(ref m);
    }

    void Read(IntPtr h)
    {
        uint header = (uint)(8 + 2 * IntPtr.Size), size = 0;
        GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, header);
        IntPtr p = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(h, 0x10000003, p, ref size, header) != size) return;
            uint n = 512;
            var name = new StringBuilder(512);
            GetRawInputDeviceInfoW(Marshal.ReadIntPtr(p, 8), 0x20000007, name, ref n);
            string path = name.ToString();
            if (path.IndexOf(device, StringComparison.OrdinalIgnoreCase) < 0) return;
            int b = (int)header, type = Marshal.ReadInt32(p);
            if (type == 1)
            {
                int scan = (ushort)Marshal.ReadInt16(p, b), flags = Marshal.ReadInt16(p, b + 2), vk = (ushort)Marshal.ReadInt16(p, b + 6);
                Got(string.Format("KEYBOARD  {0} {1}  (vk {2:X2}, scan {3:X2})", (Keys)vk, (flags & 1) == 0 ? "down" : "up", vk, scan));
            }
            else if (type == 0)
            {
                int f = (ushort)Marshal.ReadInt16(p, b + 4);
                string[] names = { "left", "right", "middle", "back", "forward" };
                for (int i = 0; i < 5; i++)
                {
                    if ((f & (1 << (2 * i))) != 0) Got("MOUSE     " + names[i] + " down");
                    if ((f & (2 << (2 * i))) != 0) Got("MOUSE     " + names[i] + " up");
                }
                if ((f & 0xC00) != 0) Got("MOUSE     wheel " + Marshal.ReadInt16(p, b + 6));
            }
            else
            {
                int count = Marshal.ReadInt32(p, b) * Marshal.ReadInt32(p, b + 4);
                var bytes = new byte[count];
                Marshal.Copy(new IntPtr(p.ToInt64() + b + 8), bytes, 0, count);
                int c = path.IndexOf("Col", StringComparison.OrdinalIgnoreCase);
                Got("OTHER     " + (c < 0 ? "" : path.Substring(c, 5)) + " bytes " + BitConverter.ToString(bytes));
            }
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    public static void Record(string device, string log)
    {
        File.WriteAllText(log, "Recording " + device + Environment.NewLine);
        Application.EnableVisualStyles();
        using (var r = new Recorder(device, log)) Application.Run(r);
    }
}
