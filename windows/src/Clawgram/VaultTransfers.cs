using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Clawgram.Core.Cloud;
using Clawgram.Core.Vault;
using Clawgram.Pages;
using Clawgram.ViewModels;

namespace Clawgram;

public static class VaultTransfers
{
	private sealed class SyncProgress(Action<VaultProgress> report) : IProgress<VaultProgress>
	{
		public void Report(VaultProgress value)
		{
			report(value);
		}
	}

	private const string RowName = "Private Vault file";

	private static DispatcherQueue Ui => App.Current.Window.DispatcherQueue;

	private static void OnUi(Action a)
	{
		DispatcherQueue ui = Ui;
		if (ui.HasThreadAccess)
		{
			a();
			return;
		}
		ui.TryEnqueue(() =>
		{
			a();
		});
	}

	public static string Friendly(Exception e)
	{
		if (!(e is IOException))
		{
			if (e is UnauthorizedAccessException)
			{
				return "Windows denied access to that file.";
			}
			return Transfers.Friendly(e);
		}
		return "Couldn't read or write the file on this PC. Check free space and try again.";
	}

	private static IProgress<VaultProgress> ProgressFor(TransferItem row)
	{
		return new SyncProgress((VaultProgress p) =>
		{
			OnUi(() =>
			{
				row.Progress = p.Fraction;
				row.Status = p.Phase + " · " + p.Fraction.ToString("P0");
			});
		});
	}

	public static async Task<int> AddLocalFilesAsync(IReadOnlyList<string> paths, string folder, bool deleteOriginals)
	{
		int stored = 0;
		int recycled = 0;
		List<string> problems = new List<string>();
		ShellPage.Current?.ShowTransfers();
		foreach (string path in paths)
		{
			TransferItem row = new TransferItem("Private Vault file", upload: true);
			Transfers.Track(row);
			try
			{
				VaultAddResult vaultAddResult = await VaultHost.Service.AddFileAsync(path, folder, ProgressFor(row), row.Cancel.Token);
				stored++;
				string text = "Encrypted in your vault";
				if (deleteOriginals && vaultAddResult.SizeConfirmed && Transfers.TryRecycle(path, vaultAddResult.File.Size, vaultAddResult.File.Meta.Modified))
				{
					recycled++;
					text += " · original moved to Recycle Bin";
				}
				Transfers.Finished(row, text);
			}
			catch (OperationCanceledException)
			{
				Transfers.Finished(row, "Cancelled");
			}
			catch (Exception e)
			{
				CrashLog.Write("vault-add", e);
				string text2 = Friendly(e);
				problems.Add(text2);
				Transfers.Finished(row, text2, failed: true);
			}
		}
		if (stored > 0)
		{
			FileActions.Toast(((stored == 1) ? "1 file added to your vault" : $"{stored} files added to your vault") + ((recycled > 0) ? $" · {recycled} original{((recycled == 1) ? "" : "s")} in Recycle Bin" : ""), "\ue72e");
		}
		if (problems.Count > 0)
		{
			XamlRoot xamlRoot = App.Current?.Window?.Content?.XamlRoot;
			if ((object)xamlRoot != null)
			{
				await Dialogs.AlertAsync(xamlRoot, (problems.Count == 1) ? "A file wasn't added" : $"{problems.Count} files weren't added", problems.Distinct().First());
			}
		}
		return stored;
	}

	public static async Task MoveCloudFilesAsync(XamlRoot root, IReadOnlyList<CloudFile> files)
	{
		if (files.Count == 0)
		{
			return;
		}
		if (!VaultHost.IsUnlocked)
		{
			if (await Dialogs.ConfirmAsync(root, "Unlock your Private Vault", "Open the vault and unlock it, then choose Move to Private Vault again.", "Open vault"))
			{
				ShellPage.Current?.Navigate("vault");
			}
			return;
		}
		if (files.Any((CloudFile f) => f.IsSplit))
		{
			await Dialogs.AlertAsync(root, "Can't move split files", "Files that were split into parts can't go into the vault yet. Download them and add them with Add files if they fit the size limit.");
			return;
		}
		foreach (CloudFile file2 in files)
		{
			string text = await VaultHost.Service.CheckSizeAsync(file2.SizeBytes);
			if (text != null)
			{
				await Dialogs.AlertAsync(root, "Too big for the vault", text);
				return;
			}
		}
		ShellPage.Current?.ShowTransfers();
		List<CloudFile> moved = new List<CloudFile>();
		foreach (CloudFile file in files)
		{
			TransferItem row = new TransferItem("Private Vault file", upload: true);
			Transfers.Track(row);
			try
			{
				OnUi(() =>
				{
					row.Status = "Downloading";
				});
				string localPath = await AppServices.Cloud.DownloadAsync(file, new Progress<TransferProgress>((TransferProgress p) =>
				{
					OnUi(() =>
					{
						row.Progress = 0.4 * p.Fraction;
						row.Status = "Downloading · " + p.Fraction.ToString("P0");
					});
				}), row.Cancel.Token);
				IProgress<VaultProgress> prog = ProgressFor(row);
				SyncProgress progress = new SyncProgress((VaultProgress p) =>
				{
					prog.Report(p with
					{
						Fraction = 0.4 + 0.6 * p.Fraction
					});
				});
				await VaultHost.Service.AddFileAsync(localPath, "/", progress, row.Cancel.Token, file.FileName);
				moved.Add(file);
				Transfers.Finished(row, "Encrypted in your vault");
			}
			catch (OperationCanceledException)
			{
				Transfers.Finished(row, "Cancelled");
			}
			catch (Exception e)
			{
				CrashLog.Write("vault-move", e);
				Transfers.Finished(row, Friendly(e), failed: true);
			}
		}
		if (moved.Count == 0)
		{
			return;
		}
		FileActions.Toast((moved.Count == 1) ? "1 file is now in your vault" : $"{moved.Count} files are now in your vault", "\ue72e");
		string text2 = ((moved.Count == 1) ? "the cloud copy" : $"the {moved.Count} cloud copies");
		if (!(await Dialogs.ConfirmAsync(root, "Delete from My Cloud?", "The encrypted copy is safely in your vault. Delete " + text2 + " so the file only exists in the vault?", "Delete", destructive: true)))
		{
			return;
		}
		try
		{
			await AppServices.Cloud.DeleteFilesAsync(moved);
			FileActions.Toast("Cloud copy deleted", "\ue74d");
		}
		catch (Exception e2)
		{
			FileActions.Toast(Friendly(e2), "\ue783");
		}
	}

	public static async Task<List<(VaultFile File, string Path)>> ExportAsync(IReadOnlyList<VaultFile> files, string folder, Func<VaultFile, string>? targetFor = null)
	{
		List<(VaultFile, string)> done = new List<(VaultFile, string)>();
		HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ShellPage.Current?.ShowTransfers();
		foreach (VaultFile f in files)
		{
			TransferItem row = new TransferItem("Private Vault file", upload: false);
			Transfers.Track(row);
			string target = targetFor?.Invoke(f) ?? FileActions.UniquePath(folder, VaultService.SafeFileName(f.Name), used);
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				await VaultHost.Service.DecryptToAsync(f, target, ProgressFor(row), row.Cancel.Token);
				if (new FileInfo(target).Length != f.Size)
				{
					throw new VaultException("The exported file has the wrong size.");
				}
				try
				{
					File.SetLastWriteTimeUtc(target, DateTimeOffset.FromUnixTimeMilliseconds(f.Meta.Modified).UtcDateTime);
				}
				catch (Exception)
				{
				}
				done.Add((f, target));
				Transfers.Finished(row, "Exported");
			}
			catch (OperationCanceledException)
			{
				Transfers.Finished(row, "Cancelled");
			}
			catch (Exception e)
			{
				CrashLog.Write("vault-export", e);
				Transfers.Finished(row, Friendly(e), failed: true);
			}
		}
		return done;
	}
}
