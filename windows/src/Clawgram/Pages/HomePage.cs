using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Clawgram.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;
using Clawgram.ViewModels;
using WinRT;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
using Windows.System;

namespace Clawgram.Pages;

public sealed partial class HomePage : Page
{
	private const int RecentCount = 7;

	private int _version;

	private IReadOnlyList<CloudFolder> _folders = Array.Empty<CloudFolder>();

	private IReadOnlyList<CloudFile> _files = Array.Empty<CloudFile>();

	private const double MaxColumnWidth = 1100.0;

	private double _fittedWidth = -1.0;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	public HomePage()
	{
		InitializeComponent();
		KeyboardAccelerators.Add(Accel(VirtualKey.F5, () =>
		{
			LoadAsync(force: true);
		}));
		Scroller.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			FitColumn();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			FitColumn();
			XamlRoot xamlRoot = XamlRoot;
			if ((object)xamlRoot != null)
			{
				xamlRoot.Changed += OnRootChanged;
			}
			AppServices.AccountChanged += OnAccountChanged;
			AppServices.Cloud.ThumbnailReady += OnThumbnailReady;
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed += OnSyncChanged;
			}
			ShowGreeting();
			BuildLibrary();
			OnSyncChanged();
			LoadAsync(force: false);
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			XamlRoot xamlRoot = XamlRoot;
			if ((object)xamlRoot != null)
			{
				xamlRoot.Changed -= OnRootChanged;
			}
			AppServices.AccountChanged -= OnAccountChanged;
			AppServices.Cloud.ThumbnailReady -= OnThumbnailReady;
			FolderSyncEngine sync = AppServices.Sync;
			if (sync != null)
			{
				sync.Changed -= OnSyncChanged;
			}
		};
	}

	private static KeyboardAccelerator Accel(VirtualKey key, Action a)
	{
		KeyboardAccelerator keyboardAccelerator = new KeyboardAccelerator();
		keyboardAccelerator.Key = key;
		keyboardAccelerator.Invoked += (KeyboardAccelerator _, KeyboardAcceleratorInvokedEventArgs e) =>
		{
			e.Handled = true;
			a();
		};
		return keyboardAccelerator;
	}

	public void Refresh()
	{
		LoadAsync(force: false);
	}

	private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
	{
		DispatcherQueue.TryEnqueue(FitColumn);
	}

	private void FitColumn()
	{
		double num = Scroller.ActualWidth;
		if (num <= 0.0)
		{
			return;
		}
		try
		{
			XamlRoot xamlRoot = XamlRoot;
			if ((object)xamlRoot != null && xamlRoot.Size.Width > 0.0)
			{
				double x = Scroller.TransformToVisual(null).TransformPoint(new Point(0f, 0f)).X;
				double num2 = xamlRoot.Size.Width;
				FrameworkElement frameworkElement = VisualTreeHelper.GetParent(this) as FrameworkElement;
				while ((object)frameworkElement != null)
				{
					if (!(frameworkElement.ActualWidth <= 0.0))
					{
						double x2 = frameworkElement.TransformToVisual(null).TransformPoint(new Point(0f, 0f)).X;
						num2 = Math.Min(num2, x2 + frameworkElement.ActualWidth);
					}
					frameworkElement = VisualTreeHelper.GetParent(frameworkElement) as FrameworkElement;
				}
				double num3 = num2 - Math.Max(0.0, x);
				if (num3 < num - 1.0)
				{
					num = num3;
				}
			}
		}
		catch (Exception)
		{
		}
		num = Math.Max(300.0, num);
		if (!(Math.Abs(num - _fittedWidth) < 0.5))
		{
			_fittedWidth = num;
			double num4 = Math.Min(1100.0, num);
			Column.Width = num4;
			Column.Margin = new Thickness(Math.Max(0.0, Math.Floor((num - num4) / 2.0)), 0.0, 0.0, 0.0);
			ApplyWidth(num4);
		}
	}

	private void ApplyWidth(double width)
	{
		bool flag = width < 900.0;
		Column.Padding = (flag ? new Thickness(20.0, 20.0, 20.0, 40.0) : new Thickness(36.0, 28.0, 36.0, 48.0));
		bool flag2 = width < 760.0;
		Grid.SetColumn(HeroTiles, (!flag2) ? 1 : 0);
		Grid.SetRow(HeroTiles, flag2 ? 1 : 0);
		HeroTiles.HorizontalAlignment = HorizontalAlignment.Left;
		HeroTilesCol.Width = (flag2 ? new GridLength(0.0) : GridLength.Auto);
		Hero.Padding = ((width < 520.0) ? new Thickness(20.0, 20.0, 20.0, 20.0) : new Thickness(28.0, 26.0, 28.0, 26.0));
		TotalText.FontSize = ((width < 520.0) ? 44 : 58);
		if (flag)
		{
			LeftCol.Width = new GridLength(1.0, GridUnitType.Star);
			RightCol.Width = new GridLength(0.0);
			Grid.SetColumn(RecentPanel, 0);
			Grid.SetRow(RecentPanel, 1);
		}
		else
		{
			LeftCol.Width = new GridLength(5.0, GridUnitType.Star);
			RightCol.Width = new GridLength(6.0, GridUnitType.Star);
			Grid.SetColumn(RecentPanel, 1);
			Grid.SetRow(RecentPanel, 0);
		}
	}

	private void OnAccountChanged()
	{
		DispatcherQueue.TryEnqueue(ShowGreeting);
	}

	private void ShowGreeting()
	{
		int hour = DateTime.Now.Hour;
		TextBlock greetingText = GreetingText;
		string text;
		if (hour >= 5 && hour < 12)
		{
			text = "Good morning";
		}
		else
		{
			text = ((hour >= 12 && hour < 18) ? "Good afternoon" : "Good evening");
		}
		greetingText.Text = text;
		NameText.Text = ((AppServices.AccountId != 0L) ? AppServices.FirstName : "Clawgram");
	}

	private void OnThumbnailReady(int fileId, string path)
	{
	}

	private async Task LoadAsync(bool force)
	{
		int version = ++_version;
		HeroProgress.Visibility = Visibility.Visible;
		StatusDot.Fill = Brushes.Resource("ClawgramAmberBrush");
		StatusText.Text = "Syncing";
		try
		{
			_folders = await AppServices.Cloud.ListFoldersAsync(force);
			if (version != _version)
			{
				return;
			}
			BuildFolders();
			UpdateHero(partial: true, 0, _folders.Count + 1);
			IReadOnlyList<CloudFile> readOnlyList = AppServices.Cloud.CachedEverything();
			if (readOnlyList.Count > 0)
			{
				_files = readOnlyList;
				BuildRecent();
				BuildTypes();
				UpdateHero(partial: true, 0, 0);
			}
			DateTimeOffset last = DateTimeOffset.MinValue;
			bool finished = false;
			_files = await AppServices.Cloud.ListEverythingAsync(force, (IReadOnlyList<CloudFile> soFar, int done, int total) =>
			{
				if (!(DateTimeOffset.UtcNow - last < TimeSpan.FromMilliseconds(500L)) || done >= total)
				{
					last = DateTimeOffset.UtcNow;
					DispatcherQueue.TryEnqueue(() =>
					{
						if (!((version != _version) | finished))
						{
							_files = soFar;
							BuildRecent();
							BuildTypes();
							BuildFolders();
							UpdateHero(partial: true, done, total);
						}
					});
				}
			});
			finished = true;
			if (version == _version)
			{
				try
				{
					_folders = await AppServices.Cloud.ListAllFoldersAsync();
				}
				catch (Exception)
				{
				}
				if (version == _version)
				{
					BuildFolders();
					BuildRecent();
					BuildTypes();
					UpdateHero(partial: false, 0, 0);
					StatusDot.Fill = Brushes.Resource("ClawgramGreenBrush");
					StatusText.Text = "Connected";
				}
			}
		}
		catch (Exception e)
		{
			if (version == _version)
			{
				StatusDot.Fill = Brushes.Resource("ClawgramRedBrush");
				StatusText.Text = "Offline";
				HeroDetail.Text = Transfers.Friendly(e);
			}
		}
		finally
		{
			if (version == _version)
			{
				HeroProgress.Visibility = Visibility.Collapsed;
			}
		}
	}

	private void UpdateHero(bool partial, int done, int total)
	{
		TotalText.Text = ((_files.Count > 0 || !partial) ? _files.Count.ToString("N0") : "–");
		string text = ((_folders.Count == 1) ? "1 folder" : $"{_folders.Count} folders");
		TextBlock heroDetail = HeroDetail;
		string text2;
		if (partial)
		{
			text2 = ((total > 0) ? $"in {text} · reading {done} of {total}…" : ("in " + text + " · updating…"));
		}
		else
		{
			text2 = $"in {text} · {TelegramCloud.FormatBytes(_files.Sum((CloudFile f) => f.SizeBytes))} · safe in your Telegram account";
		}
		heroDetail.Text = text2;
	}

	private void BuildFolders()
	{
		FolderRow.Children.Clear();
		FolderCountText.Text = _folders.Count.ToString();
		Dictionary<string, int> counts = FolderCounts.ByChild(_files, "/");
		HashSet<string> hashSet = AppServices.Sync?.Pairs.Where((SyncPair p) => !p.Paused).Select((SyncPair p) => PathUtil.TopLevelOf(PathUtil.Normalize(p.CloudPath)) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
		foreach (CloudFolder folder in _folders.OrderByDescending((CloudFolder f) => counts.GetValueOrDefault(f.Name)).ThenBy((CloudFolder f) => f.Name, StringComparer.CurrentCultureIgnoreCase))
		{
			int? count;
			if (counts.TryGetValue(folder.Name, out var value))
			{
				count = value;
			}
			else
			{
				count = (folder.Saved ? new int?(0) : AppServices.Cloud.CachedFileCount(folder.ChatId));
			}
			string text;
			if (count.HasValue)
			{
				switch (count.GetValueOrDefault())
				{
				case 0:
					text = "Empty";
					break;
				case 1:
					text = "1 file";
					break;
				default:
				{
					int? value2 = count;
					text = $"{value2:N0} files";
					break;
				}
				}
			}
			else
			{
				text = "Folder";
			}
			string detail = text;
			FolderRow.Children.Add(Cards.FolderCard(folder.Name, folder.Accent, detail, 164.0, () =>
			{
				ShellPage.Current?.OpenFolder(folder.Path);
			}, (FrameworkElement el, Point pt) =>
			{
				FolderMenu(folder, count).ShowAt(el, pt);
			}, hashSet.Contains(folder.Name)));
		}
		FolderRow.Children.Add(Cards.NewFolderCard(132.0, () =>
		{
			OnNewFolder(this, new RoutedEventArgs());
		}));
	}

	private MenuFlyout FolderMenu(CloudFolder folder, int? count)
	{
		return new MenuFlyout
		{
			Items = 
			{
				(MenuFlyoutItemBase)Item("Open", "\ue8da", () =>
				{
					ShellPage.Current?.OpenFolder(folder.Path);
				}),
				(MenuFlyoutItemBase)Item("Upload here", "\ue898", () =>
				{
					FileActions.PickAndUploadAsync(folder.Path);
				}),
				(MenuFlyoutItemBase)new MenuFlyoutSeparator(),
				(MenuFlyoutItemBase)Item("Rename or change colour", "\ue790", () =>
				{
					EditFolderAsync(folder);
				}),
				(MenuFlyoutItemBase)Item("Delete folder", "\ue74d", () =>
				{
					DeleteFolderAsync(folder, count);
				})
			}
		};
	}

	private async Task EditFolderAsync(CloudFolder folder)
	{
		if (!(await FileActions.CanWriteAsync()))
		{
			return;
		}
		(string, string)? tuple = await Dialogs.EditFolderAsync(XamlRoot, folder.Name, folder.Accent, AppServices.IsPro);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Name, string Accent) r = tuple.GetValueOrDefault();
		try
		{
			if (r.Name != folder.Name)
			{
				await AppServices.Cloud.RenameFolderAsync(folder, r.Name);
			}
			if (r.Accent != folder.Accent)
			{
				await AppServices.Cloud.SetFolderAccentAsync(folder, r.Accent);
			}
			FileActions.Toast("Folder updated");
			await LoadAsync(force: false);
		}
		catch (Exception e)
		{
			FileActions.Toast(Transfers.Friendly(e), "\ue783");
		}
	}

	private async Task DeleteFolderAsync(CloudFolder folder, int? count)
	{
		if (!(await FileActions.CanWriteAsync()) || !(await Dialogs.ConfirmDeleteFolderAsync(XamlRoot, folder.Name, count, folder.Saved)))
		{
			return;
		}
		try
		{
			await AppServices.Cloud.DeleteFolderAsync(folder);
			FileActions.Toast("“" + folder.Name + "” deleted", "\ue74d");
			await LoadAsync(force: false);
		}
		catch (Exception e)
		{
			FileActions.Toast(Transfers.Friendly(e), "\ue783");
		}
	}

	private void BuildLibrary()
	{
		LibraryRows.Children.Clear();
		LibraryRows.Children.Add(Cards.ListRow("\ueb9f", "#34C77B", "Photos & videos", "Every picture and clip in your cloud", () =>
		{
			ShellPage.Current?.Navigate("media");
		}));
		LibraryRows.Children.Add(Cards.ListRow("\ue735", "#F5A623", "Starred", "Synced with your other devices", () =>
		{
			ShellPage.Current?.Navigate("starred");
		}));
		LibraryRows.Children.Add(Cards.ListRow("\ue823", "#4F7CFF", "Recent", "Newest uploads from any device", () =>
		{
			ShellPage.Current?.Navigate("recent");
		}));
		LibraryRows.Children.Add(Cards.ListRow("\ue8f7", "#14B8A6", "Auto sync", AppServices.IsPro ? "Back up PC folders automatically" : "Back up PC folders · Pro", () =>
		{
			ShellPage.Current?.Navigate("sync");
		}));
	}

	private void BuildRecent()
	{
		RecentRows.Children.Clear();
		List<CloudFile> recent = _files.OrderByDescending((CloudFile cloudFile) => cloudFile.Date).Take(7).ToList();
		foreach (CloudFile f in recent)
		{
			FileItem item = new FileItem(f, showLocation: true);
			RecentRows.Children.Add(Cards.FileRow(item, () =>
			{
				FileActions.Open(recent, f);
			}, (FrameworkElement el, Point pt) =>
			{
				FileMenu(f, item).ShowAt(el, pt);
			}));
		}
		RecentEmpty.Visibility = ((recent.Count != 0 || HeroProgress.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
	}

	private MenuFlyout FileMenu(CloudFile f, FileItem item)
	{
		return new MenuFlyout
		{
			Items = 
			{
				(MenuFlyoutItemBase)Item("Open", "\ue8e5", () =>
				{
					FileActions.Open(new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(f), f);
				}),
				(MenuFlyoutItemBase)Item("Open with…", "\ue7ac", () =>
				{
					FileActions.OpenExternallyAsync(f, item, chooseApp: true);
				}),
				(MenuFlyoutItemBase)Item("Download", "\ue896", () =>
				{
					FileActions.DownloadAsync(new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(f));
				}),
				(MenuFlyoutItemBase)Item(f.IsStarred ? "Remove star" : "Star", f.IsStarred ? "\ue8d9" : "\ue734", async () =>
				{
					if (await FileActions.SetStarredAsync(f, !f.IsStarred))
					{
						await LoadAsync(force: false);
					}
				}),
				(MenuFlyoutItemBase)Item("Show in folder", "\ue838", () =>
				{
					ShellPage.Current?.OpenFolder(f.Parent);
				})
			}
		};
	}

	private void BuildTypes()
	{
		List<(FileKind, int, long)> list = (from f in _files
			group f by FileKinds.Of(f.FileName, f.MimeType) into g
			select (Kind: g.Key, Count: g.Count(), Bytes: g.Sum((CloudFile f) => f.SizeBytes)) into g
			orderby g.Bytes descending
			select g).ToList();
		long num = Math.Max(1L, list.Sum(((FileKind Kind, int Count, long Bytes) g) => g.Bytes));
		TypeBar.ColumnDefinitions.Clear();
		TypeBar.Children.Clear();
		int num2 = 0;
		foreach (var item in list)
		{
			TypeBar.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(Math.Max(0.004, (double)item.Item3 / (double)num), GridUnitType.Star)
			});
			Border border = new Border
			{
				Background = FileKinds.BrushesOf(item.Item1).Fg,
				Margin = new Thickness((num2 == 0) ? 0.0 : 1.5, 0.0, 0.0, 0.0)
			};
			Grid.SetColumn(border, num2++);
			TypeBar.Children.Add(border);
		}
		TypeChips.Children.Clear();
		foreach (var item2 in list)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 10.0
			};
			stackPanel.Children.Add(new Ellipse
			{
				Width = 9.0,
				Height = 9.0,
				Fill = FileKinds.BrushesOf(item2.Item1).Fg,
				VerticalAlignment = VerticalAlignment.Center
			});
			StackPanel stackPanel2 = new StackPanel();
			stackPanel2.Children.Add(new TextBlock
			{
				Text = FileKinds.Label(item2.Item1),
				FontWeight = FontWeights.Medium,
				FontSize = 13.0
			});
			stackPanel2.Children.Add(new TextBlock
			{
				Text = $"{item2.Item2:N0} · {TelegramCloud.FormatBytes(item2.Item3)}",
				Style = (Style)Application.Current.Resources["CaptionText"]
			});
			stackPanel.Children.Add(stackPanel2);
			TypeChips.Children.Add(stackPanel);
		}
		TotalSizeText.Text = ((_files.Count == 0) ? "Nothing stored yet." : $"{TelegramCloud.FormatBytes(_files.Sum((CloudFile f) => f.SizeBytes))} across {_files.Count:N0} files. Telegram stores it in your own account - no Clawgram storage limit applies.");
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

	private void OnRefresh(object sender, RoutedEventArgs e)
	{
		LoadAsync(force: true);
	}

	private void OnSeeAllFolders(object sender, RoutedEventArgs e)
	{
		ShellPage.Current?.Navigate("cloud");
	}

	private void OnSeeAllRecent(object sender, RoutedEventArgs e)
	{
		ShellPage.Current?.Navigate("recent");
	}

	private void OnUpload(object sender, RoutedEventArgs e)
	{
		MenuFlyout menuFlyout = new MenuFlyout();
		menuFlyout.Items.Add(Item("Upload files", "\ue8e5", () =>
		{
			FileActions.PickAndUploadAsync("/");
		}));
		menuFlyout.Items.Add(Item("Upload a folder", "\ue8b7", () =>
		{
			FileActions.PickFolderAndUploadAsync("/");
		}));
		menuFlyout.ShowAt(HeroUpload);
	}

	private async void OnNewFolder(object sender, RoutedEventArgs e)
	{
		if (!(await FileActions.CanWriteAsync()))
		{
			return;
		}
		if (!AppServices.IsPro && Enumerable.Count(_folders, (CloudFolder f) => !f.Saved) >= 2)
		{
			await Dialogs.ShowProAsync(XamlRoot, ProReason.FolderLimit);
			return;
		}
		(string, string)? tuple = await Dialogs.NewFolderAsync(XamlRoot, topLevel: true, AppServices.IsPro);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Name, string Accent) r = tuple.GetValueOrDefault();
		try
		{
			FileActions.Toast((await AppServices.Cloud.CreateFolderWithNoticeAsync("/", r.Name, r.Accent, AppServices.IsPro)).Item2 ?? ("Folder “" + r.Name + "” created"));
			await LoadAsync(force: false);
		}
		catch (Exception e2)
		{
			FileActions.Toast(Transfers.Friendly(e2), "\ue783");
		}
	}

	private async void OnSync(object sender, RoutedEventArgs e)
	{
		LoadAsync(force: true);
		FolderSyncEngine sync = AppServices.Sync;
		if (sync != null && AppServices.IsPro && sync.Pairs.Count > 0)
		{
			sync.Trigger(TimeSpan.Zero);
			FileActions.Toast("Syncing your folders…", "\ue895");
		}
		else
		{
			_ = AppServices.IsPro;
		}
		await Task.CompletedTask;
	}

	private void OnSyncChanged()
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			bool flag = AppServices.Sync?.Status.Running ?? false;
			HeroSyncText.Text = (flag ? "Syncing" : "Sync");
		});
	}

	private void OnDragOver(object sender, DragEventArgs e)
	{
		if (e.DataView.Contains(StandardDataFormats.StorageItems))
		{
			e.AcceptedOperation = DataPackageOperation.Copy;
			e.DragUIOverride.Caption = "Upload to My Cloud";
			DropOverlay.Visibility = Visibility.Visible;
		}
	}

	private void OnDragLeave(object sender, DragEventArgs e)
	{
		DropOverlay.Visibility = Visibility.Collapsed;
	}

	private async void OnDrop(object sender, DragEventArgs e)
	{
		DropOverlay.Visibility = Visibility.Collapsed;
		if (!e.DataView.Contains(StandardDataFormats.StorageItems))
		{
			return;
		}
		DragOperationDeferral deferral = e.GetDeferral();
		IReadOnlyList<IStorageItem> items;
		try
		{
			items = await e.DataView.GetStorageItemsAsync();
		}
		finally
		{
			deferral.Complete();
		}
		List<(string, string)> files = new List<(string, string)>();
		await Task.Run(() =>
		{
			foreach (IStorageItem item in items)
			{
				if (item is StorageFile storageFile)
				{
					files.Add((storageFile.Path, "/"));
				}
				else if (item is StorageFolder storageFolder)
				{
					FileActions.Collect(storageFolder.Path, PathUtil.Combine("/", storageFolder.Name), files);
				}
			}
		});
		if (files.Count != 0)
		{
			ShellPage.Current?.ShowTransfers();
			await Transfers.UploadAsync(files);
		}
	}

	
	
	}
