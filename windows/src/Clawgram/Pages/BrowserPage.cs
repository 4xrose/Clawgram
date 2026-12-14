using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Clawgram.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.ViewModels;
using WinRT;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;

namespace Clawgram.Pages;

public sealed partial class BrowserPage : Page
{
	
	
	
	
	
	private const int RecentCount = 200;

	private BrowserMode _mode;

	private string _path = "/";

	private readonly ObservableCollection<FolderItem> _folders = new ObservableCollection<FolderItem>();

	private ObservableCollection<FileItem> _files = new ObservableCollection<FileItem>();

	private List<FolderItem> _allFolders = new List<FolderItem>();

	private List<FileItem> _allFiles = new List<FileItem>();

	private Dictionary<string, FileItem> _itemsById = new Dictionary<string, FileItem>();

	private CloudFolder? _group;

	private int _loadVersion;

	private bool _loading;

	private FileKind? _typeFilter;

	private DispatcherTimer? _searchDebounce;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	private static AppSettings Settings => AppSettings.Current;

	private ListViewBase ActiveView
	{
		get
		{
			if (!Settings.GridView)
			{
				return FileList;
			}
			return FileGrid;
		}
	}

	public BrowserPage()
	{
		InitializeComponent();
		FolderGrid.ItemsSource = _folders;
		FileGrid.ItemsSource = _files;
		FileList.ItemsSource = _files;
		FolderHost.Content = null;
		FileGrid.ContainerContentChanging += OnFileContainerChanging;
		FileList.ContainerContentChanging += OnFileContainerChanging;
		UIElement[] array = new UIElement[2] { FileGrid, FileList };
		foreach (UIElement obj in array)
		{
			obj.AddHandler(UIElement.DoubleTappedEvent, new DoubleTappedEventHandler(OnFileDoubleTapped), handledEventsToo: true);
			obj.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnFileKeyDown), handledEventsToo: true);
		}
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			ApplyWidth(e.NewSize.Width);
		};
	}

	protected override void OnNavigatedTo(NavigationEventArgs e)
	{
		BrowserArgs browserArgs = (e.Parameter as BrowserArgs) ?? new BrowserArgs((e.Parameter is BrowserMode browserMode) ? browserMode : BrowserMode.Folder);
		_mode = browserArgs.Mode;
		AppServices.Cloud.ThumbnailReady += OnThumbnailReady;
		bool flag = _mode == BrowserMode.Folder;
		UploadButton.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		NewFolderButton.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		AllowDrop = flag;
		SearchPanel.Visibility = ((_mode != BrowserMode.Search) ? Visibility.Collapsed : Visibility.Visible);
		FilterBox.Visibility = ((_mode == BrowserMode.Search) ? Visibility.Collapsed : Visibility.Visible);
		if (_mode == BrowserMode.Search)
		{
			BuildTypeChips();
		}
		if (_mode == BrowserMode.Media)
		{
			BuildTypeChips();
		}
		ApplyViewMode();
		SyncSortMenu();
		if (_mode == BrowserMode.Search)
		{
			SearchBox.Text = browserArgs.Query ?? "";
			Loaded += FocusOnLoad;
		}
		LoadAsync(browserArgs.Path ?? "/");
	}

	private void FocusOnLoad(object sender, RoutedEventArgs e)
	{
		Loaded -= FocusOnLoad;
		SearchBox.Focus(FocusState.Programmatic);
	}

	public void FocusSearch()
	{
		SearchBox.Focus(FocusState.Programmatic);
	}

	protected override void OnNavigatedFrom(NavigationEventArgs e)
	{
		AppServices.Cloud.ThumbnailReady -= OnThumbnailReady;
		ThumbnailDeriver.CancelPending();
	}

	private static void OnFileContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
	{
		if (!args.InRecycleQueue && args.Item is FileItem fileItem)
		{
			fileItem.EnsureThumbnail();
		}
	}

	private void OnThumbnailReady(int fileId, string path)
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			foreach (FileItem item in _allFiles.Where((FileItem f) => f.File.ThumbnailFileId == fileId))
			{
				item.LoadThumbnailAsync(path);
			}
		});
	}

	private void ApplyWidth(double width)
	{
		bool flag = width < 760.0;
		Header.Padding = (flag ? new Thickness(20.0, 18.0, 20.0, 6.0) : new Thickness(36.0, 24.0, 36.0, 6.0));
		GridView fileGrid = FileGrid;
		Thickness padding = (FileList.Padding = (flag ? new Thickness(12.0, 0.0, 12.0, 24.0) : new Thickness(28.0, 0.0, 28.0, 28.0)));
		fileGrid.Padding = padding;
	}

	private async Task LoadAsync(string path, bool force = false)
	{
		int version = ++_loadVersion;
		_path = PathUtil.Normalize(path);
		_loading = true;
		Notice.IsOpen = false;
		EmptyState.Visibility = Visibility.Collapsed;
		LoadingBar.Visibility = Visibility.Visible;
		UpdateHeader();
		bool hadContent = false;
		_allFolders = new List<FolderItem>();
		_allFiles = new List<FileItem>();
		ApplyFilter();
		Skeleton.Visibility = Visibility.Visible;
		try
		{
			switch (_mode)
			{
			case BrowserMode.Folder:
			{
				IReadOnlyList<CloudFolder> source = await AppServices.Cloud.ListFoldersAsync(force);
				BrowserPage browserPage = this;
				string top = PathUtil.TopLevelOf(_path);
				browserPage._group = ((top != null) ? source.FirstOrDefault((CloudFolder f) => f.Name.Equals(top, StringComparison.OrdinalIgnoreCase)) : null);
				UpdateHeader();
				bool done = false;
				FolderListing listing = await AppServices.Cloud.ListAsync(_path, force, (FolderListing partial) =>
				{
					DispatcherQueue.TryEnqueue(() =>
					{
						if (!done)
						{
							Show(partial.Folders, partial.Files, showLocation: false);
						}
					});
				});
				done = true;
				if (version != _loadVersion)
				{
					break;
				}
				if ((object)_group == null)
				{
					string savedTop = PathUtil.TopLevelOf(_path);
					if (savedTop != null)
					{
						try
						{
							_group = (await AppServices.Cloud.ListSavedFoldersAsync()).FirstOrDefault((CloudFolder f) => f.Name.Equals(savedTop, StringComparison.OrdinalIgnoreCase));
							if (version != _loadVersion)
							{
								break;
							}
							UpdateHeader();
						}
						catch (Exception)
						{
						}
					}
				}
				Show(listing.Folders, listing.Files, showLocation: false);
				if (_allFolders.Any((FolderItem f) => !f.Count.HasValue))
				{
					FillFolderCountsAsync(version);
				}
				if (listing.Truncated)
				{
					ShowNotice(InfoBarSeverity.Informational, "This folder is very large - showing the newest 5,000 items. Use Search to find older files.");
				}
				break;
			}
			case BrowserMode.Starred:
			case BrowserMode.Recent:
			case BrowserMode.Media:
			case BrowserMode.Search:
			{
				IReadOnlyList<CloudFile> readOnlyList = AppServices.Cloud.CachedEverything();
				if (readOnlyList.Count > 0)
				{
					Show(Array.Empty<CloudFolderEntry>(), Select(readOnlyList), showLocation: true);
				}
				DateTimeOffset last = DateTimeOffset.MinValue;
				bool finished = false;
				IReadOnlyList<CloudFile> all = await AppServices.Cloud.ListEverythingAsync(force, (IReadOnlyList<CloudFile> soFar, int value, int total) =>
				{
					if (!(DateTimeOffset.UtcNow - last < TimeSpan.FromMilliseconds(450L)))
					{
						last = DateTimeOffset.UtcNow;
						DispatcherQueue.TryEnqueue(() =>
						{
							if (!((version != _loadVersion) | finished))
							{
								Show(Array.Empty<CloudFolderEntry>(), Select(soFar), showLocation: true);
								SubtitleText.Text = $"Reading your cloud · {value} of {total} chats";
							}
						});
					}
				});
				finished = true;
				if (version == _loadVersion)
				{
					Show(Array.Empty<CloudFolderEntry>(), Select(all), showLocation: true);
				}
				break;
			}
			}
		}
		catch (Exception e)
		{
			if (version == _loadVersion)
			{
				ShowNotice(InfoBarSeverity.Error, Transfers.Friendly(e));
			}
		}
		finally
		{
			if (version == _loadVersion)
			{
				_loading = false;
				LoadingBar.Visibility = Visibility.Collapsed;
				Skeleton.Visibility = Visibility.Collapsed;
				if (!hadContent)
				{
					ApplyFilter();
				}
				UpdateHeader();
				UpdateEmptyState();
			}
		}
		void Show(IEnumerable<CloudFolderEntry> folders, IEnumerable<CloudFile> files, bool showLocation)
		{
			if (version == _loadVersion)
			{
				_allFolders = folders.Select((CloudFolderEntry f) => new FolderItem(f)).ToList();
				_allFiles = files.Select((CloudFile f) => Reuse(f, showLocation)).ToList();
				_itemsById = (from f in _allFiles
					group f by f.File.Metadata.Id).ToDictionary((IGrouping<string, FileItem> g) => g.Key, (IGrouping<string, FileItem> g) => g.First());
				Skeleton.Visibility = Visibility.Collapsed;
				hadContent = true;
				ApplyFilter();
			}
		}
	}

	private async Task FillFolderCountsAsync(int version)
	{
		try
		{
			IReadOnlyList<CloudFile> files = await AppServices.Cloud.ListEverythingAsync();
			if (version != _loadVersion)
			{
				return;
			}
			Dictionary<string, int> dictionary = FolderCounts.ByChild(files, "/");
			foreach (FolderItem item in _allFolders.Where((FolderItem f) => !f.Count.HasValue || f.IsGroup))
			{
				int value2;
				if (!dictionary.TryGetValue(item.Name, out var value))
				{
					CloudFolder cloudFolder = item.Entry.Group;
					value2 = (((object)cloudFolder != null && !cloudFolder.Saved) ? AppServices.Cloud.CachedFileCount(cloudFolder.ChatId).GetValueOrDefault() : 0);
				}
				else
				{
					value2 = value;
				}
				item.Count = value2;
			}
		}
		catch (Exception)
		{
		}
	}

	private FileItem Reuse(CloudFile f, bool showLocation)
	{
		if (_itemsById.TryGetValue(f.Metadata.Id, out FileItem value) && value.File.MessageId == f.MessageId)
		{
			if ((object)value.File != f)
			{
				value.File = f;
			}
			return value;
		}
		return new FileItem(f, showLocation, lazyThumbnail: true);
	}

	private IEnumerable<CloudFile> Select(IReadOnlyList<CloudFile> all)
	{
		return _mode switch
		{
			BrowserMode.Starred => all.Where((CloudFile f) => f.IsStarred), 
			BrowserMode.Recent => all.OrderByDescending((CloudFile f) => f.Date).Take(200), 
			BrowserMode.Media => all.Where((CloudFile f) =>
			{
				FileKind fileKind = FileKinds.Of(f.FileName, f.MimeType);
				return (uint)fileKind <= 1u;
			}), 
			_ => all, 
		};
	}

	private void ApplyFilter()
	{
		HashSet<string> selectedIds = (from i in SelectedItems()
			select i.File.Metadata.Id).ToHashSet();
		IEnumerable<FolderItem> source = _allFolders;
		IEnumerable<FileItem> enumerable = _allFiles;
		if (_mode == BrowserMode.Search)
		{
			string q = SearchBox.Text.Trim();
			FileKind? typeFilter;
			if (q.Length == 0)
			{
				typeFilter = _typeFilter;
				if (!typeFilter.HasValue)
				{
					enumerable = Array.Empty<FileItem>();
					goto IL_019c;
				}
			}
			if (q.Length > 0)
			{
				enumerable = enumerable.Where((FileItem f) => CloudLibrary.Matches(f.File, q));
			}
			typeFilter = _typeFilter;
			if (typeFilter.HasValue)
			{
				FileKind t = typeFilter.GetValueOrDefault();
				enumerable = enumerable.Where((FileItem f) => f.Kind == t);
			}
			enumerable = enumerable.Take(1000);
		}
		else
		{
			string q2 = FilterBox.Text.Trim();
			if (q2.Length > 0)
			{
				source = source.Where((FolderItem f) => f.Name.Contains(q2, StringComparison.CurrentCultureIgnoreCase));
				enumerable = enumerable.Where((FileItem f) => f.Name.Contains(q2, StringComparison.CurrentCultureIgnoreCase));
			}
			if (_mode == BrowserMode.Media)
			{
				FileKind? typeFilter = _typeFilter;
				if (typeFilter.HasValue)
				{
					FileKind t2 = typeFilter.GetValueOrDefault();
					enumerable = enumerable.Where((FileItem f) => f.Kind == t2);
				}
			}
		}
		goto IL_019c;
		IL_019c:
		enumerable = ((_mode != BrowserMode.Recent) ? Sort(enumerable) : enumerable.OrderByDescending((FileItem f) => f.File.Date));
		if (Settings.Sort == SortField.Name && !Settings.SortDescending)
		{
			source = source.OrderBy((FolderItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase);
		}
		else
		{
			source = ((Settings.Sort == SortField.Name) ? source.OrderByDescending((FolderItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase) : source.OrderBy((FolderItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase));
		}
		Replace(_folders, source.ToList());
		List<FileItem> list = enumerable.ToList();
		if (_files.Count != list.Count || !_files.SequenceEqual(list))
		{
			_files = new ObservableCollection<FileItem>(list);
			FileGrid.ItemsSource = _files;
			FileList.ItemsSource = _files;
		}
		FolderSection.Visibility = Visibility.Visible;
		FolderGrid.Visibility = ((_folders.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		((FrameworkElement)FolderSection.Children[0]).Visibility = ((_folders.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		FilesHeader.Visibility = ((_files.Count <= 0 || (_folders.Count <= 0 && _mode != BrowserMode.Search)) ? Visibility.Collapsed : Visibility.Visible);
		FolderCountText.Text = _folders.Count.ToString();
		FileCountText.Text = _files.Count.ToString("N0");
		if (selectedIds.Count > 0)
		{
			ListViewBase listViewBase = (Settings.GridView ? ((ListViewBase)FileGrid) : ((ListViewBase)FileList));
			foreach (FileItem item in _files.Where((FileItem f) => selectedIds.Contains(f.File.Metadata.Id)))
			{
				if (!listViewBase.SelectedItems.Contains(item))
				{
					listViewBase.SelectedItems.Add(item);
				}
			}
		}
		UpdateEmptyState();
		UpdateSelectionBar();
	}

	private static void Replace<T>(ObservableCollection<T> target, IList<T> items)
	{
		if (target.Count == items.Count && target.SequenceEqual(items))
		{
			return;
		}
		target.Clear();
		foreach (T item in items)
		{
			target.Add(item);
		}
	}

	private static IEnumerable<FileItem> Sort(IEnumerable<FileItem> files)
	{
		bool sortDescending = Settings.SortDescending;
		return Settings.Sort switch
		{
			SortField.Name => (IEnumerable<FileItem>)(sortDescending ? files.OrderByDescending((FileItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase) : files.OrderBy((FileItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase)), 
			SortField.Size => sortDescending ? files.OrderByDescending((FileItem f) => f.File.SizeBytes) : files.OrderBy((FileItem f) => f.File.SizeBytes), 
			_ => sortDescending ? files.OrderByDescending((FileItem f) => f.File.Date) : files.OrderBy((FileItem f) => f.File.Date), 
		};
	}

	private void UpdateEmptyState()
	{
		if (_folders.Count > 0 || _files.Count > 0 || (_loading && _mode != BrowserMode.Search))
		{
			EmptyState.Visibility = Visibility.Collapsed;
			return;
		}
		if (Skeleton.Visibility == Visibility.Visible)
		{
			return;
		}
		EmptyState.Visibility = Visibility.Visible;
		EmptyButton.Visibility = ((_mode != BrowserMode.Folder) ? Visibility.Collapsed : Visibility.Visible);
		string text = FilterBox.Text.Trim();
		FontIcon emptyIcon = EmptyIcon;
		TextBlock emptyTitle = EmptyTitle;
		TextBlock emptyText = EmptyText;
		BrowserMode mode = _mode;
		bool flag = text.Length > 0;
		(string, string, string) tuple;
		if (mode != BrowserMode.Search)
		{
			tuple = (flag ? ("\ue71c", "No matches", "Nothing here matches “" + text + "”.") : (mode switch
			{
				BrowserMode.Starred => ("\ue734", "No starred files", "Star any file to keep it here. Stars sync to Clawgram on your phone and the web."), 
				BrowserMode.Recent => ("\ue81c", "Nothing yet", "Files you upload on any device show up here."), 
				BrowserMode.Media => ("\ue91b", "No cloud photos or videos", "Photos and videos you upload from any device appear here."), 
				_ => (!(_path == "/")) ? ("\ue898", "This folder is empty", "Add files here and they're stored in your own Telegram account.") : ("\ue898", "Your cloud is empty", "Add files here and they're stored in your own Telegram account. You can also drop files onto this window."), 
			}));
		}
		else
		{
			if (SearchBox.Text.Trim().Length == 0)
			{
				FileKind? typeFilter = _typeFilter;
				if (!typeFilter.HasValue)
				{
					tuple = ("\ue721", "Search your cloud", "Type a name to search every folder - on this PC, your phone and the web.");
					goto IL_01ff;
				}
			}
			tuple = ("\ue721", "No matches", _loading ? "Still reading your cloud…" : ("Nothing in your cloud matches “" + SearchBox.Text.Trim() + "”."));
		}
		goto IL_01ff;
		IL_01ff:
		(emptyIcon.Glyph, emptyTitle.Text, emptyText.Text) = tuple;
	}

	private void ApplyViewMode()
	{
		bool gridView = Settings.GridView;
		FileGrid.Header = null;
		FileList.Header = null;
		if (gridView)
		{
			FileGrid.Header = FolderSection;
		}
		else
		{
			FileList.Header = FolderSection;
		}
		FileGrid.Visibility = ((!gridView) ? Visibility.Collapsed : Visibility.Visible);
		FileList.Visibility = (gridView ? Visibility.Collapsed : Visibility.Visible);
		ViewIcon.Glyph = (gridView ? "\ue8fd" : "\uf0e2");
		ToolTipService.SetToolTip(ViewButton, gridView ? "Show as list" : "Show as grid");
		FolderSection.Margin = (gridView ? new Thickness(8.0, 0.0, 8.0, 12.0) : new Thickness(0.0, 0.0, 0.0, 12.0));
	}

	private void OnToggleView(object sender, RoutedEventArgs e)
	{
		List<FileItem> list = SelectedItems();
		Settings.GridView = !Settings.GridView;
		Settings.Save();
		ApplyViewMode();
		ListViewBase listViewBase = (Settings.GridView ? ((ListViewBase)FileGrid) : ((ListViewBase)FileList));
		foreach (FileItem item in list)
		{
			listViewBase.SelectedItems.Add(item);
		}
	}

	private void SyncSortMenu()
	{
		SortDate.IsChecked = Settings.Sort == SortField.Date;
		SortName.IsChecked = Settings.Sort == SortField.Name;
		SortSize.IsChecked = Settings.Sort == SortField.Size;
		SortDesc.IsChecked = Settings.SortDescending;
		SortAsc.IsChecked = !Settings.SortDescending;
		(SortDesc.Text, SortAsc.Text) = Settings.Sort switch
		{
			SortField.Name => ("Z to A", "A to Z"), 
			SortField.Size => ("Largest first", "Smallest first"), 
			_ => ("Newest first", "Oldest first"), 
		};
		SortButton.IsEnabled = _mode != BrowserMode.Recent;
	}

	private void OnSortClick(object sender, RoutedEventArgs e)
	{
		if ((sender as FrameworkElement)?.Tag is string value && Enum.TryParse<SortField>(value, out var result))
		{
			if (Settings.Sort == result)
			{
				Settings.SortDescending = !Settings.SortDescending;
			}
			else
			{
				Settings.Sort = result;
				Settings.SortDescending = result != SortField.Name;
			}
			Settings.Save();
			SyncSortMenu();
			ApplyFilter();
		}
	}

	private void OnSortDirClick(object sender, RoutedEventArgs e)
	{
		Settings.SortDescending = (sender as FrameworkElement)?.Tag as string == "desc";
		Settings.Save();
		SyncSortMenu();
		ApplyFilter();
	}

	private void BuildTypeChips()
	{
		TypeChips.Children.Clear();
		FileKind?[] array = ((_mode != BrowserMode.Media) ? new FileKind?[7]
		{
			null,
			FileKind.Image,
			FileKind.Video,
			FileKind.Document,
			FileKind.Audio,
			FileKind.Archive,
			FileKind.App
		} : new FileKind?[3]
		{
			null,
			FileKind.Image,
			FileKind.Video
		});
		for (int i = 0; i < array.Length; i++)
		{
			FileKind? kind = array[i];
			Button button = new Button
			{
				Style = (Style)Application.Current.Resources["ChipButton"]
			};
			string content;
			if (kind.HasValue)
			{
				FileKind valueOrDefault = kind.GetValueOrDefault();
				content = FileKinds.Label(valueOrDefault);
			}
			else
			{
				content = "All";
			}
			button.Content = content;
			button.Tag = kind;
			Button button2 = button;
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				_typeFilter = kind;
				StyleChips();
				ApplyFilter();
			};
			TypeChips.Children.Add(button2);
		}
		if (_mode == BrowserMode.Media)
		{
			SearchPanel.Visibility = Visibility.Visible;
			SearchBox.Visibility = Visibility.Collapsed;
		}
		StyleChips();
	}

	private void StyleChips()
	{
		foreach (Button item in TypeChips.Children.OfType<Button>())
		{
			bool flag = object.Equals(item.Tag, _typeFilter);
			item.Background = (flag ? Brushes.Resource("ClawgramInkBrush") : Brushes.Resource("ClawgramCardBrush"));
			item.Foreground = (flag ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush"));
		}
	}

	private void UpdateHeader()
	{
		BackButton.Visibility = ((_mode != BrowserMode.Folder || !(_path != "/")) ? Visibility.Collapsed : Visibility.Visible);
		string text = _group?.Accent;
		TitleArt.Visibility = ((_mode != BrowserMode.Folder || !(_path != "/")) ? Visibility.Collapsed : Visibility.Visible);
		if (text != null)
		{
			TitleArt.Accent = text;
		}
		TextBlock titleText = TitleText;
		titleText.Text = _mode switch
		{
			BrowserMode.Starred => "Starred", 
			BrowserMode.Recent => "Recent", 
			BrowserMode.Media => "Photos & videos", 
			BrowserMode.Search => "Search", 
			_ => (_path == "/") ? "My Cloud" : PathUtil.NameOf(_path), 
		};
		if (!_loading || _allFiles.Count > 0 || _allFolders.Count > 0)
		{
			int count = _allFiles.Count;
			long bytes = _allFiles.Sum((FileItem f) => f.File.SizeBytes);
			titleText = SubtitleText;
			string[] array;
			object obj;
			string text2;
			switch (_mode)
			{
			case BrowserMode.Folder:
				array = new string[3]
				{
					(_allFolders.Count > 0) ? $"{_allFolders.Count} {((_allFolders.Count == 1) ? "folder" : "folders")}" : null,
					(count > 0 || _allFolders.Count == 0) ? $"{count:N0} {((count == 1) ? "file" : "files")} · {TelegramCloud.FormatBytes(bytes)}" : null,
					null
				};
				if (_path == "/")
				{
					string accountName = AppServices.AccountName;
					if (accountName != null && accountName.Length > 0)
					{
						obj = accountName + "'s Telegram";
						goto IL_027f;
					}
				}
				obj = null;
				goto IL_027f;
			case BrowserMode.Search:
				text2 = (_loading ? $"Searching {count:N0} files…" : $"Searching {count:N0} files in every folder");
				break;
			default:
				{
					text2 = $"{count:N0} {((count == 1) ? "file" : "files")} · {TelegramCloud.FormatBytes(bytes)}";
					break;
				}
				IL_027f:
				array[2] = (string)obj;
				text2 = string.Join(" · ", array.Where((string p) => p != null));
				break;
			}
			titleText.Text = text2;
		}
		else
		{
			SubtitleText.Text = "Loading…";
		}
		SubtitleDot.Fill = (_loading ? Brushes.Resource("ClawgramAmberBrush") : Brushes.Resource("ClawgramGreenBrush"));
		BuildCrumbs();
	}

	private void BuildCrumbs()
	{
		CrumbPanel.Children.Clear();
		if (_mode != BrowserMode.Folder || _path == "/")
		{
			return;
		}
		List<Crumb> list = new List<Crumb>
		{
			new Crumb("My Cloud", "/")
		};
		string text = "";
		string[] array = _path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array)
		{
			text = text + "/" + text2;
			list.Add(new Crumb(text2, text));
		}
		for (int j = 0; j < list.Count; j++)
		{
			Crumb c = list[j];
			bool current = j == list.Count - 1;
			if (j > 0)
			{
				CrumbPanel.Children.Add(new FontIcon
				{
					Glyph = "\ue76c",
					FontSize = 10.0,
					Foreground = Brushes.Resource("ClawgramMutedBrush"),
					VerticalAlignment = VerticalAlignment.Center
				});
			}
			Button button = new Button
			{
				Style = (Style)Application.Current.Resources["ChipButton"],
				Content = c.Name,
				Background = (current ? Brushes.Resource("ClawgramInkBrush") : Brushes.Resource("ClawgramPressedBrush")),
				Foreground = (current ? Brushes.Resource("ClawgramOnInkBrush") : Brushes.Resource("ClawgramInk2Brush")),
				BorderThickness = new Thickness(0.0)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				if (!current)
				{
					LoadAsync(c.Path);
				}
			};
			CrumbPanel.Children.Add(button);
		}
	}

	private void ShowNotice(InfoBarSeverity severity, string message)
	{
		Notice.Severity = severity;
		Notice.Message = message;
		Notice.IsOpen = true;
	}

	public void OnUploadsFinished(IReadOnlyCollection<string> folders)
	{
		if (_mode != BrowserMode.Folder || folders.Any((string f) => PathUtil.Normalize(f) == _path || PathUtil.IsUnder(PathUtil.Normalize(f), _path)))
		{
			LoadAsync(_path);
		}
	}

	private void OnFolderClick(object sender, ItemClickEventArgs e)
	{
		if (e.ClickedItem is FolderItem folderItem)
		{
			FilterBox.Text = "";
			LoadAsync(folderItem.Entry.Path);
		}
	}

	private void OnUp(object sender, RoutedEventArgs e)
	{
		if (_path != "/")
		{
			LoadAsync(PathUtil.ParentOf(_path));
		}
	}

	private void OnRefresh(object sender, RoutedEventArgs e)
	{
		LoadAsync(_path, force: true);
	}

	private void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
	{
		ApplyFilter();
	}

	private void OnSearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
	{
		_searchDebounce?.Stop();
		_searchDebounce = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		_searchDebounce.Tick += (object? _, object _) =>
		{
			_searchDebounce?.Stop();
			ApplyFilter();
		};
		_searchDebounce.Start();
	}

	private static bool Typing(XamlRoot root)
	{
		object focusedElement = FocusManager.GetFocusedElement(root);
		if (focusedElement is TextBox || focusedElement is AutoSuggestBox || focusedElement is PasswordBox)
		{
			return true;
		}
		return false;
	}

	private void OnRefreshAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		e.Handled = true;
		LoadAsync(_path, force: true);
	}

	private void OnUpAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (!Typing(XamlRoot) && _mode == BrowserMode.Folder && !(_path == "/"))
		{
			e.Handled = true;
			LoadAsync(PathUtil.ParentOf(_path));
		}
	}

	private void OnEnterAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (!Typing(XamlRoot))
		{
			List<FileItem> list = SelectedItems();
			if (list != null && list.Count == 1)
			{
				FileItem item = list[0];
				e.Handled = true;
				Open(item);
			}
		}
	}

	private void OnDeleteAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (!Typing(XamlRoot) && SelectedFiles().Count != 0)
		{
			e.Handled = true;
			DeleteAsync(SelectedFiles());
		}
	}

	private void OnRenameAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		List<CloudFile> list = SelectedFiles();
		if (list != null && list.Count == 1)
		{
			CloudFile file = list[0];
			e.Handled = true;
			RenameAsync(file);
		}
	}

	private void OnUploadAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (_mode == BrowserMode.Folder)
		{
			e.Handled = true;
			FileActions.PickAndUploadAsync(_path);
		}
	}

	private void OnNewFolderAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (_mode == BrowserMode.Folder)
		{
			e.Handled = true;
			OnNewFolder(this, new RoutedEventArgs());
		}
	}

	private void OnSelectAllAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
	{
		if (!Typing(XamlRoot))
		{
			e.Handled = true;
			OnSelectAll(this, new RoutedEventArgs());
		}
	}

	private List<FileItem> SelectedItems()
	{
		return ActiveView.SelectedItems.OfType<FileItem>().ToList();
	}

	private List<CloudFile> SelectedFiles()
	{
		return (from f in SelectedItems()
			select f.File).ToList();
	}

	private void OnFileSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		UpdateSelectionBar();
	}

	private void UpdateSelectionBar()
	{
		int count = ActiveView.SelectedItems.Count;
		SelectionBar.Visibility = ((count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		SelectionText.Text = $"{count} selected";
	}

	private void OnClearSelection(object sender, RoutedEventArgs e)
	{
		ActiveView.SelectedItems.Clear();
	}

	private void OnSelectAll(object sender, RoutedEventArgs e)
	{
		ActiveView.SelectAll();
	}

	private void OnDownloadSelected(object sender, RoutedEventArgs e)
	{
		FileActions.DownloadAsync(SelectedFiles());
	}

	private void OnMoveSelected(object sender, RoutedEventArgs e)
	{
		MoveAsync(SelectedFiles());
	}

	private void OnDeleteSelected(object sender, RoutedEventArgs e)
	{
		DeleteAsync(SelectedFiles());
	}

	private async void OnStarSelected(object sender, RoutedEventArgs e)
	{
		if (!(await FileActions.CanWriteAsync()))
		{
			return;
		}
		List<FileItem> items = SelectedItems();
		bool star = items.Any((FileItem i) => !i.File.IsStarred);
		foreach (FileItem item in items.Where((FileItem i) => i.File.IsStarred != star))
		{
			await AppServices.Cloud.SetStarredAsync(item.File, star);
		}
		FileActions.Toast(star ? $"{items.Count} files starred" : $"{items.Count} stars removed", "\ue735");
		await LoadAsync(_path);
	}

	private void Open(FileItem item)
	{
		if (FileActions.CanPreview(item.File))
		{
			FileActions.Open(_files.Select((FileItem f) => f.File).ToList(), item.File);
		}
		else
		{
			FileActions.OpenExternallyAsync(item.File, item);
		}
	}

	private void OnFileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		FrameworkElement frameworkElement = e.OriginalSource as FrameworkElement;
		while ((object)frameworkElement != null && !(frameworkElement.DataContext is FileItem))
		{
			frameworkElement = VisualTreeHelper.GetParent(frameworkElement) as FrameworkElement;
		}
		if (frameworkElement?.DataContext is FileItem item)
		{
			e.Handled = true;
			Open(item);
		}
	}

	private void OnFileKeyDown(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter && sender is ListViewBase listViewBase && listViewBase.SelectedItems.Count == 1 && listViewBase.SelectedItem is FileItem item)
		{
			e.Handled = true;
			Open(item);
		}
	}

	private async void OnStarClick(object sender, RoutedEventArgs e)
	{
		object obj = (sender as FrameworkElement)?.Tag;
		if (!(obj is FileItem item))
		{
			return;
		}
		bool star = !item.File.IsStarred;
		if (await FileActions.SetStarredAsync(item.File, star))
		{
			item.File = item.File with
			{
				Metadata = item.File.Metadata with
				{
					StarredAt = (star ? new long?(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : ((long?)null))
				}
			};
			if (_mode == BrowserMode.Starred && !star)
			{
				_allFiles.Remove(item);
				ApplyFilter();
			}
		}
	}

	private void OnFileRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		object obj = (sender as FrameworkElement)?.DataContext;
		FileItem item = obj as FileItem;
		if (item == null)
		{
			return;
		}
		e.Handled = true;
		ListViewBase activeView = ActiveView;
		if (!activeView.SelectedItems.Contains(item))
		{
			activeView.SelectedItems.Clear();
			activeView.SelectedItems.Add(item);
		}
		List<CloudFile> selection = SelectedFiles();
		CloudFile file = item.File;
		MenuFlyout menuFlyout = new MenuFlyout();
		if (selection.Count == 1)
		{
			menuFlyout.Items.Add(Item(FileActions.CanPreview(file) ? "Preview" : "Open", "\ue8e5", () =>
			{
				Open(item);
			}));
			menuFlyout.Items.Add(Item("Open with…", "\ue7ac", () =>
			{
				FileActions.OpenExternallyAsync(file, item, chooseApp: true);
			}));
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Item("Download", "\ue896", () =>
			{
				FileActions.DownloadAsync(new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(file));
			}));
			menuFlyout.Items.Add(Item("Save as…", "\ue792", () =>
			{
				FileActions.SaveAsAsync(file);
			}));
			menuFlyout.Items.Add(Item("Show in Explorer", "\uec50", () =>
			{
				FileActions.ShowInExplorerAsync(file);
			}));
			menuFlyout.Items.Add(Item("Share…", "\ue72d", () =>
			{
				FileActions.ShareAsync(file, item);
			}));
			menuFlyout.Items.Add(Item("Copy link", "\ue71b", () =>
			{
				FileActions.CopyDirectLink(file);
			}));
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Item(file.IsStarred ? "Remove star" : "Star", file.IsStarred ? "\ue8d9" : "\ue734", () =>
			{
				OnStarClick(new Button
				{
					Tag = item
				}, new RoutedEventArgs());
			}));
			menuFlyout.Items.Add(Item("Rename", "\ue8ac", () =>
			{
				RenameAsync(file);
			}));
			menuFlyout.Items.Add(Item("Move to…", "\ue8de", () =>
			{
				BrowserPage browserPage = this;
				int num = 1;
				List<CloudFile> list = new List<CloudFile>(num);
				CollectionsMarshal.SetCount(list, num);
				CollectionsMarshal.AsSpan(list)[0] = file;
				browserPage.MoveAsync(list);
			}));
			menuFlyout.Items.Add(Item("Move to Private Vault", "\ue72e", () =>
			{
				VaultTransfers.MoveCloudFilesAsync(XamlRoot, new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(file));
			}));
			menuFlyout.Items.Add(Item("Copy name", "\ue8c8", () =>
			{
				FileActions.CopyName(file);
			}));
			if (_mode != BrowserMode.Folder)
			{
				menuFlyout.Items.Add(Item("Show in folder", "\ue838", () =>
				{
					ShellPage.Current?.OpenFolder(file.Parent);
				}));
			}
			menuFlyout.Items.Add(Item("Properties", "\ue946", () =>
			{
				FileActions.ShowPropertiesAsync(XamlRoot, file);
			}));
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Danger(Item("Delete", "\ue74d", () =>
			{
				BrowserPage browserPage = this;
				int num = 1;
				List<CloudFile> list = new List<CloudFile>(num);
				CollectionsMarshal.SetCount(list, num);
				CollectionsMarshal.AsSpan(list)[0] = file;
				browserPage.DeleteAsync(list);
			})));
		}
		else
		{
			menuFlyout.Items.Add(Item($"Download {selection.Count} files", "\ue896", () =>
			{
				FileActions.DownloadAsync(selection);
			}));
			menuFlyout.Items.Add(Item("Save to folder…", "\ue792", () =>
			{
				FileActions.SaveManyToAsync(selection);
			}));
			menuFlyout.Items.Add(Item($"Share {selection.Count} files", "\ue72d", () =>
			{
				FileActions.ShareAsync(selection);
			}));
			menuFlyout.Items.Add(Item("Move to…", "\ue8de", () =>
			{
				MoveAsync(selection);
			}));
			menuFlyout.Items.Add(Item("Move to Private Vault", "\ue72e", () =>
			{
				VaultTransfers.MoveCloudFilesAsync(XamlRoot, selection);
			}));
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Danger(Item($"Delete {selection.Count} files", "\ue74d", () =>
			{
				DeleteAsync(selection);
			})));
		}
		menuFlyout.ShowAt((FrameworkElement)sender, e.GetPosition((UIElement)sender));
	}

	private void OnFolderRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		object obj = (sender as FrameworkElement)?.DataContext;
		FolderItem item = obj as FolderItem;
		if (item == null)
		{
			return;
		}
		e.Handled = true;
		MenuFlyout menuFlyout = new MenuFlyout();
		menuFlyout.Items.Add(Item("Open", "\ue8da", () =>
		{
			LoadAsync(item.Entry.Path);
		}));
		menuFlyout.Items.Add(Item("Upload here", "\ue898", () =>
		{
			FileActions.PickAndUploadAsync(item.Entry.Path);
		}));
		menuFlyout.Items.Add(Item("Auto sync a PC folder here", "\ue895", () =>
		{
			ShellPage.Current?.Navigate("sync");
		}));
		CloudFolder group = item.Entry.Group;
		if ((object)group != null)
		{
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Item("Rename or change colour", "\ue790", () =>
			{
				EditFolderAsync(group);
			}));
			menuFlyout.Items.Add(Danger(Item("Delete folder", "\ue74d", () =>
			{
				DeleteFolderAsync(group, item.Count);
			})));
		}
		menuFlyout.ShowAt((FrameworkElement)sender, e.GetPosition((UIElement)sender));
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

	private static MenuFlyoutItem Danger(MenuFlyoutItem item)
	{
		item.Foreground = Brushes.Resource("ClawgramRedBrush");
		if (item.Icon is FontIcon fontIcon)
		{
			fontIcon.Foreground = Brushes.Resource("ClawgramRedBrush");
		}
		return item;
	}

	private void OnMore(object sender, RoutedEventArgs e)
	{
		MenuFlyout menuFlyout = new MenuFlyout
		{
			Placement = FlyoutPlacementMode.BottomEdgeAlignedRight
		};
		menuFlyout.Items.Add(Item("Sync now", "\ue72c", () =>
		{
			LoadAsync(_path, force: true);
		}));
		if (_mode == BrowserMode.Folder)
		{
			menuFlyout.Items.Add(Item("Upload a folder", "\ue8b7", () =>
			{
				FileActions.PickFolderAndUploadAsync(_path);
			}));
			menuFlyout.Items.Add(Item("Auto sync a PC folder here", "\ue895", () =>
			{
				ShellPage.Current?.Navigate("sync");
			}));
			CloudFolder g = _group;
			if ((object)g != null && PathUtil.Normalize(_path) == g.Path)
			{
				menuFlyout.Items.Add(new MenuFlyoutSeparator());
				menuFlyout.Items.Add(Item("Rename or change colour", "\ue790", () =>
				{
					EditFolderAsync(g);
				}));
				menuFlyout.Items.Add(Danger(Item("Delete folder", "\ue74d", () =>
				{
					DeleteFolderAsync(g, _allFiles.Count);
				})));
			}
		}
		menuFlyout.Items.Add(new MenuFlyoutSeparator());
		menuFlyout.Items.Add(Item("Select all", "\ue8b3", () =>
		{
			OnSelectAll(this, new RoutedEventArgs());
		}));
		menuFlyout.Items.Add(Item(Settings.GridView ? "Show as list" : "Show as grid", Settings.GridView ? "\uf0e2" : "\ue8fd", () =>
		{
			OnToggleView(this, new RoutedEventArgs());
		}));
		menuFlyout.ShowAt(MoreButton);
	}

	private async Task RenameAsync(CloudFile file)
	{
		if (await FileActions.RenameAsync(XamlRoot, file))
		{
			await LoadAsync(_path);
		}
	}

	private async Task MoveAsync(List<CloudFile> files)
	{
		if (await FileActions.MoveAsync(XamlRoot, files))
		{
			await LoadAsync(_path);
		}
	}

	private async Task DeleteAsync(List<CloudFile> files)
	{
		if (await FileActions.DeleteAsync(XamlRoot, files))
		{
			HashSet<string> ids = files.Select((CloudFile f) => f.Metadata.Id).ToHashSet();
			_allFiles.RemoveAll((FileItem f) => ids.Contains(f.File.Metadata.Id));
			ApplyFilter();
			LoadAsync(_path);
		}
	}

	private void OnUpload(object sender, RoutedEventArgs e)
	{
		if (_mode == BrowserMode.Folder)
		{
			MenuFlyout menuFlyout = new MenuFlyout();
			menuFlyout.Items.Add(Item("Upload files", "\ue8e5", () =>
			{
				FileActions.PickAndUploadAsync(_path);
			}));
			menuFlyout.Items.Add(Item("Upload a folder", "\ue8b7", () =>
			{
				FileActions.PickFolderAndUploadAsync(_path);
			}));
			menuFlyout.ShowAt((FrameworkElement)sender);
		}
	}

	private async void OnNewFolder(object sender, RoutedEventArgs e)
	{
		if (!(await FileActions.CanWriteAsync()))
		{
			return;
		}
		bool topLevel = _path == "/";
		if (topLevel && !AppServices.IsPro && Enumerable.Count(_allFolders, (FolderItem f) => f.IsGroup) >= 2)
		{
			await Dialogs.ShowProAsync(XamlRoot, ProReason.FolderLimit);
			return;
		}
		(string, string)? tuple = await Dialogs.NewFolderAsync(XamlRoot, topLevel, AppServices.IsPro);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Name, string Accent) r = tuple.GetValueOrDefault();
		try
		{
			var (text, text2) = await AppServices.Cloud.CreateFolderWithNoticeAsync(_path, r.Name, r.Accent, AppServices.IsPro);
			FileActions.Toast("Folder “" + r.Name + "” created");
			if (text2 != null)
			{
				ShowNotice(InfoBarSeverity.Informational, text2);
			}
			await LoadAsync(topLevel ? _path : text);
		}
		catch (Exception e2)
		{
			ShowNotice(InfoBarSeverity.Error, Transfers.Friendly(e2));
		}
	}

	private async Task EditFolderAsync(CloudFolder group)
	{
		if (!(await FileActions.CanWriteAsync()))
		{
			return;
		}
		(string, string)? tuple = await Dialogs.EditFolderAsync(XamlRoot, group.Name, group.Accent, AppServices.IsPro);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Name, string Accent) r = tuple.GetValueOrDefault();
		try
		{
			if (r.Name != group.Name)
			{
				await AppServices.Cloud.RenameFolderAsync(group, r.Name);
			}
			if (r.Accent != group.Accent)
			{
				await AppServices.Cloud.SetFolderAccentAsync(group, r.Accent);
			}
			FileActions.Toast("Folder updated");
			bool flag = PathUtil.Normalize(_path) == group.Path;
			await LoadAsync(flag ? ("/" + r.Name) : _path);
		}
		catch (Exception e)
		{
			ShowNotice(InfoBarSeverity.Error, Transfers.Friendly(e));
		}
	}

	private async Task DeleteFolderAsync(CloudFolder group, int? count)
	{
		if (!(await FileActions.CanWriteAsync()) || !(await Dialogs.ConfirmDeleteFolderAsync(XamlRoot, group.Name, count, group.Saved)))
		{
			return;
		}
		try
		{
			LoadingBar.Visibility = Visibility.Visible;
			await AppServices.Cloud.DeleteFolderAsync(group);
			FileActions.Toast("“" + group.Name + "” deleted", "\ue74d");
			await LoadAsync((PathUtil.IsUnder(_path, group.Path) || _path == group.Path) ? "/" : _path);
		}
		catch (Exception e)
		{
			ShowNotice(InfoBarSeverity.Error, Transfers.Friendly(e));
		}
		finally
		{
			LoadingBar.Visibility = Visibility.Collapsed;
		}
	}

	private void OnDragOver(object sender, DragEventArgs e)
	{
		if (_mode == BrowserMode.Folder && e.DataView.Contains(StandardDataFormats.StorageItems))
		{
			e.AcceptedOperation = DataPackageOperation.Copy;
			string text = ((_path == "/") ? "My Cloud" : PathUtil.NameOf(_path));
			e.DragUIOverride.Caption = "Upload to " + text;
			DropText.Text = "Drop to upload to " + text;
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
		if (_mode != BrowserMode.Folder || !e.DataView.Contains(StandardDataFormats.StorageItems))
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
		string path = _path;
		List<(string, string)> files = new List<(string, string)>();
		await Task.Run(() =>
		{
			foreach (IStorageItem item in items)
			{
				if (item is StorageFile storageFile)
				{
					files.Add((storageFile.Path, path));
				}
				else if (item is StorageFolder storageFolder)
				{
					FileActions.Collect(storageFolder.Path, PathUtil.Combine(path, storageFolder.Name), files);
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
