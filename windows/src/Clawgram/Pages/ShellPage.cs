using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Clawgram.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Sync;
using Clawgram.ViewModels;
using WinRT;

namespace Clawgram.Pages;

public sealed partial class ShellPage : Page
{
	
	
	
	private string _transferFilter = "all";

	private string _current = "";

	private object? _currentParameter;

	private DispatcherTimer? _toastTimer;

	private bool _compact;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	public static ShellPage? Current { get; private set; }

	public ShellPage()
	{
		InitializeComponent();
		Current = this;
		Transfers.Changed += OnTransfersChanged;
		Transfers.BatchFinished += OnBatchFinished;
		AppServices.PlanChanged += OnAccountChanged;
		AppServices.AccountChanged += OnAccountChanged;
		Theme.Changed += OnThemeChanged;
		GlassTheme.Changed += ShowGlassTrial;
		GlassTheme.Tick += ShowGlassTrial;
		GlassTheme.Ended += OnGlassEnded;
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			ApplyCompact(e.NewSize.Width < 940.0);
		};
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			Navigate("home");
			OnTransfersChanged();
			ShowAccount();
			ShowGlassTrial();
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed += OnSyncChanged;
			}
			try
			{
				await AppServices.EnsureAccountAsync();
			}
			catch (Exception)
			{
			}
			ShowAccount();
			FolderSyncEngine sync2 = AppServices.Sync;
			if (sync2 != null)
			{
				sync2.Changed -= OnSyncChanged;
				sync2.Changed += OnSyncChanged;
			}
			OnSyncChanged();
			ShowReadOnlyIntroAsync();
			await FreeWelcome.ShowOnceAsync(XamlRoot);
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			Transfers.Changed -= OnTransfersChanged;
			Transfers.BatchFinished -= OnBatchFinished;
			AppServices.PlanChanged -= OnAccountChanged;
			AppServices.AccountChanged -= OnAccountChanged;
			Theme.Changed -= OnThemeChanged;
			GlassTheme.Changed -= ShowGlassTrial;
			GlassTheme.Tick -= ShowGlassTrial;
			GlassTheme.Ended -= OnGlassEnded;
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed -= OnSyncChanged;
			}
			if ((object)Current == this)
			{
				Current = null;
			}
		};
		ContentFrame.Navigated += (object _, NavigationEventArgs _) =>
		{
			Preview.Close();
		};
	}

	private async Task ShowReadOnlyIntroAsync()
	{
		await Task.Delay(TimeSpan.FromSeconds(10L));
		if ((object)Current != this || (object)XamlRoot == null || AppServices.AccountId == 0L || AppServices.IsPro || VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any((Popup p) => p.Child is ContentDialog))
		{
			return;
		}
		try
		{
			await Dialogs.ShowReadOnlyAsync(XamlRoot, "Clawgram for Windows is read-only", "On the free plan you can browse, open and download all your files here. Uploading, auto sync and changes from this PC need Clawgram Pro.");
		}
		catch (Exception)
		{
		}
	}

	private void OnNav(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is string tag)
		{
			Navigate(tag);
		}
	}

	public void Navigate(string tag, object? parameter = null)
	{
		try
		{
			NavigateCore(tag, parameter);
		}
		catch (Exception ex)
		{
			CrashLog.Write("nav:" + tag, ex);
			ShowToast("Couldn't open that page: " + ex.Message, "\ue783");
		}
	}

	private void NavigateCore(string tag, object? parameter)
	{
		EntranceNavigationTransitionInfo infoOverride = new EntranceNavigationTransitionInfo();
		if (tag == null)
		{
			return;
		}
		if (tag == "transfers")
		{
			SetTransfersDrawer(TransfersPanel.Visibility != Visibility.Visible);
			return;
		}
		switch (tag.Length)
		{
		default:
			return;
		case 4:
			switch (tag[0])
			{
			default:
				return;
			case 'h':
				if (!(tag == "home"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(HomePage), null, infoOverride);
				break;
			case 's':
				if (!(tag == "sync"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(AutoSyncPage), null, infoOverride);
				break;
			}
			break;
		case 5:
			switch (tag[0])
			{
			default:
				return;
			case 'c':
				if (!(tag == "cloud"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(BrowserPage), (parameter as BrowserArgs) ?? new BrowserArgs(BrowserMode.Folder), infoOverride);
				break;
			case 'm':
				if (!(tag == "media"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(BrowserPage), new BrowserArgs(BrowserMode.Media), infoOverride);
				break;
			case 'v':
				if (!(tag == "vault"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(VaultPage), parameter, infoOverride);
				break;
			}
			break;
		case 6:
			switch (tag[0])
			{
			default:
				return;
			case 'r':
				if (!(tag == "recent"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(BrowserPage), new BrowserArgs(BrowserMode.Recent), infoOverride);
				break;
			case 's':
				if (!(tag == "search"))
				{
					return;
				}
				ContentFrame.Navigate(typeof(BrowserPage), new BrowserArgs(BrowserMode.Search, null, parameter as string), infoOverride);
				break;
			}
			break;
		case 7:
			if (!(tag == "starred"))
			{
				return;
			}
			ContentFrame.Navigate(typeof(BrowserPage), new BrowserArgs(BrowserMode.Starred), infoOverride);
			break;
		case 8:
			if (!(tag == "settings"))
			{
				return;
			}
			ContentFrame.Navigate(typeof(SettingsPage), null, infoOverride);
			break;
		}
		SetTransfersDrawer(false);
		_current = tag;
		_currentParameter = parameter;
		ContentFrame.BackStack.Clear();
		HighlightNav();
	}

	private void OnThemeChanged()
	{
		HighlightNav();
		ShowAccount();
		OnTransfersChanged();
		if (_current.Length > 0)
		{
			Navigate(_current, _currentParameter);
		}
	}

	public void OpenFolder(string path)
	{
		Navigate("cloud", new BrowserArgs(BrowserMode.Folder, path));
	}

	private void HighlightNav()
	{
		foreach (var (text2, button2) in new Dictionary<string, Button>
		{
			["home"] = NavHome,
			["cloud"] = NavCloud,
			["media"] = NavMedia,
			["starred"] = NavStarred,
			["recent"] = NavRecent,
			["vault"] = NavVault,
			["sync"] = NavSync,
			["settings"] = NavSettings
		})
		{
			bool flag = text2 == _current;
			button2.Background = (flag ? Brushes.Resource("ClawgramInkBrush") : new SolidColorBrush(Colors.Transparent));
			button2.Foreground = (flag ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush"));
		}
		bool flag2 = _current == "search";
		SearchPill.BorderBrush = (flag2 ? Brushes.Resource("ClawgramAccentBrush") : Brushes.Resource("ClawgramLineBrush"));
		bool drawer = TransfersPanel.Visibility == Visibility.Visible;
		NavTransfers.Background = (drawer ? Brushes.Resource("ClawgramInkBrush") : new SolidColorBrush(Colors.Transparent));
		NavTransfers.Foreground = (drawer ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush"));
	}

	private void ApplyCompact(bool compact)
	{
		if (compact == _compact)
		{
			return;
		}
		_compact = compact;
		SidebarColumn.Width = new GridLength(compact ? 76 : 252);
		Visibility visibility = (compact ? Visibility.Collapsed : Visibility.Visible);
		Wordmark.Visibility = visibility;
		SearchPillText.Visibility = visibility;
		SearchPillKey.Visibility = visibility;
		NavLabelCloud.Visibility = visibility;
		NavLabelDevice.Visibility = visibility;
		UpgradeCard.Visibility = ((compact || AppServices.IsPro) ? Visibility.Collapsed : Visibility.Visible);
		AccountText.Visibility = visibility;
		foreach (Button item in NavItems.Children.OfType<Button>())
		{
			if (item.Content is Grid grid)
			{
				foreach (FrameworkElement item2 in from c in grid.Children.OfType<FrameworkElement>()
					where Grid.GetColumn(c) > 0
					select c)
				{
					item2.Visibility = (compact ? Visibility.Collapsed : ((item2 == SyncActiveDot || item2 == SyncProBadge || item2 == TransferBadge) ? item2.Visibility : Visibility.Visible));
				}
			}
			object value;
			if (!compact)
			{
				value = null;
			}
			else
			{
				Grid obj = item.Content as Grid;
				value = (((object)obj != null) ? obj.Children.OfType<TextBlock>().FirstOrDefault()?.Text : null);
			}
			ToolTipService.SetToolTip(item, value);
		}
		if (!compact)
		{
			OnTransfersChanged();
			OnSyncChanged();
			OnAccountChanged();
		}
	}

	private void OnSearchClick(object sender, RoutedEventArgs e)
	{
		Navigate("search");
	}

	private void OnSearchAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		e.Handled = true;
		if (_current == "search" && ContentFrame.Content is BrowserPage browserPage)
		{
			browserPage.FocusSearch();
		}
		else
		{
			Navigate("search");
		}
	}

	private void OnTransfersAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		e.Handled = true;
		OnToggleTransfers(this, new RoutedEventArgs());
	}

	private void OnAccountClick(object sender, RoutedEventArgs e)
	{
		Navigate("settings");
	}

	private async void OnUpgrade(object sender, RoutedEventArgs e)
	{
		await Dialogs.ShowProAsync(XamlRoot, null);
	}

	private void ShowGlassTrial()
	{
		bool trialRunning = GlassTheme.TrialRunning;
		GlassTrialPill.Visibility = ((!trialRunning) ? Visibility.Collapsed : Visibility.Visible);
		if (trialRunning)
		{
			GlassTrialText.Text = "Silver Glass preview · " + GlassTheme.RemainingText + " left";
		}
	}

	private async void OnGlassUpgrade(object sender, RoutedEventArgs e)
	{
		await GlassTheme.UpgradeAsync(XamlRoot);
	}

	private async void OnGlassEnded(bool trial)
	{
		ShowGlassTrial();
		if ((object)XamlRoot == null)
		{
			return;
		}
		if (VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any((Popup p) => p.Child is ContentDialog))
		{
			ShowToast(trial ? "Silver Glass preview ended - back to Paper" : "Silver Glass needs Clawgram Pro - back to Paper", "\ue790");
			return;
		}
		try
		{
			if (await Dialogs.ConfirmAsync(XamlRoot, trial ? "Your Silver Glass preview has ended" : "Silver Glass is a Pro look", (trial ? "Thanks for trying it! " : "") + "Clawgram is back to the Paper look. Get Clawgram Pro to keep Silver Glass on every device - switch any time in Settings › Interface.", "Get Clawgram Pro"))
			{
				await GlassTheme.UpgradeAsync(XamlRoot);
			}
		}
		catch (Exception)
		{
		}
	}

	private void OnAccountChanged()
	{
		DispatcherQueue.TryEnqueue(ShowAccount);
	}

	private void ShowAccount()
	{
		if (AppServices.AccountId != 0L)
		{
			AccountName.Text = AppServices.AccountName;
			Avatar.DisplayName = AppServices.AccountName;
			string accountPhotoPath = AppServices.AccountPhotoPath;
			if (accountPhotoPath != null && File.Exists(accountPhotoPath) && (object)Avatar.ProfilePicture == null)
			{
				Avatar.ProfilePicture = new BitmapImage(new Uri(accountPhotoPath));
			}
		}
		AccountPlan.Text = "Free for everyone";
		AccountPlan.Foreground = (AppServices.IsPro ? Brushes.Resource("ClawgramGoldBrush") : Brushes.Resource("ClawgramMutedBrush"));
		UpgradeCard.Visibility = ((AppServices.IsPro || _compact) ? Visibility.Collapsed : Visibility.Visible);
		OnSyncChanged();
	}

	private void OnSyncChanged()
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			FolderSyncEngine sync = AppServices.Sync;
			bool flag = AppServices.IsPro && sync != null && sync.Pairs.Any((SyncPair p) => !p.Paused);
			SyncProBadge.Visibility = ((AppServices.IsPro || _compact) ? Visibility.Collapsed : Visibility.Visible);
			SyncActiveDot.Visibility = ((!flag || _compact) ? Visibility.Collapsed : Visibility.Visible);
			SyncActiveDot.Fill = ((sync != null && sync.Status.Running) ? Brushes.Resource("ClawgramAccentBrush") : Brushes.Resource("ClawgramGreenBrush"));
		});
	}

	public void ShowTransfers()
	{
		SetTransfersDrawer(true);
	}

	private void OnToggleTransfers(object sender, RoutedEventArgs e)
	{
		SetTransfersDrawer(TransfersPanel.Visibility != Visibility.Visible);
	}

	private void SetTransfersDrawer(bool open)
	{
		TransfersPanel.Visibility = (open ? Visibility.Visible : Visibility.Collapsed);
		HighlightNav();
	}

	private void OnClearTransfers(object sender, RoutedEventArgs e)
	{
		Transfers.ClearFinished();
	}

	private void OnCancelAll(object sender, RoutedEventArgs e)
	{
		Transfers.CancelAll();
	}

	private void OnRetryFailed(object sender, RoutedEventArgs e)
	{
		Transfers.RetryFailedAsync();
	}

	private void OnCancelTransfer(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is TransferItem transferItem)
		{
			transferItem.Cancel.Cancel();
		}
	}

	private void OnRetryTransfer(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is TransferItem item)
		{
			Transfers.RetryAsync(item);
		}
	}

	private void OnTransferFilter(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is string transferFilter)
		{
			_transferFilter = transferFilter;
		}
		OnTransfersChanged();
	}

	private void OnTransfersChanged()
	{
		int activeCount = Transfers.ActiveCount;
		TransferBadgeText.Text = ((activeCount > 99) ? "99+" : activeCount.ToString());
		TransferBadge.Visibility = ((activeCount <= 0 || _compact) ? Visibility.Collapsed : Visibility.Visible);
		IEnumerable<TransferItem> items = Transfers.Items;
		List<TransferItem> list = (_transferFilter switch
		{
			"active" => items.Where((TransferItem t) => t.IsActive), 
			"failed" => items.Where((TransferItem t) => !t.IsActive && t.Failed), 
			"done" => items.Where((TransferItem t) => !t.IsActive && !t.Failed), 
			_ => items, 
		}).ToList();
		TransferList.ItemsSource = list;
		NoTransfers.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		(Button, string)[] array = new (Button, string)[4]
		{
			(FilterAll, "all"),
			(FilterActive, "active"),
			(FilterFailed, "failed"),
			(FilterDone, "done")
		};
		for (int num = 0; num < array.Length; num++)
		{
			(Button, string) tuple = array[num];
			Button item = tuple.Item1;
			bool flag = tuple.Item2 == _transferFilter;
			item.Background = (flag ? Brushes.Resource("ClawgramInkBrush") : Brushes.Resource("ClawgramCardBrush"));
			item.Foreground = (flag ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush"));
		}
		(string Title, string Detail, double Progress) tuple2 = Transfers.Summary();
		string item2 = tuple2.Title;
		string item3 = tuple2.Detail;
		int failedCount = Transfers.FailedCount;
		TextBlock transferSummary = TransferSummary;
		string text;
		if (activeCount > 0)
		{
			text = item2 + " · " + item3;
		}
		else if (failedCount > 0)
		{
			text = $"{failedCount} {((failedCount == 1) ? "transfer" : "transfers")} failed · use Retry";
		}
		else
		{
			text = ((Transfers.Items.Count > 0) ? "All done" : "Nothing transferring");
		}
		transferSummary.Text = text;
	}

	private void OnBatchFinished(int uploaded, int skipped, int failed, IReadOnlyCollection<string> folders)
	{
		if (uploaded + skipped + failed != 0)
		{
			List<string> list = new List<string>();
			if (uploaded > 0)
			{
				list.Add((uploaded == 1) ? "1 file uploaded" : $"{uploaded} files uploaded");
			}
			if (skipped > 0)
			{
				list.Add($"{skipped} already there");
			}
			if (failed > 0)
			{
				list.Add($"{failed} failed");
			}
			ShowToast(string.Join(" · ", list), (failed > 0) ? "\ue783" : "\ue73e");
			if (ContentFrame.Content is BrowserPage browserPage)
			{
				browserPage.OnUploadsFinished(folders);
			}
			if (ContentFrame.Content is HomePage homePage)
			{
				homePage.Refresh();
			}
		}
	}

	public void ShowToast(string message, string glyph = "\ue73e")
	{
		ToastText.Text = message;
		ToastIcon.Glyph = glyph;
		Toast.Opacity = 1.0;
		_toastTimer?.Stop();
		_toastTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.2)
		};
		_toastTimer.Tick += (object? _, object _) =>
		{
			Toast.Opacity = 0.0;
			_toastTimer?.Stop();
		};
		_toastTimer.Start();
	}

	public void ShowPreview(IReadOnlyList<CloudFile> files, int index)
	{
		Preview.Show(files, index);
	}

	
	
	}
