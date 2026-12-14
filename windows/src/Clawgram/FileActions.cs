using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;
using Clawgram.Pages;
using Clawgram.ViewModels;
using WinRT.Interop;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace Clawgram;

public static class FileActions
{
	private static DateTimeOffset _lastPlanCheck;

	public static bool CanPreview(CloudFile f)
	{
		if (f.IsSplit)
		{
			return false;
		}
		FileKind fileKind = FileKinds.Of(f.FileName, f.MimeType);
		string extension = Path.GetExtension(f.FileName);
		bool flag = (uint)fileKind <= 2u;
		if (!flag && !extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
		{
			return FileKinds.TextExtensions.Contains(extension);
		}
		return true;
	}

	public static void Open(IReadOnlyList<CloudFile> siblings, CloudFile file)
	{
		if (CanPreview(file))
		{
			ShellPage current = ShellPage.Current;
			if ((object)current != null)
			{
				List<CloudFile> list = siblings.Where(CanPreview).ToList();
				int num = list.FindIndex((CloudFile f) => f.Metadata.Id == file.Metadata.Id);
				if (num < 0)
				{
					int num2 = 1;
					List<CloudFile> list2 = new List<CloudFile>(num2);
					CollectionsMarshal.SetCount(list2, num2);
					CollectionsMarshal.AsSpan(list2)[0] = file;
					list = list2;
					num = 0;
				}
				current.ShowPreview(list, num);
				return;
			}
		}
		OpenExternallyAsync(file, null);
	}

	public static async Task<string?> EnsureLocalCopyAsync(CloudFile file, Action<double>? progress = null)
	{
		string cached = await Transfers.DownloadAsync(file, null, progress);
		if (cached == null)
		{
			return null;
		}
		if (file.IsSplit)
		{
			return cached;
		}
		string text = Path.Combine(AppServices.OpenDirectory, file.MessageId.ToString(CultureInfo.InvariantCulture));
		Directory.CreateDirectory(text);
		string target = Path.Combine(text, SafeFileName(file.FileName));
		if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(cached).Length)
		{
			await Task.Run(() =>
			{
				File.Copy(cached, target, overwrite: true);
			});
		}
		return target;
	}

	public static async Task OpenExternallyAsync(CloudFile file, FileItem? item, bool chooseApp = false)
	{
		try
		{
			string text = await EnsureLocalCopyAsync(file, (double p) =>
			{
				if (item != null)
				{
					item.Fetch = p;
				}
			});
			if (text != null && !(await Launcher.LaunchFileAsync(await StorageFile.GetFileFromPathAsync(text), new LauncherOptions
			{
				DisplayApplicationPicker = chooseApp
			})))
			{
				Toast("No app on this PC can open “" + file.FileName + "”", "\ue783");
			}
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
		}
		finally
		{
			if (item != null)
			{
				item.Fetch = 0.0;
			}
		}
	}

	public static async Task ShowInExplorerAsync(CloudFile file)
	{
		string text = await EnsureLocalCopyAsync(file);
		if (text != null)
		{
			Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + text + "\"")
			{
				UseShellExecute = true
			});
		}
	}

	public static async Task DownloadAsync(IReadOnlyList<CloudFile> files)
	{
		if (files.Count != 0)
		{
			string folder = AppSettings.Current.EffectiveDownloadFolder;
			HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			Toast((files.Count == 1) ? "Downloading…" : $"Downloading {files.Count} files…", "\ue896");
			int num = (await Task.WhenAll(files.Select((CloudFile f) => Transfers.DownloadAsync(f, UniquePath(folder, SafeFileName(f.FileName), used))))).Count((string r) => r != null);
			if (num == files.Count)
			{
				Toast("Saved to " + ShortPath(folder));
				return;
			}
			Toast((num == 0) ? "Couldn't download. Check your connection and try again." : $"{num} of {files.Count} saved to {ShortPath(folder)}", "\ue783");
		}
	}

	public static async Task SaveAsAsync(CloudFile file)
	{
		FileSavePicker fileSavePicker = new FileSavePicker
		{
			SuggestedFileName = Path.GetFileNameWithoutExtension(file.FileName),
			SuggestedStartLocation = PickerLocationId.Downloads
		};
		string extension = Path.GetExtension(file.FileName);
		fileSavePicker.FileTypeChoices.Add((extension.Length > 0) ? (extension.TrimStart('.').ToUpperInvariant() + " file") : "File", new List<string>(1) { (extension.Length > 0) ? extension : "." });
		InitializePicker(fileSavePicker);
		StorageFile target = await fileSavePicker.PickSaveFileAsync();
		if ((object)target != null && await Transfers.DownloadAsync(file, target.Path) != null)
		{
			Toast("Saved to " + ShortPath(Path.GetDirectoryName(target.Path) ?? ""));
		}
	}

	public static async Task SaveManyToAsync(IReadOnlyList<CloudFile> files)
	{
		if (files.Count == 1)
		{
			await SaveAsAsync(files[0]);
			return;
		}
		FolderPicker folderPicker = new FolderPicker
		{
			SuggestedStartLocation = PickerLocationId.Downloads,
			FileTypeFilter = { "*" }
		};
		InitializePicker(folderPicker);
		StorageFolder folder = await folderPicker.PickSingleFolderAsync();
		if ((object)folder != null)
		{
			HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string[] source = await Task.WhenAll(files.Select((CloudFile f) => Transfers.DownloadAsync(f, UniquePath(folder.Path, SafeFileName(f.FileName), used))));
			Toast($"{source.Count((string r) => r != null)} of {files.Count} saved to {ShortPath(folder.Path)}");
		}
	}

	public static async Task<bool> CanWriteAsync(bool upload = false)
	{
		if (AppServices.IsPro)
		{
			return true;
		}
		if (DateTimeOffset.UtcNow - _lastPlanCheck > TimeSpan.FromSeconds(20L))
		{
			_lastPlanCheck = DateTimeOffset.UtcNow;
			try
			{
				await AppServices.EnsureAccountAsync();
				await AppServices.RefreshPlanAsync();
			}
			catch (Exception)
			{
			}
			if (AppServices.IsPro)
			{
				return true;
			}
		}
		XamlRoot xamlRoot = App.Current?.Window?.Xaml;
		if ((object)xamlRoot == null)
		{
			return false;
		}
		return await Dialogs.ShowReadOnlyAsync(xamlRoot, upload ? "Uploading needs Clawgram Pro" : "Changes need Clawgram Pro", upload ? "Clawgram for Windows is read-only on the free plan. You can open and download everything in your cloud, but uploading from this PC needs Clawgram Pro." : "Clawgram for Windows is read-only on the free plan. You can open and download everything in your cloud, but making changes from this PC needs Clawgram Pro.");
	}

	public static async Task<bool> SetStarredAsync(CloudFile file, bool starred)
	{
		if (!(await CanWriteAsync()))
		{
			return false;
		}
		try
		{
			await AppServices.Cloud.SetStarredAsync(file, starred);
			Toast(starred ? "Starred · syncs to your other devices" : "Removed from Starred", starred ? "\ue735" : "\ue734");
			return true;
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
			return false;
		}
	}

	public static async Task<bool> RenameAsync(XamlRoot root, CloudFile file)
	{
		if (!(await CanWriteAsync()))
		{
			return false;
		}
		string text = await Dialogs.PromptAsync(root, "Rename", "New name", file.FileName, "Rename", (string n) =>
		{
			string result = ((!n.Contains('/')) ? ((n.Trim().Length != 0) ? null : "Enter a name.") : "Names can't contain \"/\".");
			return result;
		});
		if (text == null || text == file.FileName)
		{
			return false;
		}
		try
		{
			await AppServices.Cloud.RenameFileAsync(file, text);
			Toast("Renamed");
			return true;
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
			return false;
		}
	}

	public static async Task<bool> MoveAsync(XamlRoot root, IReadOnlyList<CloudFile> files)
	{
		if (files.Count == 0)
		{
			return false;
		}
		if (!(await CanWriteAsync()))
		{
			return false;
		}
		try
		{
			List<string> current = files.Select((CloudFile f) => f.Parent).Distinct().ToList();
			List<string> folders = (await AppServices.Cloud.AllFolderPathsAsync()).Where((string p) => current.Count != 1 || !(p == current[0])).ToList();
			string title = ((files.Count == 1) ? ("Move “" + files[0].FileName + "”") : $"Move {files.Count} files");
			string destination = await Dialogs.ChooseFolderAsync(root, folders, title);
			if (destination == null)
			{
				return false;
			}
			Toast((files.Count == 1) ? "Moving…" : $"Moving {files.Count} files…", "\ue8de");
			await AppServices.Cloud.MoveFilesAsync(files, destination, AppServices.IsPro);
			Toast("Moved to " + ((destination == "/") ? "My Cloud" : destination.TrimStart('/')));
			return true;
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
			return false;
		}
	}

	public static async Task<bool> DeleteAsync(XamlRoot root, IReadOnlyList<CloudFile> files)
	{
		if (files.Count == 0)
		{
			return false;
		}
		if (!(await CanWriteAsync()))
		{
			return false;
		}
		if (AppSettings.Current.ConfirmBeforeDelete)
		{
			string title = ((files.Count == 1) ? ("Delete “" + files[0].FileName + "”?") : $"Delete {files.Count} files?");
			string message = ((files.Count == 1) ? "It will be deleted from your Telegram cloud on every device. This can't be undone." : "They will be deleted from your Telegram cloud on every device. This can't be undone.");
			if (!(await Dialogs.ConfirmAsync(root, title, message, "Delete", destructive: true)))
			{
				return false;
			}
		}
		try
		{
			await AppServices.Cloud.DeleteFilesAsync(files);
			Toast((files.Count == 1) ? "Deleted" : $"{files.Count} files deleted", "\ue74d");
			return true;
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
			return false;
		}
	}

	public static void CopyName(CloudFile file)
	{
		DataPackage dataPackage = new DataPackage();
		dataPackage.SetText(file.FileName);
		Clipboard.SetContent(dataPackage);
		Toast("Name copied");
	}

	/// <summary>Public t.me link for the message storing this file, or null if it has none.</summary>
	public static string? DirectLink(CloudFile file)
	{
		return MessageLink.For(file.ChatId, file.MessageId);
	}

	public static void CopyDirectLink(CloudFile file)
	{
		string? link = DirectLink(file);
		if (link == null)
		{
			Toast("This file has no shareable link", "\ue783");
			return;
		}
		DataPackage dataPackage = new DataPackage();
		dataPackage.SetText(link);
		Clipboard.SetContent(dataPackage);
		Toast("Link copied - only this chat's members can open it");
	}

	[ComImport]
	[Guid("a5a8f257-9cd8-4e81-aad5-23b3177c247a")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDataTransferManagerInterop
	{
		IntPtr GetForWindow([In] ref Guid riid, [In] IntPtr hwnd);

		void ShowShareUIForWindow([In] IntPtr hwnd);
	}

	private static DataTransferManager? _shareManager;
	private static IReadOnlyList<IStorageItem>? _shareItems;
	private static string _shareTitle = "Clawgram";
	private static string? _shareLink;

	/// <summary>Hands the file to the Windows share sheet (WhatsApp, Telegram, mail, ...).</summary>
	public static async Task ShareAsync(CloudFile file, FileItem? item = null)
	{
		await ShareAsync(new List<CloudFile> { file }, item);
	}

	public static async Task ShareAsync(IReadOnlyList<CloudFile> files, FileItem? item = null)
	{
		if (files.Count == 0)
		{
			return;
		}
		try
		{
			List<IStorageItem> items = new List<IStorageItem>();
			foreach (CloudFile file in files)
			{
				string? path = await EnsureLocalCopyAsync(file, (double p) =>
				{
					if (files.Count == 1 && item != null)
					{
						item.Fetch = p;
					}
				});
				if (path != null)
				{
					items.Add(await StorageFile.GetFileFromPathAsync(path));
				}
			}
			if (items.Count == 0)
			{
				Toast("Couldn't prepare the file for sharing", "\ue783");
				return;
			}
			_shareItems = items;
			_shareTitle = (files.Count == 1) ? files[0].FileName : $"{files.Count} files from Clawgram";
			_shareLink = (files.Count == 1) ? MessageLink.For(files[0].ChatId, files[0].MessageId) : null;
			nint hwnd = WindowNative.GetWindowHandle(App.Current.Window);
			Guid iid = typeof(DataTransferManager).GUID;
			IDataTransferManagerInterop interop = DataTransferManager.As<IDataTransferManagerInterop>();
			IntPtr abi = interop.GetForWindow(ref iid, hwnd);
			DataTransferManager manager = DataTransferManager.FromAbi(abi);
			manager.DataRequested -= OnShareDataRequested;
			manager.DataRequested += OnShareDataRequested;
			_shareManager = manager;
			interop.ShowShareUIForWindow(hwnd);
		}
		catch (Exception e)
		{
			Toast(Transfers.Friendly(e), "\ue783");
		}
		finally
		{
			if (item != null)
			{
				item.Fetch = 0.0;
			}
		}
	}

	private static void OnShareDataRequested(DataTransferManager sender, DataRequestedEventArgs e)
	{
		if (_shareManager == null || _shareItems == null || _shareItems.Count == 0)
		{
			e.Request.FailWithDisplayText("Nothing to share");
			return;
		}
		DataPackage dataPackage = e.Request.Data;
		dataPackage.Properties.Title = _shareTitle;
		if (_shareLink != null)
		{
			dataPackage.SetWebLink(new Uri(_shareLink));
		}
		dataPackage.SetStorageItems(_shareItems);
	}

	public static async Task ShowPropertiesAsync(XamlRoot root, CloudFile file)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 18.0,
			RowSpacing = 10.0,
			MinWidth = 380.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		List<(string, string)> list = new List<(string, string)>();
		list.Add(("Name", file.FileName));
		list.Add(("Folder", (file.Parent == "/") ? "My Cloud" : file.Parent.TrimStart('/')));
		list.Add(("Size", $"{TelegramCloud.FormatBytes(file.SizeBytes)} ({file.SizeBytes:N0} bytes)"));
		string text = FileKinds.Label(FileKinds.Of(file.FileName, file.MimeType));
		string mimeType = file.MimeType;
		list.Add(("Type", text + ((mimeType != null) ? (" · " + mimeType) : "")));
		list.Add(("Uploaded", file.Date.LocalDateTime.ToString("d MMMM yyyy, HH:mm")));
		list.Add(("Starred", file.IsStarred ? "Yes" : "No"));
		list.Add(("Stored in", (file.Parent == "/") ? "Saved Messages" : "Telegram folder group"));
		list.Add(("On this PC", (file.LocalPath != null) ? "Downloaded" : "Cloud only"));
		list.AddRange((!file.IsSplit) ? Array.Empty<(string, string)>() : new (string, string)[1] { ("Stored as", $"{file.ExpectedParts} parts (above Telegram's per-file limit)" + (file.IsComplete ? "" : $" · part {SplitFiles.FirstMissingPart(file)} missing")) });
		(string, string)[] array = list.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			TextBlock textBlock = new TextBlock
			{
				Text = array[i].Item1,
				Foreground = Brushes.Resource("ClawgramMutedBrush")
			};
			TextBlock textBlock2 = new TextBlock
			{
				Text = array[i].Item2,
				TextWrapping = TextWrapping.Wrap,
				IsTextSelectionEnabled = true
			};
			Grid.SetRow(textBlock, i);
			Grid.SetRow(textBlock2, i);
			Grid.SetColumn(textBlock2, 1);
			grid.Children.Add(textBlock);
			grid.Children.Add(textBlock2);
		}
		await Dialogs.ContentAsync(root, "Properties", grid);
	}

	public static void Toast(string message, string glyph = "\ue73e")
	{
		ShellPage.Current?.ShowToast(message, glyph);
	}

	public static string SafeFileName(string name)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			name = name.Replace(oldChar, '_');
		}
		if (name.Length != 0)
		{
			return name;
		}
		return "file";
	}

	public static string UniquePath(string dir, string name, HashSet<string> used)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		string extension = Path.GetExtension(name);
		string text = Path.Combine(dir, name);
		int num = 2;
		while (File.Exists(text) || !used.Add(text))
		{
			text = Path.Combine(dir, $"{fileNameWithoutExtension} ({num}){extension}");
			num++;
		}
		return text;
	}

	private static string ShortPath(string path)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (!path.StartsWith(folderPath, StringComparison.OrdinalIgnoreCase))
		{
			return path;
		}
		return path.Substring(folderPath.Length + 1);
	}

	public static void InitializePicker(object picker)
	{
		nint windowHandle = WindowNative.GetWindowHandle(App.Current.Window);
		InitializeWithWindow.Initialize(picker, windowHandle);
	}

	public static async Task PickAndUploadAsync(string cloudFolder)
	{
		if (!(await CanWriteAsync(upload: true)))
		{
			return;
		}
		FileOpenPicker fileOpenPicker = new FileOpenPicker
		{
			SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
			FileTypeFilter = { "*" }
		};
		InitializePicker(fileOpenPicker);
		IReadOnlyList<StorageFile> readOnlyList = await fileOpenPicker.PickMultipleFilesAsync();
		if (readOnlyList != null && readOnlyList.Count != 0)
		{
			ShellPage.Current?.ShowTransfers();
			await Transfers.UploadAsync(readOnlyList.Select((StorageFile f) => (Path: f.Path, cloudFolder: cloudFolder)).ToList());
		}
	}

	public static async Task PickFolderAndUploadAsync(string cloudFolder)
	{
		if (!(await CanWriteAsync(upload: true)))
		{
			return;
		}
		FolderPicker folderPicker = new FolderPicker
		{
			SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
			FileTypeFilter = { "*" }
		};
		InitializePicker(folderPicker);
		StorageFolder folder = await folderPicker.PickSingleFolderAsync();
		if ((object)folder != null)
		{
			List<(string, string)> files = new List<(string, string)>();
			await Task.Run(() =>
			{
				Collect(folder.Path, PathUtil.Combine(cloudFolder, folder.Name), files);
			});
			if (files.Count == 0)
			{
				Toast("That folder is empty", "\ue783");
				return;
			}
			ShellPage.Current?.ShowTransfers();
			await Transfers.UploadAsync(files);
		}
	}

	public static void Collect(string dir, string cloudPath, List<(string, string)> into)
	{
		try
		{
			foreach (string item in Directory.EnumerateFiles(dir))
			{
				if (!FolderSyncEngine.ShouldSkip(new FileInfo(item)))
				{
					into.Add((item, cloudPath));
				}
			}
			foreach (string item2 in Directory.EnumerateDirectories(dir))
			{
				if ((new DirectoryInfo(item2).Attributes & (System.IO.FileAttributes.Hidden | System.IO.FileAttributes.System)) == 0)
				{
					Collect(item2, PathUtil.Combine(cloudPath, Path.GetFileName(item2)), into);
				}
			}
		}
		catch (UnauthorizedAccessException)
		{
		}
		catch (IOException)
		{
		}
	}
}
