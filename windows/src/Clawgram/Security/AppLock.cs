using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;

namespace Clawgram.Security;

internal sealed class AppLock : IDisposable
{
	private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);

	private const uint WM_WTSSESSION_CHANGE = 689u;

	private const int WTS_SESSION_LOCK = 7;

	private const int WTS_SESSION_UNLOCK = 8;

	private const int NOTIFY_FOR_THIS_SESSION = 0;

	private readonly nuint SubclassId;

	private readonly Func<bool> _enabled;

	private readonly Func<TimeSpan> _delay;

	private readonly nint _hwnd;

	private readonly AppWindow _appWindow;

	private readonly DispatcherQueue _dispatcher;

	private readonly DispatcherQueueTimer _timer;

	private readonly SubclassProc _proc;

	private DateTimeOffset? _awaySince;

	private bool _sessionLocked;

	private bool Enabled => _enabled();

	private TimeSpan Delay => _delay();

	private bool IsMinimised
	{
		get
		{
			if (_appWindow.Presenter is OverlappedPresenter overlappedPresenter)
			{
				return overlappedPresenter.State == OverlappedPresenterState.Minimized;
			}
			return false;
		}
	}

	private bool IsAway
	{
		get
		{
			if (!_sessionLocked && _appWindow.IsVisible)
			{
				return IsMinimised;
			}
			return true;
		}
	}

	public event Action? LockRequested;

	public AppLock(nint hwnd, AppWindow appWindow, DispatcherQueue dispatcher)
		: this(hwnd, appWindow, dispatcher, () => AppSettings.Current.AppLockEnabled, () => TimeSpan.FromMinutes(Math.Max(0, AppSettings.Current.AppLockAfterMinutes)), 32288u)
	{
	}

	public AppLock(nint hwnd, AppWindow appWindow, DispatcherQueue dispatcher, Func<bool> enabled, Func<TimeSpan> delay, uint subclassId)
	{
		_enabled = enabled;
		_delay = delay;
		SubclassId = subclassId;
		_hwnd = hwnd;
		_appWindow = appWindow;
		_dispatcher = dispatcher;
		_timer = dispatcher.CreateTimer();
		_timer.IsRepeating = false;
		_timer.Tick += (DispatcherQueueTimer _, object _) =>
		{
			if (IsAway && Enabled)
			{
				LockRequested?.Invoke();
			}
		};
		_appWindow.Changed += OnWindowChanged;
		_proc = WndProc;
		try
		{
			SetWindowSubclass(_hwnd, _proc, SubclassId, UIntPtr.Zero);
			WTSRegisterSessionNotification(_hwnd, 0);
		}
		catch (Exception e)
		{
			CrashLog.Write("applock", e);
		}
	}

	private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
	{
		if (args.DidPresenterChange || args.DidVisibilityChange || args.DidSizeChange)
		{
			Evaluate();
		}
	}

	public void Evaluate()
	{
		if (IsAway)
		{
			WentAway();
		}
		else
		{
			CameBack();
		}
	}

	private void WentAway()
	{
		DateTimeOffset? awaySince = _awaySince;
		if (awaySince.HasValue)
		{
			return;
		}
		_awaySince = DateTimeOffset.UtcNow;
		if (Enabled)
		{
			if (Delay <= TimeSpan.Zero)
			{
				LockRequested?.Invoke();
				return;
			}
			_timer.Interval = Delay;
			_timer.Start();
		}
	}

	private void CameBack()
	{
		DateTimeOffset? awaySince = _awaySince;
		if (awaySince.HasValue)
		{
			DateTimeOffset valueOrDefault = awaySince.GetValueOrDefault();
			_awaySince = null;
			_timer.Stop();
			if (Enabled && DateTimeOffset.UtcNow - valueOrDefault >= Delay)
			{
				LockRequested?.Invoke();
			}
		}
	}

	private nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
	{
		if (msg == 689)
		{
			int num = (int)((IntPtr)wParam).ToInt64();
			if ((uint)(num - 7) <= 1u)
			{
				_sessionLocked = num == 7;
				_dispatcher.TryEnqueue(Evaluate);
			}
		}
		return DefSubclassProc(hwnd, msg, wParam, lParam);
	}

	public void Dispose()
	{
		_timer.Stop();
		_appWindow.Changed -= OnWindowChanged;
		try
		{
			WTSUnRegisterSessionNotification(_hwnd);
			RemoveWindowSubclass(_hwnd, _proc, SubclassId);
		}
		catch (Exception)
		{
		}
	}

	[DllImport("comctl32.dll")]
	private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);

	[DllImport("comctl32.dll")]
	private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);

	[DllImport("comctl32.dll")]
	private static extern nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

	[DllImport("wtsapi32.dll")]
	private static extern bool WTSRegisterSessionNotification(nint hwnd, int flags);

	[DllImport("wtsapi32.dll")]
	private static extern bool WTSUnRegisterSessionNotification(nint hwnd);
}
