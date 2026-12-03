using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Kras;

internal sealed class LayeredWindow : NativeWindow, IDisposable
{
    private const int Popup = unchecked((int)0x80000000);
    private const int Topmost = 0x00000008, Transparent = 0x00000020;
    private const int ToolWindow = 0x00000080, Layered = 0x00080000, NoActivate = 0x08000000;
    private const int MouseActivate = 0x0021, LeftDown = 0x0201, LeftUp = 0x0202;
    private const int RightUp = 0x0205, CaptureChanged = 0x0215;

    private readonly Size size;
    private readonly IntPtr dc, dib, originalBitmap;
    private readonly Bitmap bitmap;
    private readonly Graphics canvas;
    private bool visible;

    public event Action? Grabbed;
    public event Action? Released;
    public event Action? MenuRequested;

    public LayeredWindow(string title, Size size, bool passThrough = false)
    {
        this.size = size;
        CreateHandle(new CreateParams
        {
            Caption = title, Style = Popup, Width = size.Width, Height = size.Height,
            ExStyle = Topmost | ToolWindow | Layered | NoActivate | (passThrough ? Transparent : 0)
        });

        try
        {
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            var info = new Native.BitmapInfo
            {
                Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
            };
            dib = Native.CreateDIBSection(dc, ref info, 0, out var pixels, IntPtr.Zero, 0);
            if (dc == IntPtr.Zero || dib == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            originalBitmap = Native.SelectObject(dc, dib);
            if (originalBitmap == IntPtr.Zero || originalBitmap == new IntPtr(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, pixels);
            canvas = Graphics.FromImage(bitmap);
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            canvas.PixelOffsetMode = PixelOffsetMode.Half;
            canvas.InterpolationMode = InterpolationMode.HighQualityBilinear;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Paint(Point position, Action<Graphics> draw)
    {
        canvas.Clear(Color.Transparent);
        var state = canvas.Save();
        try { draw(canvas); }
        finally { canvas.Restore(state); }
        canvas.Flush(FlushIntention.Sync);

        var source = Point.Empty;
        var dimensions = size;
        var blend = new Native.BlendFunction { ConstantAlpha = 255, AlphaFormat = 1 };
        if (!Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref dimensions, dc, ref source, 0, ref blend, 2))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        if (!visible)
        {
            SetVisibility(0x0040); // SWP_SHOWWINDOW
            visible = true;
        }
    }

    public void Hide()
    {
        if (!visible) return;
        SetVisibility(0x0080); // SWP_HIDEWINDOW
        visible = false;
    }

    private void SetVisibility(uint flag)
    {
        const uint PreservePositionSizeAndFocus = 0x0017;
        if (!Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, PreservePositionSizeAndFocus | flag))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    protected override void WndProc(ref Message message)
    {
        switch (message.Msg)
        {
            case MouseActivate:
                message.Result = new IntPtr(3); // MA_NOACTIVATE
                return;
            case LeftDown:
                Grabbed?.Invoke();
                return;
            case LeftUp:
            case CaptureChanged:
                Released?.Invoke();
                return;
            case RightUp:
                MenuRequested?.Invoke();
                return;
        }

        base.WndProc(ref message);
    }

    public void Dispose()
    {
        canvas?.Dispose();
        bitmap?.Dispose();
        if (originalBitmap != IntPtr.Zero && originalBitmap != new IntPtr(-1))
            Native.SelectObject(dc, originalBitmap);
        if (dib != IntPtr.Zero) Native.DeleteObject(dib);
        if (dc != IntPtr.Zero) Native.DeleteDC(dc);
        DestroyHandle();
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPixelsPerMeter, YPixelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BlendFunction
    {
        public byte Operation, Flags, ConstantAlpha, AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LastInputInfo
    {
        public uint Size, Tick;
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, ref Point destination,
        ref Size size, IntPtr bitmapDc, ref Point source, int colorKey, ref BlendFunction blend, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr window);
    [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr CreateDIBSection(IntPtr dc,
        ref BitmapInfo info, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
}