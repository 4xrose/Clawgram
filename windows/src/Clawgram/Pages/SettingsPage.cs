using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media.Imaging;
using Clawgram.Core.Cloud;
using Clawgram.Core.Vault;
using Clawgram.Security;
using Clawgram.ViewModels;
using WinRT;
using Windows.Security.Credentials.UI;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Clawgram.Pages;

public sealed partial class SettingsPage : Page
{
	private bool _init;

	private bool _glassBusy;

	private static readonly string[] CacheDirs = new string[8] { "documents", "thumbnails", "photos", "videos", "music", "animations", "temp", "profile_photos" };

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	private static AppSettings Settings => AppSettings.Current;

	private void ShowVaultSettings()
	{
		bool isUnlocked = VaultHost.IsUnlocked;
		VaultSettingsHint.Visibility = (isUnlocked ? Visibility.Collapsed : Visibility.Visible);
		FrameworkElement[] array = new FrameworkElement[3] { VaultPinRow, VaultRecoveryRow, VaultHelloRow };
		foreach (FrameworkElement obj in array)
		{
			obj.Opacity = (isUnlocked ? 1.0 : 0.5);
			if (!(obj is Grid grid))
			{
				continue;
			}
			foreach (Control item in grid.Children.OfType<Control>())
			{
				item.IsEnabled = isUnlocked;
			}
		}
		VaultHelloToggle.IsOn = VaultHost.HasHelloKey;
		ComboBox vaultLockBox = VaultLockBox;
		int vaultAutoLockMinutes = Settings.VaultAutoLockMinutes;
		int i = ((vaultAutoLockMinutes > 0) ? ((vaultAutoLockMinutes > 5) ? 3 : ((vaultAutoLockMinutes == 1) ? 1 : 2)) : 0);
		vaultLockBox.SelectedIndex = i;
	}

	private async void OnVaultChangePin(object sender, RoutedEventArgs e)
	{
		VaultService vault = VaultHost.Service;
		if (!vault.IsUnlocked || !(await VaultDialogs.ConfirmCurrentPinAsync(XamlRoot, vault, "Change vault PIN")))
		{
			return;
		}
		string text = await VaultDialogs.AskNewPinAsync(XamlRoot, "New vault PIN", "Use the new PIN or password on Android and the web too.");
		if (text != null)
		{
			try
			{
				await vault.ChangePasswordAsync(text);
				FileActions.Toast("Vault PIN changed", "\ue72e");
			}
			catch (Exception e2)
			{
				await Dialogs.AlertAsync(XamlRoot, "Couldn't change the PIN", VaultTransfers.Friendly(e2));
			}
		}
	}

	private async void OnVaultNewRecovery(object sender, RoutedEventArgs e)
	{
		VaultService vault = VaultHost.Service;
		if (!vault.IsUnlocked || !(await VaultDialogs.ConfirmCurrentPinAsync(XamlRoot, vault, "Create a new recovery key")))
		{
			return;
		}
		try
		{
			string key = await vault.NewRecoveryKeyAsync();
			if (VaultHost.HasHelloKey)
			{
				VaultHost.EnrolHello();
			}
			await VaultDialogs.ShowRecoveryKeyAsync(XamlRoot, key);
		}
		catch (Exception e2)
		{
			await Dialogs.AlertAsync(XamlRoot, "Couldn't create a recovery key", VaultTransfers.Friendly(e2));
		}
	}

	private async void OnVaultHelloToggled(object sender, RoutedEventArgs e)
	{
		if (_init)
		{
			return;
		}
		if (!VaultHelloToggle.IsOn)
		{
			VaultHost.ForgetHello();
			return;
		}
		UserConsentVerifierAvailability userConsentVerifierAvailability = await HelloGate.CheckAvailabilityAsync();
		if (userConsentVerifierAvailability != UserConsentVerifierAvailability.Available)
		{
			await Dialogs.AlertAsync(XamlRoot, "Windows Hello", HelloGate.Explain(userConsentVerifierAvailability));
			Revert(on: false);
			return;
		}
		bool flag = !VaultHost.IsUnlocked;
		if (!flag)
		{
			flag = !(await VaultPage.EnrolHelloAsync());
		}
		if (flag)
		{
			Revert(on: false);
		}
		else
		{
			FileActions.Toast("Windows Hello can now unlock the vault on this PC", "\ueb68");
		}
	}

	private void Revert(bool on)
	{
		_init = true;
		VaultHelloToggle.IsOn = on;
		_init = false;
	}

	private void OnVaultLockChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_init && VaultLockBox.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			Settings.VaultAutoLockMinutes = int.Parse(tag, CultureInfo.InvariantCulture);
			Settings.Save();
		}
	}

	public SettingsPage()
	{
		InitializeComponent();
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			AppServices.PlanChanged += OnPlanChanged;
			AppServices.AccountChanged += OnPlanChanged;
			GlassTheme.Changed += ShowInterface;
			GlassTheme.Tick += ShowInterface;
			ShowInterface();
			VersionText.Text = "Version " + AppServices.AppVersion + " · TDLib 1.8.67 · " + (Startup.IsPackaged ? "Store install" : "Desktop install");
			_init = true;
			BackgroundToggle.IsOn = Settings.RunInBackground;
			StartupToggle.IsOn = Settings.StartWithWindows;
			NotifyToggle.IsOn = Settings.SyncNotifications;
			ConfirmToggle.IsOn = Settings.ConfirmBeforeDelete;
			GlassMotion.Reveal(FreeUpInfo);
			FreeUpToggle.IsOn = Settings.FreeUpSpaceAfterUpload;
			FreeUpInfo.Visibility = ((!FreeUpToggle.IsOn) ? Visibility.Collapsed : Visibility.Visible);
			ParallelBox.SelectedIndex = Math.Clamp(Settings.ParallelUploads, 1, 6) - 1;
			LockToggle.IsOn = Settings.AppLockEnabled;
			ComboBox lockAfterBox = LockAfterBox;
			int appLockAfterMinutes = Settings.AppLockAfterMinutes;
			int selectedIndex = ((appLockAfterMinutes > 0) ? ((appLockAfterMinutes > 5) ? 3 : ((appLockAfterMinutes == 1) ? 1 : 2)) : 0);
			lockAfterBox.SelectedIndex = selectedIndex;
			LockAfterRow.Opacity = (Settings.AppLockEnabled ? 1.0 : 0.5);
			LockAfterBox.IsEnabled = Settings.AppLockEnabled;
			ShowTheme();
			ShowVaultSettings();
			_init = false;
			DownloadFolderText.Text = Settings.EffectiveDownloadFolder;
			BuildShortcuts();
			ShowAccount();
			ShowPlan();
			MeasureCacheAsync();
			try
			{
				if (AppServices.AccountId != 0L)
				{
					await AppServices.RefreshPlanAsync();
				}
				else
				{
					await AppServices.EnsureAccountAsync();
				}
				ShowAccount();
			}
			catch (Exception)
			{
			}
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.PlanChanged -= OnPlanChanged;
			AppServices.AccountChanged -= OnPlanChanged;
			GlassTheme.Changed -= ShowInterface;
			GlassTheme.Tick -= ShowInterface;
		};
	}

	private void ShowInterface()
	{
		bool flag = Settings.UiTheme == UiTheme.SilverGlass && GlassTheme.IsEffective;
		(Button, FontIcon, bool)[] array = new (Button, FontIcon, bool)[2]
		{
			(UiPaper, UiPaperCheck, !flag),
			(UiGlass, UiGlassCheck, flag)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Button, FontIcon, bool) tuple = array[i];
			Button item = tuple.Item1;
			FontIcon item2 = tuple.Item2;
			bool item3 = tuple.Item3;
			item.BorderBrush = (item3 ? Brushes.Resource("ClawgramInkBrush") : Brushes.Resource("ClawgramHairlineBrush"));
			item2.Visibility = ((!item3) ? Visibility.Collapsed : Visibility.Visible);
		}
		ThemeTrialState trialState = GlassTheme.TrialState;
		bool flag2 = false;
		string text;
		if (GlassTheme.IsPro)
		{
			text = (flag ? "On · included with Clawgram Pro" : "Included with Clawgram Pro");
		}
		else if (GlassTheme.TrialRunning)
		{
			text = "Preview · " + GlassTheme.RemainingText + " left";
			flag2 = true;
		}
		else
		{
			switch (trialState)
			{
			case ThemeTrialState.Available:
				text = "Try free for 10 min";
				break;
			case ThemeTrialState.Active:
				text = "Preview · " + GlassTheme.RemainingText + " left - tap to switch back";
				flag2 = true;
				break;
			default:
				text = "Pro only · your free preview is used";
				flag2 = true;
				break;
			}
		}
		UiGlassStatus.Text = text;
		UiGlassStatus.Foreground = (GlassTheme.TrialRunning ? Brushes.Resource("ClawgramAccentBrush") : Brushes.Resource("ClawgramMutedBrush"));
		UiGlassActions.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		UiGlass.IsEnabled = !_glassBusy;
	}

	private void OnUiPaper(object sender, RoutedEventArgs e)
	{
		UiGlassError.IsOpen = false;
		GlassTheme.SelectPaper();
		ShowInterface();
	}

	private async void OnUiGlass(object sender, RoutedEventArgs e)
	{
		if (_glassBusy)
		{
			return;
		}
		UiGlassError.IsOpen = false;
		if (GlassTheme.Allowed || GlassTheme.TrialState != ThemeTrialState.Expired)
		{
			await SelectGlassAsync();
			return;
		}
		await GlassTheme.UpgradeAsync(XamlRoot);
		if (GlassTheme.IsPro)
		{
			await SelectGlassAsync();
		}
	}

	private async Task SelectGlassAsync()
	{
		_glassBusy = true;
		ShowInterface();
		try
		{
			if (AppServices.AccountId == 0L)
			{
				try
				{
					await AppServices.EnsureAccountAsync();
				}
				catch (Exception)
				{
				}
			}
			var (selectResult, text) = await GlassTheme.SelectGlassAsync();
			switch (selectResult)
			{
			case GlassTheme.SelectResult.NeedsPro:
				await GlassTheme.UpgradeAsync(XamlRoot);
				break;
			case GlassTheme.SelectResult.Failed:
				UiGlassError.Message = text ?? "Couldn't start the Silver Glass preview.";
				UiGlassError.IsOpen = true;
				break;
			}
		}
		finally
		{
			_glassBusy = false;
			ShowInterface();
		}
	}

	private async void OnUiGlassUpgrade(object sender, RoutedEventArgs e)
	{
		await GlassTheme.UpgradeAsync(XamlRoot);
	}

	private void OnPlanChanged()
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			ShowPlan();
			ShowAccount();
		});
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
			List<string> list = new List<string>();
			string accountPhone = AppServices.AccountPhone;
			if (accountPhone != null && accountPhone.Length > 0)
			{
				list.Add("+" + accountPhone.TrimStart('+'));
			}
			string accountUsername = AppServices.AccountUsername;
			if (accountUsername != null && accountUsername.Length > 0)
			{
				list.Add("@" + accountUsername);
			}
			AccountDetail.Text = string.Join("  •  ", list);
		}
	}

	private void ShowPlan()
	{
		// Clawgram is free for everyone: every feature is unlocked for all accounts.
		PlanBadgeText.Text = "For everyone";
		RedeemPanel.Visibility = Visibility.Collapsed;
		PlanBadge.Background = Brushes.Resource("ClawgramGreenBrush");
		PlanText.Text = "Everything is unlocked for everyone - automatic backup, unlimited folders, every folder colour and the Private Vault. No subscription, no codes, free forever.";
		int num = AppServices.Sync?.Pairs.Count ?? 0;
		SyncSummary.Text = ((num == 0) ? "No folders set up yet." : num + " " + ((num == 1) ? "folder" : "folders") + " · checks every " + Settings.SyncIntervalMinutes + " min and whenever files change.");
	}

	private void BuildShortcuts()
	{
		Shortcuts.Children.Clear();
		(string, string)[] array = new (string, string)[12]
		{
			("Ctrl+F", "Search"),
			("Ctrl+U", "Upload files"),
			("Ctrl+Shift+N", "New folder"),
			("F5", "Sync now"),
			("Enter", "Open"),
			("F2", "Rename"),
			("Delete", "Delete"),
			("Backspace", "Up one folder"),
			("Ctrl+A", "Select all"),
			("Ctrl+J", "Transfers"),
			("← / →", "Previous / next in preview"),
			("Esc", "Close preview")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 10.0
			};
			stackPanel.Children.Add(new Border
			{
				Background = Brushes.Resource("ClawgramPressedBrush"),
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
				MinWidth = 54.0,
				Child = new TextBlock
				{
					Text = item,
					FontSize = 12.0,
					FontWeight = FontWeights.SemiBold,
					HorizontalAlignment = HorizontalAlignment.Center
				}
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = item2,
				FontSize = 13.0,
				Foreground = Brushes.Resource("ClawgramInk2Brush"),
				VerticalAlignment = VerticalAlignment.Center
			});
			Shortcuts.Children.Add(stackPanel);
		}
	}

	private void OnBackgroundToggled(object sender, RoutedEventArgs e)
	{
		if (!_init)
		{
			Settings.RunInBackground = BackgroundToggle.IsOn;
			Settings.Save();
		}
	}

	private async void OnStartupToggled(object sender, RoutedEventArgs e)
	{
		if (_init)
		{
			return;
		}
		bool want = StartupToggle.IsOn;
		if (!(await Startup.SetAsync(want)) & want)
		{
			_init = true;
			StartupToggle.IsOn = false;
			_init = false;
			await Dialogs.AlertAsync(XamlRoot, "Couldn't turn on start-up", "Windows didn't allow Clawgram to start automatically. Check Settings › Apps › Startup.");
			return;
		}
		Settings.StartWithWindows = want;
		if (want)
		{
			AppSettings settings = Settings;
			bool runInBackground = (BackgroundToggle.IsOn = true);
			settings.RunInBackground = runInBackground;
		}
		Settings.Save();
	}

	private void SetLockToggle(bool on)
	{
		_init = true;
		LockToggle.IsOn = on;
		_init = false;
		LockAfterRow.Opacity = (on ? 1.0 : 0.5);
		LockAfterBox.IsEnabled = on;
	}

	private async void OnLockToggled(object sender, RoutedEventArgs e)
	{
		if (_init)
		{
			return;
		}
		bool want = LockToggle.IsOn;
		LockToggle.IsEnabled = false;
		try
		{
			UserConsentVerifierAvailability userConsentVerifierAvailability = await HelloGate.CheckAvailabilityAsync();
			if (userConsentVerifierAvailability != UserConsentVerifierAvailability.Available)
			{
				if (!want)
				{
					Settings.AppLockEnabled = false;
					Settings.Save();
					SetLockToggle(on: false);
				}
				else
				{
					SetLockToggle(on: false);
					await Dialogs.AlertAsync(XamlRoot, "Windows Hello isn't set up", HelloGate.Explain(userConsentVerifierAvailability));
				}
			}
			else if (!(await HelloGate.VerifyAsync(want ? "Confirm it's you to lock Clawgram with Windows Hello" : "Confirm it's you to turn off the Clawgram lock")))
			{
				SetLockToggle(!want);
			}
			else
			{
				Settings.AppLockEnabled = want;
				Settings.Save();
				SetLockToggle(want);
				FileActions.Toast(want ? "Clawgram is now locked with Windows Hello" : "App lock turned off");
			}
		}
		finally
		{
			LockToggle.IsEnabled = true;
		}
	}

	private void OnLockAfterChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_init && LockAfterBox.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			Settings.AppLockAfterMinutes = int.Parse(tag);
			Settings.Save();
		}
	}

	private void OnNotifyToggled(object sender, RoutedEventArgs e)
	{
		if (!_init)
		{
			Settings.SyncNotifications = NotifyToggle.IsOn;
			Settings.Save();
		}
	}

	private void OnConfirmToggled(object sender, RoutedEventArgs e)
	{
		if (!_init)
		{
			Settings.ConfirmBeforeDelete = ConfirmToggle.IsOn;
			Settings.Save();
		}
	}

	private async void OnFreeUpToggled(object sender, RoutedEventArgs e)
	{
		if (_init)
		{
			return;
		}
		bool want = FreeUpToggle.IsOn;
		if (want && !AppServices.IsPro)
		{
			_init = true;
			FreeUpToggle.IsOn = false;
			_init = false;
			await Dialogs.ShowProAsync(XamlRoot, ProReason.FreeUpSpace);
			return;
		}
		bool flag = want;
		if (flag)
		{
			flag = !(await Dialogs.ConfirmAsync(XamlRoot, "Free up space after upload?", "Once each file is safely in your Clawgram cloud, the copy on this PC moves to the Recycle Bin. You can restore it from there, or download it again from the cloud.", "Turn on"));
		}
		if (flag)
		{
			_init = true;
			FreeUpToggle.IsOn = false;
			_init = false;
		}
		else
		{
			Settings.FreeUpSpaceAfterUpload = want;
			Settings.Save();
			FreeUpInfo.Visibility = ((!want) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void OnThemeClick(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is string value && Enum.TryParse<AppTheme>(value, out var result) && result != Settings.Theme)
		{
			Settings.Theme = result;
			Settings.Save();
			ShowTheme();
			Theme.Apply(result);
		}
	}

	private void ShowTheme()
	{
		(Button, AppTheme)[] array = new (Button, AppTheme)[3]
		{
			(ThemeSystem, AppTheme.System),
			(ThemeLight, AppTheme.Light),
			(ThemeDark, AppTheme.Dark)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Button, AppTheme) tuple = array[i];
			Button item = tuple.Item1;
			bool flag = tuple.Item2 == Settings.Theme;
			item.Background = (flag ? Brushes.Resource("ClawgramInkBrush") : Brushes.Resource("ClawgramCardBrush"));
			item.Foreground = (flag ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush"));
		}
	}

	private void OnParallelChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_init && ParallelBox.SelectedIndex >= 0)
		{
			Settings.ParallelUploads = ParallelBox.SelectedIndex + 1;
			Settings.Save();
		}
	}

	private void OnManageSync(object sender, RoutedEventArgs e)
	{
		ShellPage.Current?.Navigate("sync");
	}

	private async void OnChangeDownloads(object sender, RoutedEventArgs e)
	{
		FolderPicker folderPicker = new FolderPicker
		{
			SuggestedStartLocation = PickerLocationId.Downloads,
			FileTypeFilter = { "*" }
		};
		FileActions.InitializePicker(folderPicker);
		StorageFolder storageFolder = await folderPicker.PickSingleFolderAsync();
		if ((object)storageFolder != null)
		{
			Settings.DownloadFolder = storageFolder.Path;
			Settings.Save();
			DownloadFolderText.Text = Settings.EffectiveDownloadFolder;
		}
	}

	private void OnOpenDownloads(object sender, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Settings.EffectiveDownloadFolder + "\"")
		{
			UseShellExecute = true
		});
	}

	private void OnOpenData(object sender, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppServices.DataDirectory + "\"")
		{
			UseShellExecute = true
		});
	}

	private async void OnRedeem(object sender, RoutedEventArgs e)
	{
		string code = CodeBox.Text.Trim();
		if (code.Length == 0)
		{
			return;
		}
		RedeemButton.IsEnabled = false;
		RedeemResult.IsOpen = false;
		try
		{
			await AppServices.EnsureAccountAsync();
			Entitlement entitlement = await AppServices.RedeemAsync(code);
			RedeemResult.Severity = InfoBarSeverity.Success;
			InfoBar redeemResult = RedeemResult;
			string message = entitlement.Message;
			redeemResult.Message = ((message != null && message.Length > 0) ? message : "Code applied - Clawgram Pro is active.");
			CodeBox.Text = "";
		}
		catch (Exception ex)
		{
			RedeemResult.Severity = InfoBarSeverity.Error;
			RedeemResult.Message = ((ex is CloudException) ? ex.Message : Transfers.Friendly(ex));
		}
		finally
		{
			RedeemResult.IsOpen = true;
			RedeemButton.IsEnabled = true;
		}
	}

	private async void OnSignOut(object sender, RoutedEventArgs e)
	{
		if (await Dialogs.ConfirmAsync(XamlRoot, "Sign out?", "This PC will be disconnected from your Telegram account and auto sync stops. Your files stay in Telegram.", "Sign out", destructive: true))
		{
			try
			{
				AppServices.Sync?.Stop();
				await AppServices.Session.LogOutAsync();
			}
			catch (Exception e2)
			{
				await Dialogs.AlertAsync(XamlRoot, "Couldn't sign out", Transfers.Friendly(e2));
			}
		}
	}

	private async void OnFindDuplicates(object sender, RoutedEventArgs e)
	{
		if (AppServices.Cloud == null)
		{
			return;
		}
		FindDuplicatesButton.IsEnabled = false;
		DuplicatesText.Text = "Scanning your cloud…";
		try
		{
			IReadOnlyList<CloudFile> everything = await AppServices.Cloud.ListEverythingAsync(force: true);
			DuplicateReport report = DuplicateFinder.Find(everything);
			if (report.IsEmpty)
			{
				DuplicatesText.Text = "No duplicates found";
				await Dialogs.AlertAsync(XamlRoot, "No duplicates", "Every file in your cloud is stored only once.");
				return;
			}
			string copies = ((report.ExtraCopies == 1) ? "extra copy" : "extra copies");
			DuplicatesText.Text = $"{report.ExtraCopies} {copies} · {TelegramCloud.FormatBytes(report.ReclaimableBytes)} reclaimable";
			await Dialogs.ContentAsync(XamlRoot, "Duplicate files", BuildDuplicateView(report));
		}
		catch (Exception ex)
		{
			DuplicatesText.Text = "Scan failed";
			await Dialogs.AlertAsync(XamlRoot, "Couldn't scan for duplicates", Transfers.Friendly(ex));
		}
		finally
		{
			FindDuplicatesButton.IsEnabled = true;
		}
	}

	private static UIElement BuildDuplicateView(DuplicateReport report)
	{
		StackPanel panel = new StackPanel { Spacing = 14 };
		panel.Children.Add(new TextBlock
		{
			Text = $"{report.GroupCount} duplicate {((report.GroupCount == 1) ? "set" : "sets")} · {report.FileCount} files · {TelegramCloud.FormatBytes(report.ReclaimableBytes)} reclaimable",
			TextWrapping = TextWrapping.Wrap,
			FontWeight = FontWeights.SemiBold
		});
		foreach (DuplicateGroup group in report.Groups.Take(25))
		{
			StackPanel card = new StackPanel { Spacing = 3 };
			card.Children.Add(new TextBlock
			{
				Text = $"{group.Name} · {TelegramCloud.FormatBytes(group.SizeBytes)} · {group.Copies} copies",
				TextWrapping = TextWrapping.Wrap,
				FontWeight = FontWeights.SemiBold
			});
			bool first = true;
			foreach (CloudFile copy in group.Files)
			{
				card.Children.Add(new TextBlock
				{
					Text = (first ? "Keep  " : "Copy  ") + copy.VirtualPath + "  ·  " + FileKinds.Relative(copy.Date),
					TextWrapping = TextWrapping.Wrap,
					FontSize = 13
				});
				first = false;
			}
			panel.Children.Add(card);
		}
		if (report.GroupCount > 25)
		{
			panel.Children.Add(new TextBlock
			{
				Text = $"+ {report.GroupCount - 25} more duplicate sets",
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13
			});
		}
		return new ScrollViewer
		{
			Content = panel,
			MaxHeight = 460,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
	}

	private async Task MeasureCacheAsync()
	{
		long bytes = await Task.Run(() =>
		{
			long num = 0L;
			foreach (string item in CacheRoots())
			{
				if (Directory.Exists(item))
				{
					num += new DirectoryInfo(item).EnumerateFiles("*", SearchOption.AllDirectories).Sum((Func<FileInfo, long>)SafeLength);
				}
			}
			return num;
		});
		CacheText.Text = TelegramCloud.FormatBytes(bytes) + " used on this PC";
	}

	private static long SafeLength(FileInfo f)
	{
		try
		{
			return f.Length;
		}
		catch (IOException)
		{
			return 0L;
		}
	}

	private static IEnumerable<string> CacheRoots()
	{
		string files = Path.Combine(AppServices.DataDirectory, "tdlib", "files");
		string[] cacheDirs = CacheDirs;
		foreach (string path in cacheDirs)
		{
			yield return Path.Combine(files, path);
		}
		yield return AppServices.OpenDirectory;
	}

	private async void OnClearCache(object sender, RoutedEventArgs e)
	{
		ClearCacheButton.IsEnabled = false;
		try
		{
			try
			{
				await AppServices.Session.Client.SendAsync(new JsonObject
				{
					["@type"] = "optimizeStorage",
					["size"] = 0,
					["ttl"] = 0,
					["count"] = 0,
					["immunity_delay"] = 0,
					["file_types"] = null,
					["chat_ids"] = null,
					["exclude_chat_ids"] = null,
					["return_deleted_file_statistics"] = false,
					["chat_limit"] = 0
				});
			}
			catch (Exception)
			{
			}
			await Task.Run(() =>
			{
				try
				{
					Directory.Delete(AppServices.OpenDirectory, recursive: true);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			});
			AppServices.Cloud.InvalidateCaches();
			FileActions.Toast("Cache cleared");
		}
		finally
		{
			ClearCacheButton.IsEnabled = true;
			await MeasureCacheAsync();
		}
	}

	
	
	}
