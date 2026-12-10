using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Text;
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
using Clawgram.Core.Td;
using Clawgram.Core.Vault;
using Clawgram.Security;
using Clawgram.ViewModels;
using WinRT;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Security.Credentials.UI;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace Clawgram.Pages;

public sealed partial class VaultPage : Page
{
	
	private interface IVaultPage_BindingsScopeConnector
	{
		WeakReference Parent { get; set; }

		bool ContainsElement(int connectionId);

		void RegisterForElementConnection(int connectionId, IComponentConnector connector);
	}

	
	
	
	private readonly ObservableCollection<VaultItem> Items = new ObservableCollection<VaultItem>();

	private string _folder = "/";

	private string _query = "";

	private bool _loadingIndex;

	private bool _controlsReady;

	private IReadOnlyList<string>? _pendingAdd;

	private readonly HashSet<VaultItem> _thumbRequested = new HashSet<VaultItem>();

	private static readonly SemaphoreSlim ThumbSlots = new SemaphoreSlim(3);

	private const double IntroStepMs = 2800.0;

	private static readonly (string Title, string Body)[] IntroSteps = new (string, string)[4]
	{
		("Pick what's private", "Choose photos, videos or any file on this PC - or drop them on the window."),
		("Locked on this PC", "Each file is encrypted with AES-256 before it leaves your computer. Names, sizes and folders too."),
		("Kept in your Telegram", "Only the encrypted copy is uploaded, to a private channel in your own account. Nobody else can read it."),
		("Open it anywhere", "Unlock with your PIN on Windows, Android or the web. Without the PIN, it's just noise.")
	};

	private int _introStep;

	private DateTime _introStart;

	private bool _introRunning;

	private readonly List<Border> _introBars = new List<Border>();

	private Grid? _card;

	private Grid? _cipher;

	private Border? _tick;

	private Border? _lock;

	private TextBlock? _aes;

	private Border? _target;

	private Border? _targetTick;

	private StackPanel? _devices;

	private StackPanel? _pinDots;

	private Border? _phone;

	private bool _busy;

	private string? _pendingRecoveryKey;

	private DispatcherTimer? _lockoutTimer;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	private ListViewBase ActiveView
	{
		get
		{
			if (!AppSettings.Current.VaultGridView)
			{
				return List;
			}
			return Grid;
		}
	}

	private static VaultService Vault => VaultHost.Service;

	private async void OnAddFiles(object sender, RoutedEventArgs e)
	{
		FileOpenPicker fileOpenPicker = new FileOpenPicker
		{
			SuggestedStartLocation = PickerLocationId.PicturesLibrary,
			FileTypeFilter = { "*" }
		};
		FileActions.InitializePicker(fileOpenPicker);
		IReadOnlyList<StorageFile> readOnlyList = await fileOpenPicker.PickMultipleFilesAsync();
		if (readOnlyList != null && readOnlyList.Count != 0)
		{
			await AddLocalFilesAsync(readOnlyList.Select((StorageFile f) => f.Path).ToList());
		}
	}

	private void OnDragOver(object sender, DragEventArgs e)
	{
		if (Vault.IsUnlocked && e.DataView.Contains(StandardDataFormats.StorageItems))
		{
			e.AcceptedOperation = DataPackageOperation.Copy;
			e.DragUIOverride.Caption = "Encrypt into your vault";
		}
	}

	private async void OnDrop(object sender, DragEventArgs e)
	{
		if (!Vault.IsUnlocked || !e.DataView.Contains(StandardDataFormats.StorageItems))
		{
			return;
		}
		IReadOnlyList<IStorageItem> readOnlyList = await e.DataView.GetStorageItemsAsync();
		List<string> list = new List<string>();
		foreach (IStorageItem item in readOnlyList)
		{
			if (item is StorageFile storageFile)
			{
				list.Add(storageFile.Path);
			}
			else if (item is StorageFolder)
			{
				FileActions.Toast("Drop files, not folders, into the vault", "\ue783");
			}
		}
		if (list.Count > 0)
		{
			await AddLocalFilesAsync(list);
		}
	}

	private async Task AddLocalFilesAsync(IReadOnlyList<string> paths)
	{
		if (!Vault.IsUnlocked)
		{
			return;
		}
		CheckBox check = new CheckBox
		{
			Content = "Delete the originals from this PC after they're safely in the vault (Recycle Bin)",
			IsChecked = AppSettings.Current.VaultDeleteOriginals
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 12.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 440.0,
			Text = ((paths.Count == 1) ? "1 file" : $"{paths.Count} files") + " will be encrypted on this PC, then uploaded to your vault."
		});
		stackPanel.Children.Add(check);
		if (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = "Add to Private Vault",
			Content = stackPanel,
			PrimaryButtonText = "Encrypt & add",
			CloseButtonText = "Cancel",
			DefaultButton = ContentDialogButton.Primary,
			RequestedTheme = Theme.Element,
			CornerRadius = new CornerRadius(24.0)
		}.ShowAsync() == ContentDialogResult.Primary)
		{
			bool valueOrDefault = check.IsChecked == true;
			if (valueOrDefault != AppSettings.Current.VaultDeleteOriginals)
			{
				AppSettings.Current.VaultDeleteOriginals = valueOrDefault;
				AppSettings.Current.Save();
			}
			await VaultTransfers.AddLocalFilesAsync(paths, (_query.Length > 0) ? "/" : _folder, valueOrDefault);
		}
	}

	private async Task OpenFileAsync(VaultItem item)
	{
		VaultFile file = item.File;
		if (!AppSettings.Current.VaultOpenWarningShown)
		{
			if (!(await Dialogs.ConfirmAsync(XamlRoot, "Open outside the vault?", "To open this file, Clawgram decrypts a temporary copy on this PC and opens it with its Windows app. The copy is deleted when the vault locks, but the app you open it in may keep its own copies or recent-file history.", "Open")))
			{
				return;
			}
			AppSettings.Current.VaultOpenWarningShown = true;
			AppSettings.Current.Save();
		}
		try
		{
			item.Progress = 0.01;
			if (!(await Launcher.LaunchFileAsync(await StorageFile.GetFileFromPathAsync(await Vault.DecryptForViewingAsync(file, new Progress<VaultProgress>((VaultProgress p) =>
			{
				item.Progress = Math.Max(0.01, p.Fraction);
			}))))))
			{
				FileActions.Toast("No app on this PC can open this kind of file", "\ue783");
			}
		}
		catch (Exception e)
		{
			CrashLog.Write("vault-open", e);
			FileActions.Toast(VaultTransfers.Friendly(e), "\ue783");
		}
		finally
		{
			item.Progress = 0.0;
		}
	}

	private async Task ExportAsync(IReadOnlyList<VaultFile> files, bool moveOut)
	{
		if (files.Count == 0)
		{
			return;
		}
		List<(VaultFile File, string Path)> done;
		if (files.Count == 1 && !moveOut)
		{
			VaultFile vaultFile = files[0];
			FileSavePicker fileSavePicker = new FileSavePicker
			{
				SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(vaultFile.Name),
				SuggestedStartLocation = PickerLocationId.Downloads
			};
			string extension = System.IO.Path.GetExtension(vaultFile.Name);
			fileSavePicker.FileTypeChoices.Add((extension.Length > 1) ? (extension.TrimStart('.').ToUpperInvariant() + " file") : "File", new List<string>(1) { (extension.Length > 1) ? extension : "." });
			FileActions.InitializePicker(fileSavePicker);
			StorageFile target = await fileSavePicker.PickSaveFileAsync();
			if ((object)target == null)
			{
				return;
			}
			done = await VaultTransfers.ExportAsync(files, System.IO.Path.GetDirectoryName(target.Path), (VaultFile _) => target.Path);
		}
		else
		{
			FolderPicker folderPicker = new FolderPicker
			{
				SuggestedStartLocation = PickerLocationId.Downloads,
				FileTypeFilter = { "*" }
			};
			FileActions.InitializePicker(folderPicker);
			StorageFolder storageFolder = await folderPicker.PickSingleFolderAsync();
			if ((object)storageFolder == null)
			{
				return;
			}
			done = await VaultTransfers.ExportAsync(files, storageFolder.Path);
		}
		if (done.Count == 0)
		{
			return;
		}
		if (moveOut)
		{
			try
			{
				await Vault.DeleteFilesAsync(done.Select(((VaultFile File, string Path) d) => d.File).ToList());
			}
			catch (Exception e)
			{
				FileActions.Toast("Exported, but couldn't remove from the vault: " + VaultTransfers.Friendly(e), "\ue783");
				return;
			}
			FileActions.Toast((done.Count == 1) ? "1 file moved out of the vault" : $"{done.Count} files moved out of the vault", "\ue8de");
		}
		else
		{
			FileActions.Toast((done.Count == 1) ? "1 file exported" : $"{done.Count} files exported", "\ue896");
		}
	}

	private void OnBulkExport(object sender, RoutedEventArgs e)
	{
		ExportAsync(FilesOf(Selected()), moveOut: false);
	}

	private async void OnBulkMoveOut(object sender, RoutedEventArgs e)
	{
		List<VaultFile> files = FilesOf(Selected());
		if (files.Count != 0 && await Dialogs.ConfirmAsync(XamlRoot, "Move out of the vault?", "The files are decrypted into a folder you choose and then deleted from the vault. They won't be encrypted any more.", "Choose folder"))
		{
			await ExportAsync(files, moveOut: true);
		}
	}

	private async void OnNewFolder(object sender, RoutedEventArgs e)
	{
		bool flag = !AppServices.IsPro;
		if (flag)
		{
			flag = !(await Dialogs.ShowProAsync(XamlRoot, ProReason.VaultFolders));
		}
		if (flag)
		{
			return;
		}
		string parent = ((_query.Length > 0) ? "/" : _folder);
		(string, string)? tuple = await Dialogs.NewFolderAsync(XamlRoot, topLevel: true, AppServices.IsPro, "New vault folder", "PURPLE");
		if (!tuple.HasValue)
		{
			return;
		}
		(string, string) valueOrDefault = tuple.GetValueOrDefault();
		string text = VaultService.ValidateFolderName(valueOrDefault.Item1);
		if (text != null)
		{
			FileActions.Toast(text, "\ue783");
			return;
		}
		try
		{
			await Vault.CreateFolderAsync(parent, valueOrDefault.Item1, valueOrDefault.Item2);
		}
		catch (Exception e2)
		{
			FileActions.Toast(VaultTransfers.Friendly(e2), "\ue783");
		}
	}

	private async Task RenameAsync(VaultItem item)
	{
		VaultFile f = item.File;
		if ((object)f != null)
		{
			string name = await Dialogs.PromptAsync(XamlRoot, "Rename", "Name", f.Name, "Rename", (string s) => (!s.Contains('/') && !s.Contains('\\')) ? null : "A name can't contain / or \\.");
			if (name != null && !(name == f.Name))
			{
				await Run(() => Vault.UpdateFileMetaAsync(f, name), "Renamed");
			}
			return;
		}
		string old = item.FolderPath;
		string current = Vault.Index.AccentOf(old) ?? "PURPLE";
		(string, string)? tuple = await Dialogs.EditFolderAsync(XamlRoot, NameOf(old), current, AppServices.IsPro);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Name, string Accent) pick = tuple.GetValueOrDefault();
		bool renamed = pick.Name != NameOf(old);
		bool recolour = pick.Accent != current;
		if (!renamed && !recolour)
		{
			return;
		}
		if (renamed)
		{
			string text = VaultService.ValidateFolderName(pick.Name);
			if (text != null)
			{
				FileActions.Toast(text, "\ue783");
				return;
			}
		}
		string target = (renamed ? VaultMeta.Combine(VaultMeta.ParentOf(old), pick.Name) : old);
		if (!renamed || !Vault.Index.AllFolders().Contains(target, StringComparer.Ordinal))
		{
			await Run(async () =>
			{
				if (renamed)
				{
					await Vault.MoveFolderAsync(old, target);
				}
				if (recolour)
				{
					await Vault.SetFolderColorAsync(target, pick.Accent);
				}
			}, renamed ? "Folder renamed" : "Colour updated");
		}
		else
		{
			FileActions.Toast("A folder with that name already exists", "\ue783");
		}
	}

	private async Task MoveAsync(IReadOnlyList<VaultItem> items)
	{
		if (items.Count == 0)
		{
			return;
		}
		List<string> moving = (from i in items
			where i.IsFolder
			select i.FolderPath).ToList();
		List<string> folders = (from f in Vault.Index.AllFolders()
			where !moving.Any((string m) => VaultMeta.IsUnder(f, m))
			select f).ToList();
		string target = await VaultDialogs.ChooseFolderAsync(XamlRoot, folders, "Move to vault folder");
		if (target == null)
		{
			return;
		}
		target = VaultMeta.NormalisePath(target);
		await Run(async () =>
		{
			foreach (VaultItem item in items)
			{
				VaultFile file = item.File;
				if ((object)file != null)
				{
					if (file.Folder != target)
					{
						await Vault.UpdateFileMetaAsync(file, null, target);
					}
				}
				else if (VaultMeta.ParentOf(item.FolderPath) != target)
				{
					string text = VaultMeta.Combine(target, NameOf(item.FolderPath));
					if (Vault.Index.AllFolders().Contains(text, StringComparer.Ordinal))
					{
						throw new VaultException("A folder with that name already exists there.");
					}
					await Vault.MoveFolderAsync(item.FolderPath, text);
				}
			}
		}, (items.Count == 1) ? "Moved" : $"Moved {items.Count} items");
	}

	private async Task DeleteAsync(IReadOnlyList<VaultItem> items)
	{
		if (items.Count == 0)
		{
			return;
		}
		List<VaultFile> files = FilesOf(items);
		List<string> folders = (from i in items
			where i.IsFolder
			select i.FolderPath).ToList();
		string text;
		if (items.Count != 1)
		{
			text = $"{items.Count} items ({files.Count} file{((files.Count == 1) ? "" : "s")})";
		}
		else
		{
			text = (items[0].IsFolder ? "this folder and everything in it" : "this file");
		}
		if (!(await Dialogs.ConfirmAsync(XamlRoot, "Delete from the vault?", "Permanently delete " + text + " from your vault on every device? This can't be undone.", "Delete", destructive: true)))
		{
			return;
		}
		await Run(async () =>
		{
			await Vault.DeleteFilesAsync(files);
			foreach (string item in folders)
			{
				await Vault.DeleteFolderAsync(item);
			}
		}, "Deleted");
	}

	private void OnBulkMove(object sender, RoutedEventArgs e)
	{
		MoveAsync(Selected());
	}

	private void OnBulkDelete(object sender, RoutedEventArgs e)
	{
		DeleteAsync(Selected());
	}

	private async Task Run(Func<Task> action, string done)
	{
		IndexRing.IsActive = true;
		try
		{
			await action();
			FileActions.Toast(done);
		}
		catch (Exception e)
		{
			CrashLog.Write("vault-op", e);
			FileActions.Toast(VaultTransfers.Friendly(e), "\ue783");
		}
		finally
		{
			IndexRing.IsActive = false;
			Rebuild();
		}
	}

	private void OnItemRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		object obj = (e.OriginalSource as FrameworkElement)?.DataContext;
		VaultItem item = obj as VaultItem;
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
		List<VaultItem> selection = Selected();
		MenuFlyout menuFlyout = new MenuFlyout();
		if (selection.Count == 1)
		{
			if (item.IsFolder)
			{
				menuFlyout.Items.Add(Item("Open", "\ue8da", () =>
				{
					SearchBox.Text = "";
					_query = "";
					_folder = item.FolderPath;
					Rebuild();
				}));
			}
			else
			{
				menuFlyout.Items.Add(Item("Open", "\ue8e5", () =>
				{
					OpenFileAsync(item);
				}));
			}
			menuFlyout.Items.Add(Item(item.IsFolder ? "Export folder…" : "Save as…", "\ue792", () =>
			{
				ExportAsync(FilesOf(selection), moveOut: false);
			}));
			menuFlyout.Items.Add(Item("Move out of vault…", "\ue8de", () =>
			{
				OnBulkMoveOut(this, new RoutedEventArgs());
			}));
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(Item("Rename", "\ue8ac", () =>
			{
				RenameAsync(item);
			}));
			menuFlyout.Items.Add(Item("Move to…", "\ue8de", () =>
			{
				MoveAsync(selection);
			}));
		}
		else
		{
			menuFlyout.Items.Add(Item($"Export {selection.Count} items…", "\ue792", () =>
			{
				ExportAsync(FilesOf(selection), moveOut: false);
			}));
			menuFlyout.Items.Add(Item("Move out of vault…", "\ue8de", () =>
			{
				OnBulkMoveOut(this, new RoutedEventArgs());
			}));
			menuFlyout.Items.Add(Item("Move to…", "\ue8de", () =>
			{
				MoveAsync(selection);
			}));
		}
		menuFlyout.Items.Add(new MenuFlyoutSeparator());
		MenuFlyoutItem menuFlyoutItem = Item((selection.Count == 1) ? "Delete" : $"Delete {selection.Count} items", "\ue74d", () =>
		{
			DeleteAsync(selection);
		});
		menuFlyoutItem.Foreground = Brushes.Resource("ClawgramRedBrush");
		menuFlyout.Items.Add(menuFlyoutItem);
		menuFlyout.ShowAt((FrameworkElement)e.OriginalSource, e.GetPosition((UIElement)e.OriginalSource));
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

	private void InitBrowserControls()
	{
		if (!_controlsReady)
		{
			_controlsReady = true;
			Grid.ItemsSource = Items;
			List.ItemsSource = Items;
			string sort = AppSettings.Current.VaultSort;
			SortBox.SelectedItem = SortBox.Items.OfType<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => (string)i.Tag == sort) ?? SortBox.Items[0];
			ApplyViewMode();
		}
	}

	private async Task OpenBrowserAsync()
	{
		GatePanel.Visibility = Visibility.Collapsed;
		BrowserPanel.Visibility = Visibility.Visible;
		Rebuild();
		if (_loadingIndex)
		{
			return;
		}
		_loadingIndex = true;
		IndexRing.IsActive = true;
		try
		{
			await Vault.LoadIndexAsync();
			if (Vault.Index.Unreadable > 0)
			{
				FileActions.Toast((Vault.Index.Unreadable == 1) ? "1 vault item couldn't be decrypted" : $"{Vault.Index.Unreadable} vault items couldn't be decrypted", "\ue7ba");
			}
		}
		catch (Exception e)
		{
			CrashLog.Write("vault-index", e);
			if (Vault.IsUnlocked)
			{
				FileActions.Toast("Couldn't load the vault: " + VaultTransfers.Friendly(e), "\ue783");
			}
		}
		finally
		{
			_loadingIndex = false;
			IndexRing.IsActive = false;
		}
		if (Vault.IsUnlocked)
		{
			Rebuild();
			IReadOnlyList<string> pendingAdd = _pendingAdd;
			if (pendingAdd != null && pendingAdd.Count > 0)
			{
				_pendingAdd = null;
				await AddLocalFilesAsync(pendingAdd);
			}
		}
	}

	private void Rebuild()
	{
		if (!Vault.IsUnlocked)
		{
			return;
		}
		VaultIndex index = Vault.Index;
		if (_folder != "/" && !index.AllFolders().Contains(_folder, StringComparer.Ordinal))
		{
			_folder = "/";
		}
		IEnumerable<VaultItem> source;
		IEnumerable<VaultItem> enumerable;
		if (_query.Length > 0)
		{
			source = from f in index.AllFolders()
				where f != "/" && NameOf(f).Contains(_query, StringComparison.CurrentCultureIgnoreCase)
				select VaultItem.ForFolder(f, Enumerable.Count(index.Files, (VaultFile x) => VaultMeta.IsUnder(x.Folder, f)), index.AccentOf(f));
			enumerable = Sort(index.Files.Where((VaultFile f) => f.Name.Contains(_query, StringComparison.CurrentCultureIgnoreCase))).Select(VaultItem.ForFile);
		}
		else
		{
			source = from f in index.SubfoldersOf(_folder)
				select VaultItem.ForFolder(f, Enumerable.Count(index.Files, (VaultFile x) => VaultMeta.IsUnder(x.Folder, f)), index.AccentOf(f));
			enumerable = Sort(index.FilesIn(_folder)).Select(VaultItem.ForFile);
		}
		Dictionary<string, VaultItem> dictionary = Items.Where((VaultItem i) => (object)i.File != null && (object)i.Thumbnail != null).ToDictionary((VaultItem i) => i.File.Id, (VaultItem i) => i);
		Items.Clear();
		_thumbRequested.Clear();
		foreach (VaultItem item in source.OrderBy((VaultItem f) => f.Name, StringComparer.CurrentCultureIgnoreCase))
		{
			Items.Add(item);
		}
		foreach (VaultItem item2 in enumerable)
		{
			ObservableCollection<VaultItem> items = Items;
			VaultFile file = item2.File;
			items.Add(((object)file != null && dictionary.TryGetValue(file.Id, out var value) && value.File == file) ? value : item2);
		}
		foreach (VaultItem item3 in dictionary.Values.Where((VaultItem i) => !Items.Contains(i)))
		{
			item3.DropThumbnail();
		}
		SummaryText.Text = ((index.Files.Count == 1) ? "1 file" : $"{index.Files.Count} files") + " · " + TelegramCloud.FormatBytes(index.TotalSize) + " · end-to-end encrypted";
		EmptyText.Text = ((_query.Length > 0) ? "No matches in your vault." : "Nothing here yet. Add files or drop them here - they're encrypted before they leave this PC.");
		EmptyPanel.Visibility = ((Items.Count != 0 || _loadingIndex) ? Visibility.Collapsed : Visibility.Visible);
		BuildCrumbs();
		UpdateSelectionBar();
	}

	private static string NameOf(string path)
	{
		return path.Substring(path.LastIndexOf('/') + 1);
	}

	private static IEnumerable<VaultFile> Sort(IEnumerable<VaultFile> files)
	{
		string vaultSort = AppSettings.Current.VaultSort;
		if (!(vaultSort == "name"))
		{
			if (vaultSort == "size")
			{
				return files.OrderByDescending((VaultFile f) => f.Size);
			}
			return files.OrderByDescending((VaultFile f) => f.Meta.Added);
		}
		return files.OrderBy((VaultFile f) => f.Name, StringComparer.CurrentCultureIgnoreCase);
	}

	private void BuildCrumbs()
	{
		List<Crumb> list = new List<Crumb>
		{
			new Crumb("Vault", "/")
		};
		if (_query.Length > 0)
		{
			list.Add(new Crumb("Search “" + _query + "”", _folder));
		}
		else
		{
			string text = "";
			string[] array = _folder.Split('/', StringSplitOptions.RemoveEmptyEntries);
			foreach (string text2 in array)
			{
				text = text + "/" + text2;
				list.Add(new Crumb(text2, text));
			}
		}
		Crumbs.ItemsSource = list;
	}

	private void OnCrumbClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
	{
		if (args.Item is Crumb crumb)
		{
			SearchBox.Text = "";
			_query = "";
			_folder = crumb.Path;
			Rebuild();
		}
	}

	private void OnSearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
	{
		_query = sender.Text.Trim();
		Rebuild();
	}

	private void OnSortChanged(object sender, SelectionChangedEventArgs e)
	{
		if (SortBox.SelectedItem is ComboBoxItem { Tag: string tag } && !(tag == AppSettings.Current.VaultSort))
		{
			AppSettings.Current.VaultSort = tag;
			AppSettings.Current.Save();
			Rebuild();
		}
	}

	private void OnToggleView(object sender, RoutedEventArgs e)
	{
		AppSettings.Current.VaultGridView = !AppSettings.Current.VaultGridView;
		AppSettings.Current.Save();
		ApplyViewMode();
	}

	private void ApplyViewMode()
	{
		bool vaultGridView = AppSettings.Current.VaultGridView;
		Grid.Visibility = ((!vaultGridView) ? Visibility.Collapsed : Visibility.Visible);
		List.Visibility = (vaultGridView ? Visibility.Collapsed : Visibility.Visible);
		ViewGlyph.Glyph = (vaultGridView ? "\ue8fd" : "\uf0e2");
	}

	private void OnItemClick(object sender, ItemClickEventArgs e)
	{
		if (e.ClickedItem is VaultItem vaultItem)
		{
			if (vaultItem.IsFolder)
			{
				SearchBox.Text = "";
				_query = "";
				_folder = vaultItem.FolderPath;
				Rebuild();
			}
			else
			{
				OpenFileAsync(vaultItem);
			}
		}
	}

	private void OnContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
	{
		if (!args.InRecycleQueue && args.Item is VaultItem { WantsThumbnail: not false } vaultItem && _thumbRequested.Add(vaultItem))
		{
			LoadThumbAsync(vaultItem);
		}
	}

	private async Task LoadThumbAsync(VaultItem item)
	{
		await ThumbSlots.WaitAsync();
		try
		{
			if (Vault.IsUnlocked && Items.Contains(item))
			{
				byte[] array = await Vault.ThumbnailAsync(item.File);
				if (array != null && Vault.IsUnlocked)
				{
					await item.ShowThumbnailAsync(array);
				}
			}
		}
		finally
		{
			ThumbSlots.Release();
		}
	}

	private void DropThumbnails()
	{
		foreach (VaultItem item in Items)
		{
			item.DropThumbnail();
		}
		_thumbRequested.Clear();
	}

	private List<VaultItem> Selected()
	{
		return (AppSettings.Current.VaultGridView ? Grid.SelectedItems : List.SelectedItems).OfType<VaultItem>().ToList();
	}

	private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		UpdateSelectionBar();
	}

	private void UpdateSelectionBar()
	{
		int count = Selected().Count;
		SelectionBar.Visibility = ((count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		SelectionText.Text = $"{count} selected";
	}

	private void OnClearSelection(object sender, RoutedEventArgs e)
	{
		Grid.SelectedItems.Clear();
		List.SelectedItems.Clear();
	}

	private static List<VaultFile> FilesOf(IEnumerable<VaultItem> items)
	{
		VaultIndex index = Vault.Index;
		Dictionary<string, VaultFile> dictionary = new Dictionary<string, VaultFile>();
		foreach (VaultItem i in items)
		{
			VaultFile file = i.File;
			if ((object)file != null)
			{
				dictionary[file.Id] = file;
				continue;
			}
			foreach (VaultFile item in index.Files.Where((VaultFile x) => VaultMeta.IsUnder(x.Folder, i.FolderPath)))
			{
				dictionary[item.Id] = item;
			}
		}
		return dictionary.Values.ToList();
	}

	private void ShowIntro()
	{
		GatePanel.Visibility = Visibility.Collapsed;
		BrowserPanel.Visibility = Visibility.Collapsed;
		IntroPanel.Visibility = Visibility.Visible;
		BuildIntroScene();
		GoIntro(0);
		if (!_introRunning)
		{
			_introRunning = true;
			CompositionTarget.Rendering += OnIntroFrame;
		}
	}

	private void StopIntro()
	{
		if (_introRunning)
		{
			_introRunning = false;
			CompositionTarget.Rendering -= OnIntroFrame;
		}
	}

	private void OnIntroContinue(object sender, RoutedEventArgs e)
	{
		StopIntro();
		AppSettings.Current.VaultIntroSeen = true;
		AppSettings.Current.Save();
		IntroPanel.Visibility = Visibility.Collapsed;
		ShowStateAsync(refresh: true);
	}

	private void OnIntroNext(object sender, RoutedEventArgs e)
	{
		GoIntro((_introStep + 1) % IntroSteps.Length);
	}

	private void GoIntro(int step)
	{
		_introStep = step;
		_introStart = DateTime.UtcNow;
		IntroCount.Text = $"{step + 1} / {IntroSteps.Length}";
		IntroTitle.Text = IntroSteps[step].Title;
		IntroBody.Text = IntroSteps[step].Body;
		IntroCaption.Opacity = 0.0;
		IntroStage.Opacity = 0.0;
	}

	private void OnIntroFrame(object? sender, object e)
	{
		double num = Math.Clamp((DateTime.UtcNow - _introStart).TotalMilliseconds / 2800.0, 0.0, 1.0);
		if (num >= 1.0)
		{
			GoIntro((_introStep + 1) % IntroSteps.Length);
			return;
		}
		for (int i = 0; i < _introBars.Count; i++)
		{
			double num2;
			if (i < _introStep)
			{
				num2 = 1.0;
			}
			else
			{
				num2 = ((i == _introStep) ? num : 0.0);
			}
			Border border = _introBars[i];
			if (border.Child is Border border2 && border.ActualWidth > 0.0)
			{
				border2.Width = border.ActualWidth * num2;
			}
		}
		double num3 = Ease(Seg(num, 0.0, 0.12));
		IntroStage.Opacity = num3;
		CompositeTransform introStageTransform = IntroStageTransform;
		double scaleX = (IntroStageTransform.ScaleY = 0.95 + 0.05 * num3);
		introStageTransform.ScaleX = scaleX;
		IntroStageTransform.CenterX = IntroStage.ActualWidth / 2.0;
		IntroStageTransform.CenterY = IntroStage.ActualHeight / 2.0;
		IntroCaption.Opacity = Ease(Seg(num, 0.04, 0.16));
		RenderScene(_introStep, num);
	}

	private static double Seg(double p, double from, double to)
	{
		return Math.Clamp((p - from) / (to - from), 0.0, 1.0);
	}

	private static double Ease(double x)
	{
		return 1.0 - Math.Pow(1.0 - x, 3.0);
	}

	private static Brush Res(string key)
	{
		return Brushes.Resource(key);
	}

	private void BuildIntroScene()
	{
		if ((object)_card != null)
		{
			return;
		}
		for (int i = 0; i < IntroSteps.Length; i++)
		{
			Border border = new Border
			{
				Height = 3.0,
				CornerRadius = new CornerRadius(2.0),
				Background = Res("ClawgramHairlineBrush"),
				Child = new Border
				{
					Height = 3.0,
					Width = 0.0,
					CornerRadius = new CornerRadius(2.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					Background = Res("ClawgramInkBrush")
				}
			};
			Microsoft.UI.Xaml.Controls.Grid.SetColumn(border, i);
			IntroSegments.Children.Add(border);
			_introBars.Add(border);
		}
		Brush brush = Res("ClawgramAccentBrush");
		_phone = Centered(new Border
		{
			Width = 130.0,
			Height = 220.0,
			CornerRadius = new CornerRadius(26.0),
			BorderBrush = Res("ClawgramInkBrush"),
			BorderThickness = new Thickness(2.0)
		});
		_card = Centered(new Grid
		{
			Width = 140.0,
			Height = 108.0,
			CornerRadius = new CornerRadius(20.0),
			Background = Res("ClawgramAccentContainerBrush")
		});
		_card.Children.Add(new Ellipse
		{
			Width = 18.0,
			Height = 18.0,
			Fill = brush,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 20.0, 30.0, 0.0)
		});
		Polygon polygon = new Polygon
		{
			Fill = brush,
			Opacity = 0.7
		};
		(double, double)[] array = new (double, double)[7]
		{
			(0.0, 92.0),
			(49.0, 50.0),
			(84.0, 82.0),
			(105.0, 66.0),
			(140.0, 92.0),
			(140.0, 108.0),
			(0.0, 108.0)
		};
		for (int j = 0; j < array.Length; j++)
		{
			var (x, y) = array[j];
			polygon.Points.Add(new Point(x, y));
		}
		_card.Children.Add(polygon);
		_cipher = new Grid();
		Random random = new Random(7);
		for (int k = 0; k < 8; k++)
		{
			_cipher.ColumnDefinitions.Add(new ColumnDefinition());
		}
		for (int l = 0; l < 8; l++)
		{
			_cipher.RowDefinitions.Add(new RowDefinition());
		}
		for (int m = 0; m < 8; m++)
		{
			for (int n = 0; n < 8; n++)
			{
				double num = random.NextDouble();
				Rectangle rectangle = new Rectangle
				{
					Fill = ((num > 0.5) ? Res("ClawgramInkBrush") : brush),
					Tag = (m, 0.15 + num * 0.55),
					Opacity = 0.0
				};
				Microsoft.UI.Xaml.Controls.Grid.SetColumn(rectangle, m);
				Microsoft.UI.Xaml.Controls.Grid.SetRow(rectangle, n);
				_cipher.Children.Add(rectangle);
			}
		}
		_card.Children.Add(_cipher);
		_tick = Centered(Badge("\ue73e", 26.0, Res("ClawgramInkBrush"), Res("ClawgramOnInkBrush")));
		_tick.Margin = new Thickness(130.0, -110.0, 0.0, 0.0);
		_lock = Centered(Badge("\ue72e", 52.0, Res("ClawgramInkBrush"), Res("ClawgramOnInkBrush"), 18.0));
		_lock.Margin = new Thickness(0.0, 150.0, 0.0, 0.0);
		_aes = Centered(new TextBlock
		{
			Text = "AES-256",
			FontWeight = FontWeights.SemiBold,
			FontSize = 12.0,
			Foreground = Res("ClawgramMutedBrush"),
			Margin = new Thickness(0.0, -160.0, 0.0, 0.0)
		});
		_target = Centered(Badge("\ue724", 60.0, Res("ClawgramInkBrush"), Res("ClawgramOnInkBrush"), 18.0));
		_target.Margin = new Thickness(0.0, -150.0, 0.0, 0.0);
		_targetTick = Centered(Badge("\ue73e", 22.0, Brushes.Solid("#2FB36B"), Brushes.Solid("#FFFFFF")));
		_targetTick.Margin = new Thickness(52.0, -200.0, 0.0, 0.0);
		_devices = Centered(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 12.0,
			Margin = new Thickness(0.0, -170.0, 0.0, 0.0)
		});
		string[] array2 = new string[3] { "\ue7f8", "\ue8ea", "\ue774" };
		foreach (string glyph in array2)
		{
			_devices.Children.Add(Badge(glyph, 48.0, Res("ClawgramCardBrush"), Res("ClawgramInkBrush"), 14.0));
		}
		_pinDots = Centered(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			Margin = new Thickness(0.0, 170.0, 0.0, 0.0)
		});
		for (int num2 = 0; num2 < 6; num2++)
		{
			_pinDots.Children.Add(new Ellipse
			{
				Width = 11.0,
				Height = 11.0,
				Fill = Res("ClawgramInkBrush"),
				Opacity = 0.14
			});
		}
		AddTo<Border>(_phone);
		AddTo<Border>(_target);
		AddTo<Border>(_targetTick);
		AddTo<StackPanel>(_devices);
		AddTo<Grid>(_card);
		AddTo<Border>(_tick);
		AddTo<Border>(_lock);
		AddTo<TextBlock>(_aes);
		AddTo<StackPanel>(_pinDots);
		T AddTo<T>(T el) where T : notnull, UIElement
		{
			IntroStage.Children.Add(el);
			return el;
		}
	}

	private static T Centered<T>(T el) where T : FrameworkElement
	{
		el.HorizontalAlignment = HorizontalAlignment.Center;
		el.VerticalAlignment = VerticalAlignment.Center;
		el.RenderTransform = new CompositeTransform();
		el.RenderTransformOrigin = new Point(0.5, 0.5);
		return el;
	}

	private static Border Badge(string glyph, double size, Brush bg, Brush fg, double radius = -1.0)
	{
		return new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius((radius < 0.0) ? (size / 2.0) : radius),
			Background = bg,
			Child = new FontIcon
			{
				Glyph = glyph,
				FontSize = size * 0.45,
				Foreground = fg
			}
		};
	}

	private static void Pose(UIElement? el, double opacity, double scale = 1.0, double dy = 0.0)
	{
		if ((object)el != null)
		{
			el.Opacity = opacity;
			el.Visibility = ((opacity <= 0.001) ? Visibility.Collapsed : Visibility.Visible);
			if (el.RenderTransform is CompositeTransform compositeTransform)
			{
				double scaleX = (compositeTransform.ScaleY = scale);
				compositeTransform.ScaleX = scaleX;
				compositeTransform.TranslateY = dy;
			}
		}
	}

	private void Scramble(double amount)
	{
		if ((object)_cipher == null)
		{
			return;
		}
		foreach (UIElement child in _cipher.Children)
		{
			if (child is Rectangle { Tag: var tag } rectangle && tag is ValueTuple<int, double> tuple2)
			{
				int item = tuple2.Item1;
				double item2 = tuple2.Item2;
				double num = (double)item / 8.0 * 0.7;
				rectangle.Opacity = item2 * Seg(amount, num, num + 0.3);
			}
		}
	}

	private void RenderScene(int step, double p)
	{
		UIElement[] array = new UIElement[9] { _phone, _card, _tick, _lock, _aes, _target, _targetTick, _devices, _pinDots };
		for (int i = 0; i < array.Length; i++)
		{
			Pose(array[i], 0.0);
		}
		switch (step)
		{
		case 0:
		{
			double num4 = Ease(Seg(p, 0.05, 0.45));
			double num5 = Seg(p, 0.55, 0.75);
			Pose(_phone, 1.0);
			Pose(_card, num4, 1.0 - 0.06 * Math.Sin(num5 * Math.PI), (1.0 - num4) * 140.0);
			Scramble(0.0);
			double num6 = Ease(Seg(p, 0.6, 0.8));
			Pose(_tick, num6, num6);
			return;
		}
		case 1:
		{
			Pose(_card, 1.0);
			Scramble(Seg(p, 0.08, 0.6));
			Pose(_aes, Seg(p, 0.2, 0.4));
			double num3 = Ease(Seg(p, 0.55, 0.85));
			Pose(_lock, num3, num3, -12.0 * (1.0 - Seg(p, 0.78, 0.9)));
			return;
		}
		case 2:
		{
			double num = Ease(Seg(p, 0.15, 0.7));
			Scramble(1.0);
			Pose(_target, 1.0);
			double num2 = Ease(Seg(p, 0.72, 0.9));
			Pose(_targetTick, num2, num2);
			Pose(_card, 1.0 - Seg(p, 0.6, 0.72), 1.0 - num * 0.7, 40.0 - num * 190.0);
			return;
		}
		}
		double num7 = Ease(Seg(p, 0.5, 0.7));
		Pose(_card, 1.0, 0.9 + 0.1 * num7);
		Scramble(1.0 - num7);
		Pose(_devices, 1.0);
		for (int j = 0; j < _devices.Children.Count; j++)
		{
			double num8 = Seg(p, 0.6 + (double)j * 0.08, 0.72 + (double)j * 0.08);
			Border border = (Border)_devices.Children[j];
			border.Background = ((num8 > 0.5) ? Res("ClawgramInkBrush") : Res("ClawgramCardBrush"));
			((FontIcon)border.Child).Foreground = ((num8 > 0.5) ? Res("ClawgramOnInkBrush") : Res("ClawgramInkBrush"));
		}
		Pose(_pinDots, 1.0);
		int num9 = (int)(Seg(p, 0.05, 0.5) * 6.0);
		for (int k = 0; k < _pinDots.Children.Count; k++)
		{
			_pinDots.Children[k].Opacity = ((k < num9) ? 1.0 : 0.14);
		}
	}

	public VaultPage()
	{
		InitializeComponent();
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
	}

	protected override void OnNavigatedTo(NavigationEventArgs e)
	{
		base.OnNavigatedTo(e);
		_pendingAdd = e.Parameter as IReadOnlyList<string>;
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		Vault.Changed += OnVaultChanged;
		VaultHost.Locked += OnVaultLocked;
		InitBrowserControls();
		if (!AppSettings.Current.VaultIntroSeen && !Vault.IsUnlocked)
		{
			ShowIntro();
		}
		else
		{
			ShowStateAsync(refresh: true);
		}
	}

	private void OnUnloaded(object sender, RoutedEventArgs e)
	{
		Vault.Changed -= OnVaultChanged;
		VaultHost.Locked -= OnVaultLocked;
		_lockoutTimer?.Stop();
		StopIntro();
		DropThumbnails();
	}

	private void OnVaultChanged()
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			if (Vault.IsUnlocked && BrowserPanel.Visibility == Visibility.Visible)
			{
				Rebuild();
			}
		});
	}

	private void OnVaultLocked()
	{
		DispatcherQueue.TryEnqueue(() =>
		{
			DropThumbnails();
			Items.Clear();
			ShowStateAsync(refresh: false);
		});
	}

	private void ShowOnly(UIElement? panel)
	{
		UIElement[] array = new UIElement[5] { LoadingPanel, SetupPanel, RecoveryPanel, UnlockPanel, ErrorPanel };
		foreach (UIElement obj in array)
		{
			obj.Visibility = ((!(obj == panel)) ? Visibility.Collapsed : Visibility.Visible);
		}
		GatePanel.Visibility = Visibility.Visible;
		BrowserPanel.Visibility = Visibility.Collapsed;
	}

	private async Task ShowStateAsync(bool refresh)
	{
		if (Vault.IsUnlocked)
		{
			await OpenBrowserAsync();
			return;
		}
		bool flag = refresh;
		if (!flag)
		{
			VaultState state = Vault.State;
			bool flag2 = (((uint)state <= 1u || state == VaultState.Error) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			GateTitle.Text = "Private Vault";
			GateLead.Text = "End-to-end encrypted storage for your most private files.";
			LoadingText.Text = "Looking for your vault…";
			ShowOnly(LoadingPanel);
			TelegramSession session = AppServices.Session;
			if (session == null || session.State.Step != AuthStep.Ready)
			{
				ShowError("Sign in to Telegram first.");
				return;
			}
			await Vault.RefreshStatusAsync();
		}
		switch (Vault.State)
		{
		case VaultState.NeedsSetup:
			ShowSetup();
			break;
		case VaultState.Locked:
			await ShowUnlockAsync();
			break;
		case VaultState.Unlocked:
			await OpenBrowserAsync();
			break;
		default:
			ShowError(Vault.LastError ?? "Couldn't open the vault.");
			break;
		}
	}

	private void ShowError(string message)
	{
		ErrorText.Text = message;
		ShowOnly(ErrorPanel);
	}

	private void OnRetry(object sender, RoutedEventArgs e)
	{
		ShowStateAsync(refresh: true);
	}

	private void ShowSetup()
	{
		GateTitle.Text = "Set up your Private Vault";
		GateLead.Text = "Keep photos, videos and documents that only you can open - on any device.";
		PasswordBox setupPin = SetupPin;
		string password = (SetupPin2.Password = "");
		setupPin.Password = password;
		ShowOnly(SetupPanel);
		SetupPin.Focus(FocusState.Programmatic);
	}

	private void OnSetupInputChanged(object sender, RoutedEventArgs e)
	{
		string password = SetupPin.Password;
		string password2 = SetupPin2.Password;
		string text = null;
		if (password.Length > 0 && !VaultCrypto.IsValidPassword(password))
		{
			text = "Use at least 6 digits or characters.";
		}
		else if (password2.Length > 0 && password != password2)
		{
			text = "The two entries don't match.";
		}
		SetupError.Text = text ?? "";
		SetupError.Visibility = ((text == null) ? Visibility.Collapsed : Visibility.Visible);
		SetupButton.IsEnabled = text == null && password.Length > 0 && password == password2 && !_busy;
	}

	private async void OnCreateVault(object sender, RoutedEventArgs e)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		SetupButton.IsEnabled = false;
		LoadingText.Text = "Creating your vault…";
		ShowOnly(LoadingPanel);
		try
		{
			string key = await Vault.SetupAsync(SetupPin.Password);
			PasswordBox setupPin = SetupPin;
			string password = (SetupPin2.Password = "");
			setupPin.Password = password;
			await ShowRecoveryKeyAsync(key, "Your vault is ready", "Save this recovery key now. You'll need it if you ever forget your PIN or password.");
		}
		catch (Exception ex)
		{
			CrashLog.Write("vault-setup", ex);
			ShowSetup();
			SetupError.Text = ((ex is VaultException) ? ex.Message : ("Couldn't create the vault: " + VaultTransfers.Friendly(ex)));
			SetupError.Visibility = Visibility.Visible;
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task ShowRecoveryKeyAsync(string key, string title, string lead)
	{
		_pendingRecoveryKey = key;
		GateTitle.Text = title;
		GateLead.Text = lead;
		RecoveryKeyText.Text = key;
		SavedCheck.IsChecked = false;
		RecoveryDone.IsEnabled = false;
		bool flag = await HelloGate.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available;
		SetupHello.Visibility = ((!flag || VaultHost.HasHelloKey) ? Visibility.Collapsed : Visibility.Visible);
		SetupHello.IsChecked = false;
		ShowOnly(RecoveryPanel);
	}

	private void OnCopyRecovery(object sender, RoutedEventArgs e)
	{
		if (_pendingRecoveryKey != null)
		{
			DataPackage dataPackage = new DataPackage();
			dataPackage.SetText(_pendingRecoveryKey);
			Clipboard.SetContent(dataPackage);
			FileActions.Toast("Recovery key copied", "\ue8c8");
		}
	}

	private void OnSavedChanged(object sender, RoutedEventArgs e)
	{
		RecoveryDone.IsEnabled = SavedCheck.IsChecked == true;
	}

	private async void OnRecoveryDone(object sender, RoutedEventArgs e)
	{
		_pendingRecoveryKey = null;
		RecoveryKeyText.Text = "";
		if (SetupHello.Visibility == Visibility.Visible && SetupHello.IsChecked == true)
		{
			await EnrolHelloAsync();
		}
		await OpenBrowserAsync();
	}

	public static async Task<bool> EnrolHelloAsync()
	{
		if (!(await HelloGate.VerifyAsync("Use Windows Hello to unlock your Private Vault")))
		{
			return false;
		}
		try
		{
			VaultHost.EnrolHello();
			return true;
		}
		catch (Exception e)
		{
			CrashLog.Write("vault-hello", e);
			FileActions.Toast("Couldn't turn on Windows Hello for the vault", "\ue783");
			return false;
		}
	}

	private async Task ShowUnlockAsync()
	{
		GateTitle.Text = "Private Vault is locked";
		GateLead.Text = "Enter the PIN or password you use for your vault on any device.";
		UnlockPin.Password = "";
		UnlockError.Visibility = Visibility.Collapsed;
		VaultThrottleState vaultThrottleState = VaultHost.LoadThrottle();
		FailedNotice.Text = ((vaultThrottleState.FailuresSinceLastUnlock == 1) ? "1 failed unlock attempt since your last visit." : $"{vaultThrottleState.FailuresSinceLastUnlock} failed unlock attempts since your last visit.");
		FailedNotice.Visibility = ((vaultThrottleState.FailuresSinceLastUnlock <= 0) ? Visibility.Collapsed : Visibility.Visible);
		bool flag = VaultHost.HasHelloKey;
		if (flag)
		{
			flag = await HelloGate.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available;
		}
		bool flag2 = flag;
		HelloButton.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		ShowOnly(UnlockPanel);
		UpdateLockout();
		UnlockPin.Focus(FocusState.Programmatic);
	}

	private void UpdateLockout()
	{
		TimeSpan timeSpan = VaultThrottle.Remaining(VaultHost.LoadThrottle(), VaultHost.NowMs);
		bool flag = timeSpan > TimeSpan.Zero;
		UnlockButton.IsEnabled = !flag && !_busy;
		UnlockPin.IsEnabled = !flag;
		if (flag)
		{
			UnlockError.Text = "Too many wrong attempts. Try again in " + FormatWait(timeSpan) + ".";
			UnlockError.Visibility = Visibility.Visible;
			if ((object)_lockoutTimer == null)
			{
				_lockoutTimer = CreateLockoutTimer();
			}
			_lockoutTimer.Start();
		}
		else
		{
			_lockoutTimer?.Stop();
			if (UnlockError.Text.StartsWith("Too many", StringComparison.Ordinal))
			{
				UnlockError.Visibility = Visibility.Collapsed;
			}
		}
	}

	private DispatcherTimer CreateLockoutTimer()
	{
		DispatcherTimer dispatcherTimer = new DispatcherTimer();
		dispatcherTimer.Interval = TimeSpan.FromSeconds(1L);
		dispatcherTimer.Tick += (object? _, object _) =>
		{
			UpdateLockout();
		};
		return dispatcherTimer;
	}

	private static string FormatWait(TimeSpan t)
	{
		if (t.TotalMinutes >= 1.0)
		{
			return $"{(int)Math.Ceiling(t.TotalMinutes)} min";
		}
		return $"{(int)Math.Ceiling(t.TotalSeconds)} s";
	}

	private void OnUnlockKeyDown(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			e.Handled = true;
			OnUnlock(sender, e);
		}
	}

	private async void OnUnlock(object sender, RoutedEventArgs e)
	{
		if (_busy || UnlockPin.Password.Length == 0)
		{
			return;
		}
		VaultThrottleState state = VaultHost.LoadThrottle();
		if (VaultThrottle.Remaining(state, VaultHost.NowMs) > TimeSpan.Zero)
		{
			UpdateLockout();
			return;
		}
		_busy = true;
		UnlockButton.IsEnabled = false;
		UnlockError.Text = "Checking…";
		UnlockError.Visibility = Visibility.Visible;
		try
		{
			if (await Vault.UnlockWithPasswordAsync(UnlockPin.Password))
			{
				VaultThrottle.RegisterSuccess(state);
				VaultHost.SaveThrottle(state);
				UnlockPin.Password = "";
				UnlockError.Visibility = Visibility.Collapsed;
				await OpenBrowserAsync();
			}
			else
			{
				TimeSpan timeSpan = VaultThrottle.RegisterFailure(state, VaultHost.NowMs);
				VaultHost.SaveThrottle(state);
				UnlockPin.Password = "";
				int num = VaultThrottle.AttemptsBeforeDelay(state);
				TextBlock unlockError = UnlockError;
				string text;
				if (timeSpan > TimeSpan.Zero)
				{
					text = "Wrong PIN. Try again in " + FormatWait(timeSpan) + ".";
				}
				else
				{
					text = ((num == 1) ? "Wrong PIN. 1 attempt left before a short wait." : $"Wrong PIN. {num} attempts left before a short wait.");
				}
				unlockError.Text = text;
			}
		}
		catch (Exception ex)
		{
			CrashLog.Write("vault-unlock", ex);
			UnlockError.Text = ((ex is VaultException) ? ex.Message : ("Couldn't unlock: " + VaultTransfers.Friendly(ex)));
		}
		finally
		{
			_busy = false;
			if (!Vault.IsUnlocked)
			{
				UpdateLockout();
			}
		}
	}

	private async void OnHelloUnlock(object sender, RoutedEventArgs e)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			if (await HelloGate.VerifyAsync("Unlock your Private Vault"))
			{
				byte[] array = VaultHost.ReadHelloKey();
				if (array == null || !Vault.UnlockWithMasterKey(array))
				{
					VaultService.Zero(array);
					HelloButton.Visibility = Visibility.Collapsed;
					UnlockError.Text = "Windows Hello needs to be set up again. Unlock with your PIN, then turn it on in Settings.";
					UnlockError.Visibility = Visibility.Visible;
				}
				else
				{
					VaultThrottleState s = VaultHost.LoadThrottle();
					VaultThrottle.RegisterSuccess(s);
					VaultHost.SaveThrottle(s);
					await OpenBrowserAsync();
				}
			}
		}
		finally
		{
			_busy = false;
		}
	}

	private async void OnForgot(object sender, RoutedEventArgs e)
	{
		byte[] mk = await VaultDialogs.AskRecoveryKeyAsync(XamlRoot, Vault);
		if (mk == null)
		{
			return;
		}
		string text = await VaultDialogs.AskNewPinAsync(XamlRoot, "Choose a new PIN or password");
		if (text == null)
		{
			VaultService.Zero(mk);
			return;
		}
		try
		{
			await Vault.ResetPasswordAsync(mk, text);
			VaultHost.ForgetHello();
			VaultThrottleState s = VaultHost.LoadThrottle();
			VaultThrottle.RegisterSuccess(s);
			VaultHost.SaveThrottle(s);
			FileActions.Toast("New PIN saved. Use it on all your devices.", "\ue72e");
			await OpenBrowserAsync();
		}
		catch (Exception ex)
		{
			VaultService.Zero(mk);
			CrashLog.Write("vault-reset", ex);
			await Dialogs.AlertAsync(XamlRoot, "Couldn't save the new PIN", (ex is VaultException) ? ex.Message : VaultTransfers.Friendly(ex));
		}
	}

	private void OnLockClick(object sender, RoutedEventArgs e)
	{
		VaultHost.Lock();
	}

	
	
	}