using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Clawgram.Core.Sync;
using Clawgram.Core.Td;
using Clawgram.Security;
using Clawgram.ViewModels;
using WinRT;
using WinRT.Interop;
using Windows.Graphics;
using Windows.Security.Credentials.UI;

namespace Clawgram;

public sealed partial class MainWindow : Window
{
	private readonly AppLock _vaultLock;

	private readonly AppLock _lock;

	private bool _locked;

	private bool _unlocking;

	private bool _promptedThisLock;

	private readonly TrayIcon _tray;

	private bool _quitting;

	
	
	
	
	
	
	
	
	
	
	
	
	public bool IsLocked => _locked;

	public object? CurrentPage => RootFrame.Content;

	public XamlRoot? Xaml => Root.XamlRoot;

	public MainWindow()
	{
		InitializeComponent();
		ExtendsContentIntoTitleBar = true;
		SetTitleBar(AppTitleBar);
		AppWindow.SetIcon("Assets/AppIcon.ico");
		AppWindow.Title = "Clawgram";
		Theme.Attach(Root, AppWindow);
		GlassTheme.Attach(DispatcherQueue);
		RectInt32 workArea = DisplayArea.Primary.WorkArea;
		int num = Math.Min(1280, (int)((double)workArea.Width * 0.9));
		int num2 = Math.Min(820, (int)((double)workArea.Height * 0.9));
		AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - num) / 2, workArea.Y + (workArea.Height - num2) / 2, num, num2));
		if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
		{
			overlappedPresenter.PreferredMinimumWidth = 720;
			overlappedPresenter.PreferredMinimumHeight = 520;
		}
		AppWindow.Changed += (AppWindow _, AppWindowChangedEventArgs e) =>
		{
			if (e.DidSizeChange || e.DidPresenterChange)
			{
				DispatcherQueue.TryEnqueue(FitRootToClient);
			}
		};
		Root.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			FitRootToClient();
		};
		Root.Loaded += (object _, RoutedEventArgs _) =>
		{
			XamlRoot xamlRoot = Root.XamlRoot;
			if ((object)xamlRoot != null)
			{
				xamlRoot.Changed += (XamlRoot xamlRoot2, XamlRootChangedEventArgs e) =>
				{
					DispatcherQueue.TryEnqueue(FitRootToClient);
				};
			}
		};
		ShowLoading();
		_tray = new TrayIcon(WindowNative.GetWindowHandle(this));
		_tray.OpenRequested += () =>
		{
			DispatcherQueue.TryEnqueue(BringToFront);
		};
		_tray.SyncRequested += () =>
		{
			AppServices.Sync?.Trigger(TimeSpan.Zero);
		};
		_tray.QuitRequested += () =>
		{
			DispatcherQueue.TryEnqueue(Quit);
		};
		_tray.StatusText = TrayStatus;
		AppWindow.Closing += OnClosing;
		_lock = new AppLock(WindowNative.GetWindowHandle(this), AppWindow, DispatcherQueue);
		_lock.LockRequested += Lock;
		Activated += OnActivatedForLock;
		if (AppSettings.Current.AppLockEnabled)
		{
			Lock();
		}
		_vaultLock = new AppLock(WindowNative.GetWindowHandle(this), AppWindow, DispatcherQueue, () => VaultHost.IsUnlocked, () => TimeSpan.FromMinutes(Math.Max(0, AppSettings.Current.VaultAutoLockMinutes)), 32289u);
		_vaultLock.LockRequested += () =>
		{
			VaultHost.Lock();
		};
	}

	private void FitRootToClient()
	{
		try
		{
			XamlRoot xamlRoot = Root.XamlRoot;
			if ((object)xamlRoot == null || xamlRoot.RasterizationScale <= 0.0)
			{
				return;
			}
			SizeInt32 clientSize = AppWindow.ClientSize;
			if (clientSize.Width > 0 && clientSize.Height > 0)
			{
				double num = (double)clientSize.Width / xamlRoot.RasterizationScale;
				double num2 = (double)clientSize.Height / xamlRoot.RasterizationScale;
				if (Root.ActualWidth > num + 2.0 || Root.ActualHeight > num2 + 2.0 || !double.IsNaN(Root.Width))
				{
					Root.Width = num;
					Root.Height = num2;
					Root.HorizontalAlignment = HorizontalAlignment.Left;
					Root.VerticalAlignment = VerticalAlignment.Top;
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public void Lock()
	{
		if (!AppSettings.Current.AppLockEnabled)
		{
			return;
		}
		if (!_locked)
		{
			_locked = true;
			_promptedThisLock = false;
			XamlRoot xamlRoot = Root.XamlRoot;
			if ((object)xamlRoot != null)
			{
				foreach (Popup item in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
				{
					if (item.Child is ContentDialog contentDialog)
					{
						contentDialog.Hide();
					}
				}
			}
		}
		RootFrame.Visibility = Visibility.Collapsed;
		LockOverlay.Visibility = Visibility.Visible;
	}

	private void Unlock()
	{
		_locked = false;
		LockOverlay.Visibility = Visibility.Collapsed;
		RootFrame.Visibility = Visibility.Visible;
	}

	private void OnActivatedForLock(object sender, WindowActivatedEventArgs args)
	{
		if (args.WindowActivationState != WindowActivationState.Deactivated && _locked && !_promptedThisLock && AppWindow.IsVisible)
		{
			TryUnlockAsync();
		}
	}

	private void OnUnlockClick(object sender, RoutedEventArgs e)
	{
		TryUnlockAsync();
	}

	private async Task TryUnlockAsync()
	{
		if (_unlocking || !_locked)
		{
			return;
		}
		_unlocking = true;
		_promptedThisLock = true;
		UnlockButton.IsEnabled = false;
		try
		{
			UserConsentVerifierAvailability userConsentVerifierAvailability = await HelloGate.CheckAvailabilityAsync();
			if (userConsentVerifierAvailability != UserConsentVerifierAvailability.Available)
			{
				if ((uint)(userConsentVerifierAvailability - 1) <= 1u)
				{
					AppSettings.Current.AppLockEnabled = false;
					AppSettings.Current.Save();
					Unlock();
					ShowError("Windows Hello is no longer set up on this PC, so the Clawgram app lock was turned off. Turn it on again in Settings.");
				}
				else
				{
					LockDetail.Text = HelloGate.Explain(userConsentVerifierAvailability);
				}
			}
			else if (await HelloGate.VerifyAsync("Unlock Clawgram"))
			{
				LockDetail.Text = "Your files stay hidden until you unlock. Transfers and auto sync keep running.";
				Unlock();
			}
			else
			{
				LockDetail.Text = "Not unlocked. Use your PIN, fingerprint or face to open Clawgram.";
			}
		}
		finally
		{
			_unlocking = false;
			UnlockButton.IsEnabled = true;
		}
	}

	private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
	{
		if (_quitting || !AppSettings.Current.RunInBackground)
		{
			_lock.Dispose();
			_vaultLock.Dispose();
			_tray.Dispose();
			return;
		}
		TelegramSession session = AppServices.Session;
		if (session == null || session.State.Step != AuthStep.Ready)
		{
			_lock.Dispose();
			_vaultLock.Dispose();
			_tray.Dispose();
			return;
		}
		args.Cancel = true;
		HideToTray();
		_vaultLock.Evaluate();
		if (!AppSettings.Current.BackgroundHintShown)
		{
			AppSettings.Current.BackgroundHintShown = true;
			AppSettings.Current.Save();
			_tray.Notify("Clawgram is still running", "Auto sync and transfers keep going. Right-click the tray icon to quit.");
		}
	}

	public void HideToTray()
	{
		_tray.Show();
		_tray.SetTooltip("Clawgram - " + TrayStatus());
		AppWindow.Hide();
	}

	public void Quit()
	{
		_quitting = true;
		Close();
	}

	public void Notify(string title, string message)
	{
		if (!AppWindow.IsVisible)
		{
			_tray.Notify(title, message);
		}
	}

	private static string TrayStatus()
	{
		int activeCount = Transfers.ActiveCount;
		if (activeCount > 0)
		{
			if (activeCount != 1)
			{
				return $"{activeCount} transfers running";
			}
			return "1 transfer running";
		}
		FolderSyncEngine sync = AppServices.Sync;
		if (sync == null || !AppServices.IsPro || sync.Pairs.Count == 0)
		{
			return "Signed in";
		}
		if (sync.Status.Running)
		{
			return "Auto sync running…";
		}
		if (!sync.Pairs.Any((SyncPair p) => !p.Paused))
		{
			return "Auto sync paused";
		}
		return "Auto sync on · up to date";
	}

	public void Navigate(Type page)
	{
		LoadingOverlay.Visibility = Visibility.Collapsed;
		RootFrame.Navigate(page);
		RootFrame.BackStack.Clear();
	}

	public void ShowLoading(string text = "Connecting to Telegram…")
	{
		LoadingText.Text = text;
		LoadingOverlay.Visibility = Visibility.Visible;
	}

	public void HideLoading()
	{
		LoadingOverlay.Visibility = Visibility.Collapsed;
	}

	public void ShowFatal(string message)
	{
		LoadingOverlay.Visibility = Visibility.Collapsed;
		FatalText.Text = message;
		FatalOverlay.Visibility = Visibility.Visible;
	}

	public void ShowError(string message)
	{
		ErrorBar.Message = message;
		ErrorBar.IsOpen = true;
	}

	public void BringToFront()
	{
		if (!AppWindow.IsVisible)
		{
			AppWindow.Show();
		}
		if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } overlappedPresenter)
		{
			overlappedPresenter.Restore();
		}
		_tray.Hide();
		Activate();
		_lock.Evaluate();
		_vaultLock.Evaluate();
	}

	
	
	}
