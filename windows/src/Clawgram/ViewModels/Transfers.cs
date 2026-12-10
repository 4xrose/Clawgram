using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.VisualBasic.FileIO;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;
using Clawgram.Core.Td;
using Clawgram.Core.Vault;

namespace Clawgram.ViewModels;

public static class Transfers
{
	private static readonly AsyncGate UploadSlots = new AsyncGate(() => AppSettings.Current.ParallelUploads);

	public static ObservableCollection<TransferItem> Items { get; } = new ObservableCollection<TransferItem>();

	private static DispatcherQueue Ui => DispatcherQueue.GetForCurrentThread() ?? App.Current.Window.DispatcherQueue;

	public static int ActiveCount => Enumerable.Count(Items, (TransferItem t) => t.IsActive);

	public static int FailedCount => Enumerable.Count(Items, (TransferItem t) => !t.IsActive && t.Failed);

	public static event Action? Changed;

	public static event Action<int, int, int, IReadOnlyCollection<string>>? BatchFinished;

	public static (string Title, string Detail, double Progress) Summary()
	{
		List<TransferItem> list = Items.Where((TransferItem t) => t.IsActive).ToList();
		if (list.Count == 0)
		{
			return (Title: "", Detail: "", Progress: 0.0);
		}
		int num = Enumerable.Count(list, (TransferItem t) => t.IsUpload);
		int num2 = list.Count - num;
		object item;
		if (num > 0 && num2 > 0)
		{
			item = $"{num} uploading · {num2} downloading";
		}
		else if (num <= 0)
		{
			item = ((num2 == 1) ? "Downloading 1 file" : $"Downloading {num2} files");
		}
		else
		{
			item = ((num == 1) ? "Uploading 1 file" : $"Uploading {num} files");
		}
		double num3 = list.Average((TransferItem t) => t.Progress);
		TransferItem transferItem = list.OrderByDescending((TransferItem t) => t.Progress).First();
		return (Title: (string)item, Detail: $"{num3:P0} · {transferItem.Name}", Progress: num3);
	}

	public static void Track(TransferItem item)
	{
		Items.Insert(0, item);
		Changed?.Invoke();
	}

	public static void Finished(TransferItem item, string status, bool failed = false)
	{
		item.Status = status;
		item.Failed = failed;
		if (!failed && status != "Cancelled")
		{
			item.Progress = 1.0;
		}
		item.IsActive = false;
		Changed?.Invoke();
	}

	public static void ClearFinished()
	{
		foreach (TransferItem item in Items.Where((TransferItem t) => !t.IsActive).ToList())
		{
			Items.Remove(item);
		}
		Changed?.Invoke();
	}

	public static void CancelAll()
	{
		foreach (TransferItem item in Items.Where((TransferItem t) => t.IsActive))
		{
			item.Cancel.Cancel();
		}
	}

	public static async Task RetryFailedAsync()
	{
		if (!(await FileActions.CanWriteAsync(upload: true)))
		{
			return;
		}
		List<TransferItem> failed = Items.Where((TransferItem t) => !t.IsActive && t.Failed && t.IsUpload && t.LocalPath != null).ToList();
		if (failed.Count == 0)
		{
			return;
		}
		DispatcherQueue ui = Ui;
		foreach (TransferItem item in failed)
		{
			item.ResetForRetry();
		}
		Changed?.Invoke();
		UploadOutcome?[] results = await Task.WhenAll(failed.Select((TransferItem t) => UploadOneAsync(t.LocalPath, t.Folder, t, ui)));
		Finish(ui, results, failed.Select((TransferItem t) => t.Folder).ToList());
	}

	public static async Task RetryAsync(TransferItem item)
	{
		if (item.LocalPath != null && item.Folder != null && await FileActions.CanWriteAsync(upload: true))
		{
			DispatcherQueue ui = Ui;
			item.ResetForRetry();
			Changed?.Invoke();
			UploadOutcome? uploadOutcome = await UploadOneAsync(item.LocalPath, item.Folder, item, ui).ConfigureAwait(continueOnCapturedContext: false);
			Finish(ui, new UploadOutcome?[1] { uploadOutcome }, new _003C_003Ez__ReadOnlySingleElementList<string>(item.Folder));
		}
	}

	public static async Task<(int Uploaded, int Skipped, int Failed)> UploadAsync(IReadOnlyList<(string Path, string Folder)> files)
	{
		if (!(await FileActions.CanWriteAsync(upload: true)))
		{
			return (Uploaded: 0, Skipped: 0, Failed: 0);
		}
		DispatcherQueue ui = Ui;
		List<TransferItem> items = files.Select(((string Path, string Folder) f) => new TransferItem(Path.GetFileName(f.Path), upload: true, f.Folder, f.Path)).ToList();
		foreach (TransferItem item in items)
		{
			Items.Insert(0, item);
		}
		Changed?.Invoke();
		UploadOutcome?[] results = await Task.WhenAll(files.Select(((string Path, string Folder) f, int n) => UploadOneAsync(f.Path, f.Folder, items[n], ui)));
		return Finish(ui, results, files.Select(((string Path, string Folder) f) => f.Folder).ToList());
	}

	public static async Task<IReadOnlyList<bool>> UploadForSyncAsync(IReadOnlyList<(string Path, string Folder)> files, CancellationToken ct)
	{
		DispatcherQueue ui = App.Current.Window.DispatcherQueue;
		List<TransferItem> items = new List<TransferItem>();
		TaskCompletionSource added = new TaskCompletionSource();
		ui.TryEnqueue(() =>
		{
			foreach (var file in files)
			{
				TransferItem item = new TransferItem(Path.GetFileName(file.Path), upload: true, file.Folder, file.Path)
				{
					Status = "Auto sync · waiting"
				};
				items.Add(item);
				Items.Insert(0, item);
			}
			Changed?.Invoke();
			added.SetResult();
		});
		await added.Task;
		using (ct.Register(() =>
		{
			foreach (TransferItem item2 in items)
			{
				item2.Cancel.Cancel();
			}
		}))
		{
			UploadOutcome?[] array = await Task.WhenAll(files.Select(((string Path, string Folder) f, int n) => UploadOneAsync(f.Path, f.Folder, items[n], ui)));
			Finish(ui, array, files.Select(((string Path, string Folder) f) => f.Folder).ToList());
			return array.Select((UploadOutcome? r) => r.HasValue).ToList();
		}
	}

	private static (int, int, int) Finish(DispatcherQueue ui, UploadOutcome?[] results, IReadOnlyCollection<string> folders)
	{
		int uploaded = results.Count((UploadOutcome? r) => r == UploadOutcome.Uploaded);
		int skipped = results.Count((UploadOutcome? r) => r == UploadOutcome.SkippedDuplicate);
		int failed = results.Count((UploadOutcome? r) => !r.HasValue);
		ui.TryEnqueue(() =>
		{
			Changed?.Invoke();
			BatchFinished?.Invoke(uploaded, skipped, failed, folders.Distinct().ToList());
		});
		return (uploaded, skipped, failed);
	}

	private static bool TryFreeUpSpace(string path, UploadResult result, long sizeBefore, DateTime mtimeBefore)
	{
		try
		{
			string fullPath = Path.GetFullPath(path);
			if (fullPath.StartsWith(Path.GetFullPath(AppServices.DataDirectory).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			FileInfo fileInfo = new FileInfo(fullPath);
			if (!FreeUpSpacePolicy.ShouldRecycle(AppSettings.Current.FreeUpSpaceAfterUpload, AppServices.IsPro, verified: true, sizeBefore, mtimeBefore, result.StoredBytes, fileInfo.Exists ? new long?(fileInfo.Length) : ((long?)null), fileInfo.Exists ? new DateTime?(fileInfo.LastWriteTimeUtc) : ((DateTime?)null)))
			{
				return false;
			}
			FileSystem.DeleteFile(fullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
			return !File.Exists(fullPath);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool TryRecycle(string path, long encryptedPlainSize, long modifiedMs)
	{
		try
		{
			string fullPath = Path.GetFullPath(path);
			if (fullPath.StartsWith(Path.GetFullPath(AppServices.DataDirectory).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			FileInfo fileInfo = new FileInfo(fullPath);
			if (!fileInfo.Exists || fileInfo.Length != encryptedPlainSize)
			{
				return false;
			}
			if (Math.Abs(new DateTimeOffset(fileInfo.LastWriteTimeUtc).ToUnixTimeMilliseconds() - modifiedMs) > 2)
			{
				return false;
			}
			FileSystem.DeleteFile(fullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
			return !File.Exists(fullPath);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static async Task<UploadOutcome?> UploadOneAsync(string path, string folder, TransferItem item, DispatcherQueue ui)
	{
		CancellationToken ct = item.Cancel.Token;
		try
		{
			await UploadSlots.WaitAsync(ct);
			try
			{
				ui.TryEnqueue(() =>
				{
					item.Status = "Preparing";
				});
				Progress<TransferProgress> progress = new Progress<TransferProgress>((TransferProgress p) =>
				{
					OnUi(ui, () =>
					{
						item.Progress = p.Fraction;
						item.Status = TelegramCloud.FormatBytes(p.Transferred) + " of " + TelegramCloud.FormatBytes(p.Total);
					});
				});
				FileInfo before = new FileInfo(path);
				long sizeBefore = (before.Exists ? before.Length : (-1));
				DateTime mtimeBefore = (before.Exists ? before.LastWriteTimeUtc : default(DateTime));
				UploadResult result = await AppServices.Cloud.UploadAsync(path, folder, AppServices.IsPro, progress, null, ct);
				if (result.Outcome == UploadOutcome.Uploaded)
				{
					AppServices.ReportUsage(1, Math.Max(0L, sizeBefore), 0L);
				}
				if (sizeBefore >= 0)
				{
					AppServices.Uploaded?.Record(before.FullName, sizeBefore, mtimeBefore, PathUtil.ParentOf(result.VirtualPath), PathUtil.NameOf(result.VirtualPath), result.CloudId);
				}
				bool recycled = TryFreeUpSpace(path, result, sizeBefore, mtimeBefore);
				ui.TryEnqueue(() =>
				{
					item.Progress = 1.0;
					item.Skipped = result.Outcome == UploadOutcome.SkippedDuplicate;
					item.Status = (item.Skipped ? "Skipped · already in this folder" : ("Uploaded · " + item.FolderText)) + (recycled ? " · moved to Recycle Bin" : "");
					item.IsActive = false;
					Changed?.Invoke();
				});
				return result.Outcome;
			}
			finally
			{
				UploadSlots.Release();
			}
		}
		catch (OperationCanceledException)
		{
			ui.TryEnqueue(() =>
			{
				item.Status = "Cancelled";
				item.IsActive = false;
				Changed?.Invoke();
			});
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Exception e = ex3;
			ui.TryEnqueue(() =>
			{
				item.Status = Friendly(e);
				item.Failed = true;
				item.IsActive = false;
				Changed?.Invoke();
			});
		}
		return null;
	}

	public static async Task<string?> DownloadAsync(CloudFile file, string? saveTo = null, Action<double>? onProgress = null)
	{
		DispatcherQueue ui = Ui;
		TransferItem item = new TransferItem(file.FileName, upload: false);
		Items.Insert(0, item);
		Changed?.Invoke();
		Progress<TransferProgress> progress = new Progress<TransferProgress>((TransferProgress p) =>
		{
			OnUi(ui, () =>
			{
				item.Progress = p.Fraction;
				item.Status = TelegramCloud.FormatBytes(p.Transferred) + " of " + TelegramCloud.FormatBytes(p.Total);
				onProgress?.Invoke(p.Fraction);
			});
		});
		try
		{
			string localPath = file.LocalPath;
			bool alreadyLocal = localPath != null && localPath.Length > 0 && File.Exists(localPath);
			string result;
			if (saveTo == null)
			{
				result = await AppServices.Cloud.DownloadAsync(file, progress, item.Cancel.Token);
			}
			else
			{
				await AppServices.Cloud.SaveAsAsync(file, saveTo, progress, item.Cancel.Token);
				result = saveTo;
			}
			if (!alreadyLocal)
			{
				AppServices.ReportUsage(0, 0L, file.SizeBytes);
			}
			string status = ((saveTo == null) ? "Ready" : ("Saved to " + Path.GetDirectoryName(saveTo)));
			OnUi(ui, () =>
			{
				item.Progress = 1.0;
				item.Status = status;
			});
			return result;
		}
		catch (OperationCanceledException)
		{
			OnUi(ui, () =>
			{
				item.Status = "Cancelled";
			});
			return null;
		}
		catch (Exception e)
		{
			string msg = Friendly(e);
			OnUi(ui, () =>
			{
				item.Status = msg;
				item.Failed = true;
			});
			return null;
		}
		finally
		{
			OnUi(ui, () =>
			{
				onProgress?.Invoke(1.0);
				item.IsActive = false;
				Changed?.Invoke();
			});
		}
	}

	private static void OnUi(DispatcherQueue ui, Action action)
	{
		if (ui.HasThreadAccess)
		{
			action();
			return;
		}
		ui.TryEnqueue(() =>
		{
			action();
		});
	}

	public static string Friendly(Exception e)
	{
		if (!(e is TdException ex))
		{
			if (!(e is CloudException ex2))
			{
				if (!(e is VaultException ex3))
				{
					if (!(e is TimeoutException))
					{
						if (!(e is IOException ex4))
						{
							if (!(e is UnauthorizedAccessException))
							{
								if (e is InvalidOperationException ex5)
								{
									return ex5.Message;
								}
								return "Something went wrong. Try again.";
							}
							return "Windows denied access to that file.";
						}
						return ex4.Message;
					}
					return "Telegram is taking too long to answer. Check your connection and try again.";
				}
				return ex3.Message;
			}
			return ex2.Message;
		}
		return ex.Friendly;
	}
}
