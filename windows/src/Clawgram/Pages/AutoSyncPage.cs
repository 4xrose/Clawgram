using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Shapes;
using Clawgram.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;
using Clawgram.ViewModels;
using WinRT;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Clawgram.Pages;

public sealed partial class AutoSyncPage : Page
{
	private DispatcherTimer? _clock;

	private bool _loadingInterval;

	private readonly HashSet<string> _expanded = new HashSet<string>();

	private readonly HashSet<string> _badged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private const int MaxListedFiles = 200;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	public AutoSyncPage()
	{
		InitializeComponent();
		Loaded += (object _, RoutedEventArgs _) =>
		{
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed += OnChanged;
			}
			AppServices.PlanChanged += OnChanged;
			_loadingInterval = true;
			int minutes = AppSettings.Current.SyncIntervalMinutes;
			IntervalBox.SelectedItem = IntervalBox.Items.OfType<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => (string)i.Tag == minutes.ToString()) ?? IntervalBox.Items[1];
			_loadingInterval = false;
			BuildQuickPicks();
			Render();
			_clock = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(20L)
			};
			_clock.Tick += (object? obj, object obj2) =>
			{
				Render();
			};
			_clock.Start();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed -= OnChanged;
			}
			AppServices.PlanChanged -= OnChanged;
			_clock?.Stop();
		};
	}

	private void OnChanged()
	{
		DispatcherQueue.TryEnqueue(Render);
	}

	private void Render()
	{
		FolderSyncEngine sync = AppServices.Sync;
		bool isPro = AppServices.IsPro;
		ProGate.Visibility = (isPro ? Visibility.Collapsed : Visibility.Visible);
		BackgroundNote.Text = (AppSettings.Current.RunInBackground ? "•  Closing the window keeps Clawgram syncing in the background from the system tray (change this in Settings)." : "•  Syncing runs while Clawgram is open. Turn on “Keep running in the background” in Settings to sync with the window closed.");
		IReadOnlyList<SyncPair> readOnlyList = sync?.Pairs ?? Array.Empty<SyncPair>();
		PairCount.Text = readOnlyList.Count.ToString();
		EmptyCard.Visibility = ((readOnlyList.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		SyncNowButton.IsEnabled = isPro && readOnlyList.Any((SyncPair p) => !p.Paused);
		PairList.Children.Clear();
		foreach (SyncPair item in readOnlyList)
		{
			PairList.Children.Add(PairCard(item, sync.Status));
		}
		SyncStatus status = sync?.Status;
		bool flag = status?.Running ?? false;
		StatusRing.IsActive = flag;
		StatusIcon.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		bool flag2 = readOnlyList.Any((SyncPair p) => p.LastRunFailed && !p.Paused);
		if (!isPro)
		{
			Status("\ue72e", "#8A8883", "Paused · needs Clawgram Pro", (readOnlyList.Count == 0) ? "Add folders now; they sync once Pro is active." : "Your folders are saved and start syncing the moment Pro is active.");
			return;
		}
		if (readOnlyList.Count == 0)
		{
			Status("\ue895", "#5B8CFF", "Not set up", "Add a folder to start backing it up.");
			return;
		}
		if (flag)
		{
			SyncPair syncPair = readOnlyList.FirstOrDefault((SyncPair p) => p.Id == status.CurrentPair);
			StatusTitle.Text = ((status.Pending == 1) ? "Backing up 1 file…" : $"Backing up {status.Pending} files…");
			StatusDetail.Text = ((syncPair == null) ? "" : (System.IO.Path.GetFileName(syncPair.LocalPath) + " → " + CloudName(syncPair.CloudPath)));
			return;
		}
		if (flag2)
		{
			Status("\ue783", "#F2A33A", "Some files need attention", "They'll be retried on the next check. See the folder below for details.");
			return;
		}
		if (readOnlyList.All((SyncPair p) => p.Paused))
		{
			Status("\ue769", "#8A8883", "All folders paused", "Resume a folder to continue backing it up.");
			return;
		}
		int num = readOnlyList.Sum((SyncPair p) => p.UploadedTotal);
		DateTimeOffset? dateTimeOffset = status?.LastScanAt;
		string text;
		if (dateTimeOffset.HasValue)
		{
			DateTimeOffset valueOrDefault = dateTimeOffset.GetValueOrDefault();
			text = "Checked " + FileKinds.Relative(valueOrDefault);
		}
		else
		{
			text = "Watching for new files";
		}
		dateTimeOffset = status?.NextScanAt;
		string text2;
		if (dateTimeOffset.HasValue)
		{
			DateTimeOffset valueOrDefault2 = dateTimeOffset.GetValueOrDefault();
			if (valueOrDefault2 > DateTimeOffset.UtcNow)
			{
				text2 = " · next check in " + Until(valueOrDefault2);
				goto IL_03be;
			}
		}
		text2 = "";
		goto IL_03be;
		IL_03be:
		Status("\ue73e", "#2FB463", "Up to date", text + text2 + ((num > 0) ? $" · {num:N0} files backed up so far" : ""));
	}

	private void Status(string glyph, string color, string title, string detail)
	{
		StatusIcon.Glyph = glyph;
		string text = Theme.Accent(color);
		StatusIcon.Foreground = Brushes.Solid("#FF" + text);
		StatusHalo.Fill = Brushes.Solid("#" + Theme.ContainerAlpha + text);
		StatusTitle.Text = title;
		StatusDetail.Text = detail;
	}

	private static string Until(DateTimeOffset when)
	{
		TimeSpan timeSpan = when - DateTimeOffset.UtcNow;
		if (!(timeSpan.TotalMinutes >= 60.0))
		{
			if (!(timeSpan.TotalMinutes >= 1.0))
			{
				return "under a minute";
			}
			return $"{(int)timeSpan.TotalMinutes} min";
		}
		return $"{(int)timeSpan.TotalHours} h {timeSpan.Minutes} min";
	}

	private static string CloudName(string path)
	{
		if (!(PathUtil.Normalize(path) == "/"))
		{
			return PathUtil.Normalize(path).TrimStart('/');
		}
		return "My Cloud";
	}

	private UIElement PairCard(SyncPair p, SyncStatus status)
	{
		bool flag = status.Running && status.CurrentPair == p.Id;
		Grid grid = new Grid
		{
			ColumnSpacing = 16.0,
			Padding = new Thickness(18.0),
			CornerRadius = new CornerRadius(22.0),
			Background = Brushes.Resource("ClawgramCardBrush"),
			BorderBrush = Brushes.Resource("ClawgramHairlineBrush"),
			BorderThickness = new Thickness(1.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		Grid grid2 = new Grid
		{
			Width = 52.0,
			Height = 52.0,
			CornerRadius = new CornerRadius(16.0),
			Background = Brushes.Resource("ClawgramPressedBrush")
		};
		grid2.Children.Add(new FontIcon
		{
			Glyph = "\ue8b7",
			FontSize = 22.0,
			Foreground = Brushes.Resource("ClawgramInk2Brush")
		});
		Border item = new Border
		{
			Width = 22.0,
			Height = 22.0,
			CornerRadius = new CornerRadius(11.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0.0, 0.0, -4.0, -4.0),
			Background = ((p.Paused || !AppServices.IsPro) ? Brushes.Resource("ClawgramHighestBrush") : (p.LastRunFailed ? Brushes.Resource("ClawgramAmberBrush") : Brushes.Resource("ClawgramGreenBrush"))),
			Child = new FontIcon
			{
				Glyph = (p.Paused ? "\ue769" : (flag ? "\ue895" : (p.LastRunFailed ? "\ue7ba" : "\ue73e"))),
				FontSize = 10.0,
				Foreground = Brushes.Solid("#FFFFFF")
			}
		};
		grid2.Children.Add(item);
		grid.Children.Add(grid2);
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 3.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		UIElementCollection children = stackPanel.Children;
		TextBlock textBlock = new TextBlock();
		string fileName = System.IO.Path.GetFileName(p.LocalPath);
		textBlock.Text = ((fileName != null && fileName.Length > 0) ? fileName : p.LocalPath);
		textBlock.Style = (Style)Application.Current.Resources["TitleText"];
		textBlock.FontSize = 15.0;
		children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = p.LocalPath,
			Style = (Style)Application.Current.Resources["CaptionText"],
			MaxWidth = 300.0
		});
		stackPanel2.Children.Add(new FontIcon
		{
			Glyph = "\ue72a",
			FontSize = 10.0,
			Foreground = Brushes.Resource("ClawgramMutedBrush")
		});
		stackPanel2.Children.Add(new FolderArt
		{
			Width = 16.0,
			Height = 13.0,
			Accent = "MINT",
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel2.Children.Add(new TextBlock
		{
			Text = CloudName(p.CloudPath),
			Style = (Style)Application.Current.Resources["CaptionText"],
			Foreground = Brushes.Resource("ClawgramInk2Brush")
		});
		stackPanel.Children.Add(stackPanel2);
		string? obj;
		string text;
		string text2;
		if (!p.Paused)
		{
			if (AppServices.IsPro)
			{
				obj = p.LastStatus ?? "Watching for new files";
				DateTimeOffset? lastRunAt = p.LastRunAt;
				if (lastRunAt.HasValue)
				{
					DateTimeOffset valueOrDefault = lastRunAt.GetValueOrDefault();
					if (!flag)
					{
						text = " · " + FileKinds.Relative(valueOrDefault);
						goto IL_0500;
					}
				}
				text = "";
				goto IL_0500;
			}
			text2 = "Waiting for Clawgram Pro";
		}
		else
		{
			text2 = "Paused";
		}
		goto IL_0513;
		IL_0513:
		string text3 = text2;
		stackPanel.Children.Add(new TextBlock
		{
			Text = text3 + ((p.UploadedTotal > 0) ? $" · {p.UploadedTotal:N0} backed up" : "") + (p.IncludeSubfolders ? "" : " · top folder only"),
			Style = (Style)Application.Current.Resources["CaptionText"],
			Foreground = ((p.LastRunFailed && !p.Paused) ? Brushes.Resource("ClawgramAmberBrush") : Brushes.Resource("ClawgramMutedBrush")),
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.None
		});
		if (flag && status.SyncingBack)
		{
			stackPanel.Children.Add(SyncBackProgress(status));
		}
		else if (flag)
		{
			stackPanel.Children.Add(new ProgressBar
			{
				IsIndeterminate = true,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				MaxWidth = 320.0,
				HorizontalAlignment = HorizontalAlignment.Left
			});
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		StackPanel stackPanel3 = new StackPanel
		{
			Spacing = 8.0,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(new Border
		{
			Height = 1.0,
			Background = Brushes.Resource("ClawgramLineBrush")
		});
		stackPanel3.Children.Add(SyncBackRow(p));
		stackPanel3.Children.Add(FilesExpander(p));
		Grid.SetRow(stackPanel3, 1);
		Grid.SetColumnSpan(stackPanel3, 3);
		grid.Children.Add(stackPanel3);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button button = new Button
		{
			Style = (Style)Application.Current.Resources["IconCircleButton"],
			Content = new FontIcon
			{
				Glyph = (p.Paused ? "\ue768" : "\ue769"),
				FontSize = 13.0
			}
		};
		ToolTipService.SetToolTip(button, p.Paused ? "Resume" : "Pause");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Sync?.SetPaused(p.Id, !p.Paused);
		};
		stackPanel4.Children.Add(button);
		Button button2 = new Button
		{
			Style = (Style)Application.Current.Resources["IconCircleButton"],
			Content = new FontIcon
			{
				Glyph = "\ue712",
				FontSize = 13.0
			}
		};
		MenuFlyout menuFlyout = new MenuFlyout
		{
			Items = 
			{
				(MenuFlyoutItemBase)Item("Open on this PC", "\ue838", () =>
				{
					Process.Start(new ProcessStartInfo("explorer.exe", "\"" + p.LocalPath + "\"")
					{
						UseShellExecute = true
					});
				}),
				(MenuFlyoutItemBase)Item("Open cloud folder", "\ue753", () =>
				{
					ShellPage.Current?.OpenFolder(PathUtil.Normalize(p.CloudPath));
				}),
				(MenuFlyoutItemBase)Item("Check now", "\ue72c", () =>
				{
					AppServices.Sync?.Trigger(TimeSpan.Zero);
				}),
				(MenuFlyoutItemBase)new MenuFlyoutSeparator()
			}
		};
		MenuFlyoutItem menuFlyoutItem = Item("Stop syncing", "\ue711", async () =>
		{
			if (await Dialogs.ConfirmAsync(XamlRoot, "Stop syncing “" + System.IO.Path.GetFileName(p.LocalPath) + "”?", "New files won't be backed up any more. Everything already in your cloud stays there.", "Stop syncing"))
			{
				AppServices.Sync?.Remove(p.Id);
			}
		});
		menuFlyoutItem.Foreground = Brushes.Resource("ClawgramRedBrush");
		menuFlyout.Items.Add(menuFlyoutItem);
		button2.Flyout = menuFlyout;
		ToolTipService.SetToolTip(button2, "More");
		stackPanel4.Children.Add(button2);
		Grid.SetColumn(stackPanel4, 2);
		grid.Children.Add(stackPanel4);
		return grid;
		IL_0500:
		text2 = obj + text;
		goto IL_0513;
	}

	private static TextBlock Caption(string text)
	{
		return new TextBlock
		{
			Text = text,
			Style = (Style)Application.Current.Resources["CaptionText"],
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.None
		};
	}

	private static Border ProTag()
	{
		return new Border
		{
			Background = Brushes.Resource("ClawgramAccentContainerBrush"),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = "PRO",
				FontSize = 10.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = Brushes.Resource("ClawgramOnAccentContainerBrush")
			}
		};
	}

	private static UIElement SyncBackProgress(SyncStatus status)
	{
		string text = $"Syncing back {Math.Min(status.Downloaded + 1, status.Downloading)} of {status.Downloading} from the cloud…";
		if (!Theme.IsGlass)
		{
			return new StackPanel
			{
				Spacing = 4.0,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				Children = 
				{
					(UIElement)Caption(text),
					(UIElement)new ProgressBar
					{
						Minimum = 0.0,
						Maximum = status.Downloading,
						Value = status.Downloaded,
						MaxWidth = 320.0,
						HorizontalAlignment = HorizontalAlignment.Left
					}
				}
			};
		}
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Children = { (UIElement)new ProgressRing
			{
				IsActive = true,
				IsIndeterminate = (status.Downloaded == 0),
				Minimum = 0.0,
				Maximum = status.Downloading,
				Value = status.Downloaded,
				Width = 22.0,
				Height = 22.0,
				Foreground = Brushes.Resource("ClawgramAccentBrush")
			} }
		};
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 12.0,
			Foreground = Brushes.Resource("ClawgramAccentBrush"),
			VerticalAlignment = VerticalAlignment.Center
		};
		GlassMotion.Shimmer(textBlock);
		stackPanel.Children.Add(textBlock);
		return stackPanel;
	}

	private UIElement SyncBackRow(SyncPair p)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0
		};
		Grid grid = new Grid
		{
			ColumnSpacing = 12.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Spacing = 2.0
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0
		};
		stackPanel3.Children.Add(new FontIcon
		{
			Glyph = "\ue896",
			FontSize = 13.0,
			Foreground = Brushes.Resource("ClawgramInk2Brush")
		});
		stackPanel3.Children.Add(new TextBlock
		{
			Text = "Sync back",
			FontWeight = FontWeights.Medium,
			FontSize = 13.0
		});
		stackPanel3.Children.Add(ProTag());
		stackPanel2.Children.Add(stackPanel3);
		stackPanel2.Children.Add(Caption((p.SyncBack && !AppServices.IsPro) ? "On, waiting for Clawgram Pro - nothing downloads until Pro is active." : ("Download files that appear in " + CloudName(p.CloudPath) + " to this folder.")));
		grid.Children.Add(stackPanel2);
		ToggleSwitch toggle = new ToggleSwitch
		{
			IsOn = p.SyncBack,
			OnContent = "",
			OffContent = "",
			MinWidth = 0.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(toggle, 1);
		grid.Children.Add(toggle);
		stackPanel.Children.Add(grid);
		Border info = new Border
		{
			Background = Brushes.Resource("ClawgramSunkenBrush"),
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Visibility = ((!p.SyncBack) ? Visibility.Collapsed : Visibility.Visible),
			Child = Caption("One-way and additive: files are only added here, never changed or deleted. If a name is taken by a different file, the cloud copy is saved as “name (cloud)”. Files this PC uploaded are never downloaded back, and a file you delete here isn't downloaded again." + ((p.DownloadedTotal > 0) ? $" {p.DownloadedTotal:N0} synced back so far." : ""))
		};
		GlassMotion.Reveal(info);
		stackPanel.Children.Add(info);
		bool busy = false;
		toggle.Toggled += async (object _, RoutedEventArgs _) =>
		{
			if (busy || toggle.IsOn == p.SyncBack)
			{
				return;
			}
			busy = true;
			try
			{
				bool isOn = toggle.IsOn;
				if (isOn && !AppServices.IsPro)
				{
					toggle.IsOn = false;
					await Dialogs.ShowProAsync(XamlRoot, ProReason.SyncBack);
					return;
				}
				if (isOn)
				{
					bool downloadExisting = await Dialogs.YesNoAsync(XamlRoot, "Also download files already in the cloud folder?", "Yes: everything already in " + CloudName(p.CloudPath) + " comes down to this folder too (files that are already here are skipped).\nNo: only files added to the cloud from now on are downloaded.");
					info.Visibility = Visibility.Visible;
					toggle.IsEnabled = false;
					await AppServices.Sync.SetSyncBackAsync(p.Id, on: true, downloadExisting);
					FileActions.Toast("Sync back is on", "\ue896");
				}
				else
				{
					info.Visibility = Visibility.Collapsed;
					await AppServices.Sync.SetSyncBackAsync(p.Id, on: false, downloadExisting: false);
				}
			}
			catch (Exception e)
			{
				toggle.IsOn = p.SyncBack;
				info.Visibility = ((!p.SyncBack) ? Visibility.Collapsed : Visibility.Visible);
				await Dialogs.AlertAsync(XamlRoot, "Couldn't turn on sync back", Transfers.Friendly(e));
			}
			finally
			{
				toggle.IsEnabled = true;
				busy = false;
			}
		};
		return stackPanel;
	}

	private UIElement FilesExpander(SyncPair p)
	{
		Expander expander = new Expander
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			IsExpanded = _expanded.Contains(p.Id),
			Background = Brushes.Resource("ClawgramSunkenBrush"),
			CornerRadius = new CornerRadius(14.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0
		};
		stackPanel.Children.Add(new FontIcon
		{
			Glyph = "\ue8a5",
			FontSize = 13.0,
			Foreground = Brushes.Resource("ClawgramInk2Brush")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "Files",
			FontWeight = FontWeights.Medium,
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(ProTag());
		expander.Header = stackPanel;
		if (expander.IsExpanded)
		{
			expander.Content = FileList(p);
		}
		expander.Expanding += (Expander _, ExpanderExpandingEventArgs _) =>
		{
			_expanded.Add(p.Id);
			expander.Content = FileList(p);
		};
		expander.Collapsed += (Expander _, ExpanderCollapsedEventArgs _) =>
		{
			_expanded.Remove(p.Id);
		};
		return expander;
	}

	private UIElement FileList(SyncPair p)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 2.0
		};
		if (!AppServices.IsPro)
		{
			stackPanel.Children.Add(Caption("See which files on this PC are already safe in your Telegram cloud - with Clawgram Pro."));
			Button button = new Button
			{
				Content = "See Pro",
				Style = (Style)Application.Current.Resources["CardPillButton"],
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				await Dialogs.ShowProAsync(XamlRoot, ProReason.UploadedBadge);
			};
			stackPanel.Children.Add(button);
			return stackPanel;
		}
		IReadOnlyList<FileInfo> readOnlyList;
		try
		{
			readOnlyList = FolderSyncEngine.LocalFiles(p, 201);
		}
		catch (Exception)
		{
			readOnlyList = Array.Empty<FileInfo>();
		}
		if (readOnlyList.Count == 0)
		{
			stackPanel.Children.Add(Caption(Directory.Exists(p.LocalPath) ? "No files here yet." : "This folder isn't available right now."));
			return stackPanel;
		}
		UploadedIndex uploaded = AppServices.Uploaded;
		int num = 0;
		foreach (FileInfo item in readOnlyList.Take(200))
		{
			bool flag = (uploaded != null && uploaded.IsUploaded(item)) || p.Known.Contains(FolderSyncEngine.KeyOf(p, item));
			if (flag)
			{
				num++;
			}
			stackPanel.Children.Add(FileRow(p, item, flag));
		}
		TextBlock textBlock = Caption((readOnlyList.Count > 200) ? $"Newest {200} files · {num} uploaded" : $"{readOnlyList.Count} {((readOnlyList.Count == 1) ? "file" : "files")} · {num} uploaded");
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
		stackPanel.Children.Insert(0, textBlock);
		return new ScrollViewer
		{
			Content = stackPanel,
			MaxHeight = 320.0,
			Padding = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
	}

	private UIElement FileRow(SyncPair p, FileInfo f, bool isUploaded)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 10.0,
			Padding = new Thickness(4.0, 5.0, 4.0, 5.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		FileKind kind = FileKinds.Of(f.Name, null);
		grid.Children.Add(new FontIcon
		{
			Glyph = FileKinds.GlyphOf(f.Name, kind),
			FontSize = 14.0,
			Foreground = FileKinds.BrushesOf(kind).Fg,
			VerticalAlignment = VerticalAlignment.Center
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = System.IO.Path.GetRelativePath(p.LocalPath, f.FullName),
			FontSize = 13.0,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = TelegramCloud.FormatBytes(f.Length) + " · " + FileKinds.Relative(new DateTimeOffset(f.LastWriteTimeUtc)),
			FontSize = 11.0,
			Foreground = Brushes.Resource("ClawgramMutedBrush")
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		if (isUploaded)
		{
			Border border = new Border
			{
				Width = 22.0,
				Height = 22.0,
				CornerRadius = new CornerRadius(11.0),
				VerticalAlignment = VerticalAlignment.Center,
				Background = Brushes.Resource("ClawgramGreenBrush"),
				Child = new FontIcon
				{
					Glyph = "\ue753",
					FontSize = 11.0,
					Foreground = Brushes.Solid("#FFFFFF")
				}
			};
			ToolTipService.SetToolTip(border, "Uploaded · this version is in your Telegram cloud");
			if (_badged.Add(f.FullName))
			{
				GlassMotion.PopIn(border, Math.Min(_badged.Count, 12) * 25);
			}
			Grid.SetColumn(border, 2);
			grid.Children.Add(border);
		}
		return grid;
	}

	private static MenuFlyoutItem Item(string text, string glyph, Action action)
	{
		MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem();
		menuFlyoutItem.Text = text;
		menuFlyoutItem.Icon = new FontIcon
		{
			Glyph = glyph
		};
		menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
		{
			action();
		};
		return menuFlyoutItem;
	}

	private void BuildQuickPicks()
	{
		QuickGrid.Children.Clear();
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
		(string, string, string, string, string)[] source = new (string, string, string, string, string)[7]
		{
			("Pictures", folderPath2, "\ueb9f", "#6CCB98", "/Pictures"),
			("Screenshots", System.IO.Path.Combine(folderPath2, "Screenshots"), "\uf7ed", "#A08CFF", "/Screenshots"),
			("Camera Roll", System.IO.Path.Combine(folderPath2, "Camera Roll"), "\ue722", "#FF9C5C", "/Camera Roll"),
			("Documents", Environment.GetFolderPath(Environment.SpecialFolder.Personal), "\ue8a5", "#7FA6FF", "/Documents"),
			("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\ue7f4", "#5ED0C6", "/Desktop"),
			("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\ue714", "#E0BC62", "/Videos"),
			("Downloads", System.IO.Path.Combine(folderPath, "Downloads"), "\ue896", "#A9A7A2", "/Downloads")
		};
		HashSet<string> taken = AppServices.Sync?.Pairs.Select((SyncPair p) => p.LocalPath).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
		foreach (var pick in source.Where(((string Name, string Path, string Glyph, string Color, string Cloud) p) => p.Path.Length > 0 && Directory.Exists(p.Path) && !taken.Contains(p.Path)))
		{
			Button button = Cards.ListRow(pick.Item3, pick.Item4, pick.Item1, "Back up to " + pick.Item5.TrimStart('/'), () =>
			{
				AddAsync(pick.Item2, pick.Item5);
			});
			button.Margin = new Thickness(0.0, 0.0, 10.0, 10.0);
			button.Background = Brushes.Resource("ClawgramCardBrush");
			button.CornerRadius = new CornerRadius(20.0);
			QuickGrid.Children.Add(button);
		}
		QuickPanel.Visibility = ((QuickGrid.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private async void OnSeePro(object sender, RoutedEventArgs e)
	{
		await Dialogs.ShowProAsync(XamlRoot, ProReason.FolderSync);
	}

	private void OnSyncNow(object sender, RoutedEventArgs e)
	{
		AppServices.Sync?.Trigger(TimeSpan.Zero);
		FileActions.Toast("Checking your folders…", "\ue895");
	}

	private void OnIntervalChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_loadingInterval && IntervalBox.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, out var result))
		{
			AppSettings.Current.SyncIntervalMinutes = result;
			AppSettings.Current.Save();
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Interval = TimeSpan.FromMinutes(result);
			}
			Render();
		}
	}

	private async void OnAdd(object sender, RoutedEventArgs e)
	{
		FolderPicker folderPicker = new FolderPicker
		{
			SuggestedStartLocation = PickerLocationId.PicturesLibrary,
			FileTypeFilter = { "*" }
		};
		FileActions.InitializePicker(folderPicker);
		StorageFolder storageFolder = await folderPicker.PickSingleFolderAsync();
		if ((object)storageFolder != null)
		{
			await AddAsync(storageFolder.Path, "/" + storageFolder.Name);
		}
	}

	private async Task AddAsync(string localPath, string suggestedCloud)
	{
		bool flag = !AppServices.IsPro;
		if (flag)
		{
			flag = !(await Dialogs.ShowProAsync(XamlRoot, ProReason.FolderSync));
		}
		if (flag && !(await Dialogs.ConfirmAsync(XamlRoot, "Save this folder for later?", "Auto sync runs with Clawgram Pro. You can save the folder now and it starts backing up as soon as Pro is active.", "Save for later")))
		{
			return;
		}
		List<string> folders = new List<string>();
		try
		{
			folders = (await AppServices.Cloud.ListFoldersAsync()).Select((CloudFolder f) => f.Path).ToList();
		}
		catch (Exception)
		{
		}
		string name = System.IO.Path.GetFileName(localPath.TrimEnd(System.IO.Path.DirectorySeparatorChar));
		StackPanel panel = new StackPanel
		{
			Spacing = 16.0,
			MinWidth = 420.0
		};
		panel.Children.Add(new TextBlock
		{
			Text = localPath,
			Foreground = Brushes.Resource("ClawgramMutedBrush"),
			TextWrapping = TextWrapping.Wrap
		});
		ComboBox target = new ComboBox
		{
			Header = "Back up to cloud folder",
			IsEditable = true,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			CornerRadius = new CornerRadius(10.0)
		};
		List<string> options = new List<string> { suggestedCloud };
		options.AddRange(folders.Where((string f) => !f.Equals(suggestedCloud, StringComparison.OrdinalIgnoreCase)));
		options.Add("/");
		foreach (string item in options)
		{
			target.Items.Add((item == "/") ? "My Cloud (root)" : item.TrimStart('/'));
		}
		target.SelectedIndex = 0;
		panel.Children.Add(target);
		TextBlock existsNote = new TextBlock
		{
			FontSize = 12.0,
			Foreground = Brushes.Resource("ClawgramMutedBrush"),
			TextWrapping = TextWrapping.Wrap
		};
		panel.Children.Add(existsNote);
		target.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			DispatcherQueue.TryEnqueue(UpdateNote);
		};
		target.TextSubmitted += (ComboBox _, ComboBoxTextSubmittedEventArgs _) =>
		{
			UpdateNote();
		};
		UpdateNote();
		ToggleSwitch existing = new ToggleSwitch
		{
			Header = "Also upload files already in this folder",
			OnContent = "Yes - back up everything now",
			OffContent = "No - only new files from now on",
			IsOn = true
		};
		ToggleSwitch subfolders = new ToggleSwitch
		{
			Header = "Include sub-folders",
			OnContent = "Yes - keep the folder structure",
			OffContent = "No - top folder only",
			IsOn = true
		};
		panel.Children.Add(existing);
		panel.Children.Add(subfolders);
		int num = await Task.Run(() =>
		{
			try
			{
				return Directory.EnumerateFiles(localPath, "*", SearchOption.AllDirectories).Take(100001).Count();
			}
			catch (Exception)
			{
				return -1;
			}
		});
		if (num >= 0)
		{
			panel.Children.Add(new TextBlock
			{
				Text = ((num > 100000) ? "This folder has more than 100,000 files - the first backup can take a long time." : $"This folder has {num:N0} files."),
				FontSize = 12.0,
				Foreground = Brushes.Resource("ClawgramMutedBrush")
			});
		}
		if (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = "Auto sync “" + name + "”",
			Content = panel,
			PrimaryButtonText = "Sync here",
			CloseButtonText = "Cancel",
			DefaultButton = ContentDialogButton.Primary,
			RequestedTheme = Theme.Element,
			CornerRadius = new CornerRadius(24.0),
			PrimaryButtonStyle = (Style)Application.Current.Resources["AccentButtonStyle"]
		}.ShowAsync() != ContentDialogResult.Primary)
		{
			return;
		}
		string text = target.Text?.Trim() ?? "";
		if (target.SelectedIndex >= 0 && target.SelectedIndex < options.Count && target.SelectedItem as string == text)
		{
			text = options[target.SelectedIndex];
		}
		string cloud = ((text.StartsWith("My Cloud", StringComparison.OrdinalIgnoreCase) || text == "/") ? "/" : PathUtil.Normalize("/" + text.Trim('/')));
		if (cloud != "/")
		{
			string text2 = PathUtil.ValidateName(PathUtil.NameOf(cloud));
			if (text2 != null)
			{
				await Dialogs.AlertAsync(XamlRoot, "Check the folder name", text2);
				return;
			}
		}
		try
		{
			bool includeExisting = existing.IsOn;
			bool includeSub = subfolders.IsOn;
			await Task.Run(() => AppServices.Sync.Assign(localPath, cloud, includeExisting, includeSub));
			FileActions.Toast(AppServices.IsPro ? ("Syncing " + name + " → " + CloudName(cloud)) : ("Saved · " + name + " syncs when Pro is active"), "\ue895");
			BuildQuickPicks();
			Render();
		}
		catch (Exception ex2)
		{
			XamlRoot xamlRoot = XamlRoot;
			flag = ((ex2 is InvalidOperationException || ex2 is DirectoryNotFoundException) ? true : false);
			await Dialogs.AlertAsync(xamlRoot, "Couldn't add this folder", flag ? ex2.Message : Transfers.Friendly(ex2));
		}
		void UpdateNote()
		{
			string text3 = target.Text?.Trim() ?? "";
			string path = (text3.StartsWith("My Cloud", StringComparison.OrdinalIgnoreCase) ? "/" : PathUtil.Normalize("/" + text3.Trim('/')));
			TextBlock textBlock = existsNote;
			string text4;
			if (path == "/")
			{
				text4 = "Files go to the root of your cloud (Saved Messages).";
			}
			else
			{
				text4 = (folders.Any((string f) =>
				{
					string text5 = PathUtil.TopLevelOf(path);
					return f.Equals((text5 != null) ? ("/" + text5) : path, StringComparison.OrdinalIgnoreCase);
				}) ? "Files go into this existing folder." : "A new cloud folder will be created on the first backup.");
			}
			textBlock.Text = text4;
		}
	}

	
	
	}
