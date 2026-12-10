using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using Clawgram.Core.Td;
using Clawgram.Pages;
using Clawgram.ViewModels;
using WinRT;

namespace Clawgram;

public partial class App : Application
{
	private MainWindow? _window;

	private TelegramSession? _attached;

	
	
	public new static App? Current => Application.Current as App;

	public MainWindow? Window => _window;

	
	public App()
	{
		InitializeComponent();
		AppDomain.CurrentDomain.UnhandledException += (object _, System.UnhandledExceptionEventArgs e) =>
		{
			CrashLog.Write("domain", e.ExceptionObject as Exception);
		};
		UnhandledException += (object _, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e) =>
		{
			CrashLog.Write("xaml", e.Exception);
			e.Handled = true;
			_window?.ShowError(e.Exception?.Message ?? e.Message);
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs e) =>
		{
			e.SetObserved();
		};
	}

	protected override void OnLaunched(LaunchActivatedEventArgs args)
	{
		try
		{
			Launch();
		}
		catch (Exception e)
		{
			CrashLog.Write("launch", e);
			throw;
		}
	}

	private void Launch()
	{
		VaultHost.WipeOnStart();
		_window = new MainWindow();
		_window.Closed += (object _, WindowEventArgs _) =>
		{
			AppServices.Shutdown();
		};
		if (Program.StartHidden && AppSettings.Current.RunInBackground)
		{
			_window.HideToTray();
		}
		else
		{
			_window.Activate();
		}
		Transfers.BatchFinished += (int up, int skipped, int failed, IReadOnlyCollection<string> _) =>
		{
			if (up + failed != 0)
			{
				string title = ((failed != 0) ? ((up != 0) ? $"{up} uploaded · {failed} failed" : ((failed == 1) ? "1 upload failed" : $"{failed} uploads failed")) : ((up == 1) ? "1 file backed up" : $"{up} files backed up"));
				if (AppSettings.Current.SyncNotifications)
				{
					_window.Notify(title, (failed == 0) ? "Your files are safe in your Telegram cloud." : "Open Clawgram to retry.");
				}
			}
		};
		if (!AppServices.HasCredentials)
		{
			_window.ShowFatal("This build has no Telegram API credentials. Add TELEGRAM_API_ID and TELEGRAM_API_HASH to local.properties and rebuild.");
			return;
		}
		try
		{
			AppServices.StartSession();
		}
		catch (DllNotFoundException)
		{
			_window.ShowFatal("A required component (tdjson.dll) is missing. Reinstall Clawgram.");
			return;
		}
		AppServices.SessionReplaced += () =>
		{
			_window.DispatcherQueue.TryEnqueue(Route);
		};
		Attach(AppServices.Session);
		Route();
	}

	private void Attach(TelegramSession session)
	{
		if (_attached != session)
		{
			_attached = session;
			session.StateChanged += (AuthState _) =>
			{
				_window?.DispatcherQueue.TryEnqueue(Route);
			};
		}
	}

	private void Route()
	{
		if ((object)_window == null)
		{
			return;
		}
		Attach(AppServices.Session);
		switch (AppServices.Session.State.Step)
		{
		case AuthStep.Starting:
			_window.ShowLoading();
			break;
		case AuthStep.Ready:
			_window.HideLoading();
			if (!(_window.CurrentPage is ShellPage))
			{
				_window.Navigate(typeof(ShellPage));
			}
			break;
		case AuthStep.LoggingOut:
		case AuthStep.Closed:
			_window.ShowLoading("Signing out…");
			break;
		default:
			_window.HideLoading();
			if (_window.CurrentPage is SignInPage signInPage)
			{
				signInPage.Apply(AppServices.Session.State);
			}
			else
			{
				_window.Navigate(typeof(SignInPage));
			}
			break;
		}
	}

	public void BringToFront()
	{
		_window?.DispatcherQueue.TryEnqueue(() =>
		{
			_window.BringToFront();
		});
	}

	
	
	
	
	
	}
