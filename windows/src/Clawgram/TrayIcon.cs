using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Clawgram;

internal sealed class TrayIcon : IDisposable
{
	private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct NOTIFYICONDATA
	{
		public int cbSize;

		public nint hWnd;

		public int uID;

		public int uFlags;

		public int uCallbackMessage;

		public nint hIcon;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string szTip;

		public int dwState;

		public int dwStateMask;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string szInfo;

		public int uVersion;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string szInfoTitle;

		public int dwInfoFlags;

		public Guid guidItem;

		public nint hBalloonIcon;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private const int WM_APP_TRAY = 32849;

	private const int WM_LBUTTONUP = 514;

	private const int WM_LBUTTONDBLCLK = 515;

	private const int WM_RBUTTONUP = 517;

	private const int WM_CONTEXTMENU = 123;

	private const int NIM_ADD = 0;

	private const int NIM_MODIFY = 1;

	private const int NIM_DELETE = 2;

	private const int NIM_SETVERSION = 4;

	private const int NIF_MESSAGE = 1;

	private const int NIF_ICON = 2;

	private const int NIF_TIP = 4;

	private const int NIF_INFO = 16;

	private const int NIF_SHOWTIP = 128;

	private const int NOTIFYICON_VERSION_4 = 4;

	private const uint MF_STRING = 0u;

	private const uint MF_SEPARATOR = 2048u;

	private const uint MF_GRAYED = 1u;

	private const uint TPM_RETURNCMD = 256u;

	private const uint TPM_RIGHTBUTTON = 2u;

	private const uint TPM_BOTTOMALIGN = 32u;

	private readonly nint _hwnd;

	private readonly nint _icon;

	private readonly SubclassProc _proc;

	private bool _added;

	private uint _taskbarCreated;

	public Func<string>? StatusText { get; set; }

	public event Action? OpenRequested;

	public event Action? SyncRequested;

	public event Action? QuitRequested;

	public TrayIcon(nint hwnd)
	{
		_hwnd = hwnd;
		string name = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
		_icon = LoadImage(IntPtr.Zero, name, 1u, 16, 16, 16u);
		_proc = WndProc;
		SetWindowSubclass(_hwnd, _proc, 32287u, UIntPtr.Zero);
		_taskbarCreated = RegisterWindowMessage("TaskbarCreated");
	}

	public void Show()
	{
		if (!_added)
		{
			NOTIFYICONDATA data = Data(135);
			_added = Shell_NotifyIcon(0, ref data);
			data.uVersion = 4;
			Shell_NotifyIcon(4, ref data);
		}
	}

	public void Hide()
	{
		if (_added)
		{
			NOTIFYICONDATA data = Data(0);
			Shell_NotifyIcon(2, ref data);
			_added = false;
		}
	}

	public void SetTooltip(string text)
	{
		if (_added)
		{
			NOTIFYICONDATA data = Data(132);
			data.szTip = Trim(text, 127);
			Shell_NotifyIcon(1, ref data);
		}
	}

	public void Notify(string title, string message)
	{
		if (_added)
		{
			NOTIFYICONDATA data = Data(16);
			data.szInfoTitle = Trim(title, 63);
			data.szInfo = Trim(message, 255);
			data.dwInfoFlags = 36;
			data.hBalloonIcon = _icon;
			Shell_NotifyIcon(1, ref data);
		}
	}

	private static string Trim(string s, int max)
	{
		if (s.Length > max)
		{
			return s.Substring(0, max - 1) + "…";
		}
		return s;
	}

	private NOTIFYICONDATA Data(int flags)
	{
		return new NOTIFYICONDATA
		{
			cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
			hWnd = _hwnd,
			uID = 1,
			uFlags = flags,
			uCallbackMessage = 32849,
			hIcon = _icon,
			szTip = "Clawgram",
			szInfo = "",
			szInfoTitle = ""
		};
	}

	private nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
	{
		if (msg == _taskbarCreated && _added)
		{
			_added = false;
			Show();
		}
		else if (msg == 32849)
		{
			int num = (int)(((IntPtr)lParam).ToInt64() & 0xFFFF);
			if ((uint)(num - 514) <= 1u)
			{
				OpenRequested?.Invoke();
			}
			else if ((num == 123 || num == 517) ? true : false)
			{
				ShowMenu();
			}
			return IntPtr.Zero;
		}
		return DefSubclassProc(hwnd, msg, wParam, lParam);
	}

	private void ShowMenu()
	{
		nint menu = CreatePopupMenu();
		string text = StatusText?.Invoke();
		if (text != null && text.Length > 0)
		{
			AppendMenu(menu, 1u, 0u, text);
		}
		AppendMenu(menu, 0u, 1u, "Open Clawgram");
		AppendMenu(menu, 0u, 2u, "Sync now");
		AppendMenu(menu, 2048u, 0u, null);
		AppendMenu(menu, 0u, 3u, "Quit");
		GetCursorPos(out var pt);
		SetForegroundWindow(_hwnd);
		int num = TrackPopupMenu(menu, 290u, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
		DestroyMenu(menu);
		switch (num)
		{
		case 1:
			OpenRequested?.Invoke();
			break;
		case 2:
			SyncRequested?.Invoke();
			break;
		case 3:
			QuitRequested?.Invoke();
			break;
		}
	}

	public void Dispose()
	{
		Hide();
		RemoveWindowSubclass(_hwnd, _proc, 32287u);
		if (_icon != IntPtr.Zero)
		{
			DestroyIcon(_icon);
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);

	[DllImport("comctl32.dll")]
	private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);

	[DllImport("comctl32.dll")]
	private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);

	[DllImport("comctl32.dll")]
	private static extern nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint LoadImage(nint hinst, string name, uint type, int cx, int cy, uint load);

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(nint icon);

	[DllImport("user32.dll")]
	private static extern nint CreatePopupMenu();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);

	[DllImport("user32.dll")]
	private static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);

	[DllImport("user32.dll")]
	private static extern bool DestroyMenu(nint menu);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT pt);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern uint RegisterWindowMessage(string name);
}
