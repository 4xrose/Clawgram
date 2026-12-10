using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Clawgram.Core.Cloud;

namespace Clawgram;

public static class GlassTheme
{
	public enum SelectResult
	{
		Applied,
		NeedsPro,
		Failed
	}

	private static DispatcherTimer? _timer;

	private static bool _planKnown;

	private static bool _serverPro;

	private static bool _trialChecked;

	private static bool _wasProGlass;

	private static AppSettings Settings => AppSettings.Current;

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public static bool IsPro
	{
		get
		{
			if (!AppServices.IsPro)
			{
				return _serverPro;
			}
			return true;
		}
	}

	public static ThemeTrialState TrialState => ThemeTrial.StateOf(Settings.ThemeTrialStartedAt, Now);

	public static TimeSpan Remaining => ThemeTrial.Remaining(Settings.ThemeTrialStartedAt, Now);

	public static string RemainingText => ThemeTrial.Format(Remaining);

	public static bool Allowed => ThemeTrial.GlassAllowed(IsPro, TrialState);

	public static bool IsEffective
	{
		get
		{
			if (Settings.UiTheme == UiTheme.SilverGlass)
			{
				return Allowed;
			}
			return false;
		}
	}

	public static bool TrialRunning
	{
		get
		{
			if (IsEffective)
			{
				return !IsPro;
			}
			return false;
		}
	}

	private static bool WindowOpen
	{
		get
		{
			if (!IsPro)
			{
				return TrialState == ThemeTrialState.Active;
			}
			return false;
		}
	}

	public static event Action? Changed;

	public static event Action? Tick;

	public static event Action<bool>? Ended;

	public static void Attach(DispatcherQueue queue)
	{
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_timer.Tick += (object? _, object _) =>
		{
			OnTick();
		};
		AppServices.PlanChanged += () =>
		{
			queue.TryEnqueue(OnPlanChanged);
		};
		AppServices.SessionReplaced += () =>
		{
			queue.TryEnqueue(() =>
			{
				_planKnown = false;
				_serverPro = false;
				_trialChecked = false;
				Evaluate();
			});
		};
		Evaluate();
	}

	private static void OnPlanChanged()
	{
		_planKnown = true;
		_serverPro = AppServices.IsPro;
		Evaluate();
		if (!_trialChecked && !AppServices.IsPro)
		{
			_trialChecked = true;
			RefreshTrialAsync();
		}
	}

	private static void OnTick()
	{
		if (WindowOpen)
		{
			Tick?.Invoke();
		}
		else
		{
			Evaluate(fromTimer: true);
		}
	}

	public static void Evaluate()
	{
		Evaluate(fromTimer: false);
	}

	private static void Evaluate(bool fromTimer)
	{
		bool? flag = null;
		if (Settings.UiTheme == UiTheme.SilverGlass && !Allowed)
		{
			bool flag2 = (fromTimer || Theme.IsGlass) && !IsPro;
			if (_planKnown | flag2)
			{
				flag = !_wasProGlass;
				Settings.UiTheme = UiTheme.Paper;
				Settings.Save();
			}
		}
		Theme.SetGlass(IsEffective);
		_wasProGlass = IsEffective && IsPro;
		if (WindowOpen)
		{
			_timer?.Start();
		}
		else
		{
			_timer?.Stop();
		}
		Changed?.Invoke();
		if (flag.HasValue)
		{
			bool valueOrDefault = flag == true;
			Ended?.Invoke(valueOrDefault);
		}
	}

	public static Task RefreshTrialAsync()
	{
		// Clawgram is free for everyone - every interface is already unlocked,
		// so there is no trial to check with a server.
		_planKnown = true;
		_serverPro = true;
		Evaluate();
		return Task.CompletedTask;
	}

	private static void ApplyServer(ThemeTrialStatus status)
	{
		_planKnown = true;
		_serverPro = status.Pro;
		if (status.Pro)
		{
			return;
		}
		long? num = ThemeTrial.MirrorLocal(status, Now);
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			if (Settings.ThemeTrialStartedAt != valueOrDefault)
			{
				Settings.ThemeTrialStartedAt = valueOrDefault;
				Settings.Save();
			}
		}
		else if (!status.Allowed && !Settings.ThemeTrialStartedAt.HasValue)
		{
			Settings.ThemeTrialStartedAt = Now - (long)ThemeTrial.Duration.TotalMilliseconds;
			Settings.Save();
		}
	}

	public static void SelectPaper()
	{
		if (Settings.UiTheme != UiTheme.Paper)
		{
			Settings.UiTheme = UiTheme.Paper;
			Settings.Save();
			Evaluate();
		}
	}

	public static async Task<(SelectResult Result, string? Error)> SelectGlassAsync()
	{
		// Clawgram is free for everyone - no trial gate any more.
		if (!Allowed)
		{
			Evaluate();
			return (Result: SelectResult.NeedsPro, Error: null);
		}
		Settings.UiTheme = UiTheme.SilverGlass;
		Settings.Save();
		Evaluate();
		return (Result: SelectResult.Applied, Error: null);
	}

	public static async Task UpgradeAsync(XamlRoot? root)
	{
		if ((object)root != null)
		{
			try
			{
				await Dialogs.ShowProAsync(root, ProReason.Glass);
			}
			catch (Exception e)
			{
				CrashLog.Write("glass-upgrade", e);
			}
			Evaluate();
		}
	}
}
