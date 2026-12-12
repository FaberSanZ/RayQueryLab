using System.ComponentModel;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;

namespace RayQueryLab.Platform;

public sealed unsafe class GameWindow : IDisposable
{
    private const string ClassName = "RayQueryLab.Window";
    private const uint WindowStyle = 0x00CA0000;
    private const int CW_USEDEFAULT = unchecked((int)0x80000000);
    private const uint WM_KEYDOWN = 0x0100;


    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_CAPTURECHANGED = 0x0215;
    private const uint WM_CANCELMODE = 0x001F;
    private const uint WM_KILLFOCUS = 0x0008;



    private const uint WM_DESTROY = 0x0002;
    private const uint WM_SIZE = 0x0005;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_QUIT = 0x0012;
    private const uint PM_REMOVE = 0x0001;

    private readonly nint _instance;
    private readonly WindowProc _windowProc;
    private bool _registered;

    public nint Handle { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsMinimized { get; private set; }
    public event Action<uint>? KeyDown;
    public event Action<Vector2>? LeftMouseDown;
    public event Action<Vector2>? LeftMouseUp;
    public event Action? MouseCaptureLost;



    public GameWindow(string title, int width = 1280, int height = 720)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        Width = width;
        Height = height;

        _instance = GetModuleHandleW(null);
        _windowProc = ProcessMessage;

        if (_instance == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());

        Rect rect = new() { Right = width, Bottom = height };

        if (AdjustWindowRect(ref rect, WindowStyle, 0) == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        fixed (char* className = ClassName)
        {
            WindowClass windowClass = new()
            {
                Instance = _instance,
                ClassName = (nint)className,
                WindowProc = Marshal.GetFunctionPointerForDelegate(_windowProc),
                Cursor = LoadCursorW(0, 32512)
            };

            if (RegisterClassW(ref windowClass) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        _registered = true;

        Handle = CreateWindowExW(0, ClassName, title, WindowStyle, CW_USEDEFAULT, CW_USEDEFAULT, rect.Right - rect.Left, rect.Bottom - rect.Top, 0, 0, _instance, 0);

        if (Handle == 0)
        {
            Win32Exception error = new(Marshal.GetLastPInvokeError());
            Dispose();
            throw error;
        }

        IsRunning = true;
        ShowWindow(Handle, 5);
    }

    public bool PumpMessages()
    {
        Message message = default;

        while (PeekMessageW(out message, 0, 0, 0, PM_REMOVE) != 0)
        {
            if (message.Id == WM_QUIT)
            {
                IsRunning = false;
                break;
            }

            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }

        return IsRunning;
    }

    private nint ProcessMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case WM_SIZE:
                IsMinimized = wParam == 1;

                if (!IsMinimized)
                {
                    Width = (int)((nuint)lParam & 0xFFFF);
                    Height = (int)(((nuint)lParam >> 16) & 0xFFFF);
                }
                return 0;

            case WM_CLOSE:
                IsRunning = false;
                return 0;

            case WM_DESTROY:
                Handle = 0;
                IsRunning = false;
                PostQuitMessage(0);
                return 0;

            case WM_KEYDOWN:
                KeyDown?.Invoke((uint)wParam);
                return 0;


            case WM_LBUTTONDOWN:
                SetCapture(hwnd);
                LeftMouseDown?.Invoke(DecodeMousePosition(lParam));
                return 0;

            case WM_LBUTTONUP:
                LeftMouseUp?.Invoke(DecodeMousePosition(lParam));

                if (GetCapture() == hwnd)
                    ReleaseCapture();

                return 0;

            case WM_CAPTURECHANGED:
                MouseCaptureLost?.Invoke();
                return 0;

            case WM_KILLFOCUS:
            case WM_CANCELMODE:
                MouseCaptureLost?.Invoke();

                if (GetCapture() == hwnd)
                    ReleaseCapture();

                return 0;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }


    private static Vector2 DecodeMousePosition(nint lParam)
    {
        return new Vector2(unchecked((short)(nuint)lParam), unchecked((short)((nuint)lParam >> 16)));
    }

    public bool TryGetMousePosition(out Vector2 position, bool allowOutside = false)
    {
        position = default;

        if (GetForegroundWindow() != Handle) return false;

        if (GetCursorPos(out Point point) == 0 || ScreenToClient(Handle, ref point) == 0)
            return false;

        position = new Vector2(point.X, point.Y);

        return allowOutside || (point.X >= 0 && point.Y >= 0 && point.X < Width && point.Y < Height);
    }

    public void Dispose()
    {
        IsRunning = false;

        if (Handle != 0)
            DestroyWindow(Handle);

        if (_registered)
        {
            UnregisterClassW(ClassName, _instance);
            _registered = false;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WindowProc(nint hwnd, uint message, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public uint Style;
        public nint WindowProc;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;
        public nint ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Hwnd;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint GetModuleHandleW(string? moduleName);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WindowClass windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int AdjustWindowRect(ref Rect rect, uint style, int hasMenu);

    [DllImport("user32.dll")]
    private static extern int ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int PeekMessageW(out Message message, nint hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll")]
    private static extern int TranslateMessage(ref Message message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DispatchMessageW(ref Message message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DefWindowProcW(nint hwnd, uint message, nuint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern int DestroyWindow(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint LoadCursorW(nint instance, nint cursor);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int UnregisterClassW(string className, nint instance);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern int GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern int ScreenToClient(nint hwnd, ref Point point);

    [DllImport("user32.dll")]
    private static extern nint SetCapture(nint hwnd);

    [DllImport("user32.dll")]
    private static extern nint GetCapture();

    [DllImport("user32.dll")]
    private static extern int ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
}