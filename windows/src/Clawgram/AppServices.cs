using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;
using Clawgram.Core.Td;
using Clawgram.ViewModels;
using Windows.ApplicationModel;
using Windows.Security.ExchangeActiveSyncProvisioning;
using Windows.Storage;

namespace Clawgram;

public static class AppServices
{
	private sealed class CloudSyncBack : ISyncBackSource
	{
		public async Task<IReadOnlyList<CloudItem>> ListAsync(string cloudFolder, bool includeSubfolders, CancellationToken ct)
		{
			string folder = PathUtil.Normalize(cloudFolder);
			return (from f in (from f in await Cloud.ListEverythingAsync(force: true).WaitAsync(ct)
					where f.IsComplete
					where f.Parent.Equals(folder, StringComparison.OrdinalIgnoreCase) || (includeSubfolders && PathUtil.IsUnder(f.Parent, folder))
					select f).DistinctBy((CloudFile f) => f.Metadata.Id)
				select new CloudItem(f.Metadata.Id, f.Parent, PathUtil.NameOf(f.VirtualPath), f.SizeBytes, f.Date, f)).ToList();
		}

		public Task DownloadToAsync(CloudItem item, string tempPath, CancellationToken ct)
		{
			return Cloud.SaveAsAsync((CloudFile)item.Source, tempPath, null, ct);
		}

		public bool IsOwnUpload(CloudItem item)
		{
			return Uploaded?.IsOwnUpload(item) ?? false;
		}

		public void Downloaded(CloudItem item, string localPath)
		{
			ReportUsage(0, 0L, item.Size);
			try
			{
				FileInfo fileInfo = new FileInfo(localPath);
				Uploaded?.Record(fileInfo.FullName, fileInfo.Length, fileInfo.LastWriteTimeUtc, item.Folder, item.Name, item.Id);
			}
			catch (IOException)
			{
			}
		}
	}

	private static bool _shuttingDown;

	private static Task? _accountTask;

	private static int _pendingFiles;

	private static long _pendingBytes;

	private static long _pendingDown;

	private static Timer? _usageTimer;

	public static string DataDirectory { get; } = ResolveDataDirectory();

	public static TelegramSession Session { get; private set; } = null;

	public static TelegramCloud Cloud { get; private set; } = null;

	public static Entitlement Plan { get; private set; } = Entitlement.Everyone;

	public static bool IsPro => Plan.IsActive;

	public static long AccountId { get; private set; }

	public static string AccountName { get; private set; } = "";

	public static string? AccountUsername { get; private set; }

	public static string? AccountPhone { get; private set; }

	public static string? AccountPhotoPath { get; private set; }

	public static FolderSyncEngine? Sync { get; private set; }

	public static UploadedIndex? Uploaded { get; } = OpenUploadedIndex();

	public static bool HasCredentials => TelegramSecrets.ApiHash.Length == 32;

	public static string AppVersion
	{
		get
		{
			try
			{
				PackageVersion version = Package.Current.Id.Version;
				return $"{version.Major}.{version.Minor}.{version.Build}";
			}
			catch
			{
				return typeof(AppServices).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
			}
		}
	}

	public static string FirstName => AccountName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "there";

	public static string Initials
	{
		get
		{
			string[] array = AccountName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			return array.Length switch
			{
				0 => "T", 
				1 => array[0].Substring(0, 1).ToUpperInvariant(), 
				_ => (array[0].Substring(0, 1) + array[^1].Substring(0, 1)).ToUpperInvariant(), 
			};
		}
	}

	public static string OpenDirectory
	{
		get
		{
			string text = Path.Combine(DataDirectory, "open");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	public static event Action? AccountChanged;

	public static event Action? SessionReplaced;

	public static event Action? PlanChanged;

	private static UploadedIndex? OpenUploadedIndex()
	{
		try
		{
			return new UploadedIndex(Path.Combine(DataDirectory, "uploaded.json"));
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static void StartSession()
	{
		string databaseDirectory = Path.Combine(DataDirectory, "tdlib");
		string filesDirectory = Path.Combine(DataDirectory, "tdlib", "files");
		string databaseEncryptionKeyBase = DatabaseKey();
		string deviceModel = DeviceModel();
		string systemVersion = $"Windows {Environment.OSVersion.Version}";
		string appVersion = AppVersion;
		string twoLetterISOLanguageName = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
		TelegramSession session = new TelegramSession(new SessionConfig(TelegramSecrets.ApiId, TelegramSecrets.ApiHash, databaseDirectory, filesDirectory, databaseEncryptionKeyBase, deviceModel, systemVersion, appVersion, (twoLetterISOLanguageName != null && twoLetterISOLanguageName.Length == 2) ? twoLetterISOLanguageName : "en"));
		Session = session;
		Cloud = new TelegramCloud(session);
		session.StateChanged += (AuthState s) =>
		{
			if (s.Step == AuthStep.Ready && session == Session)
			{
				StartSync();
			}
			AuthStep step = s.Step;
			if ((uint)(step - 8) <= 1u)
			{
				Sync?.Stop();
			}
			step = s.Step;
			bool flag = (uint)(step - 8) <= 1u;
			if (flag && session == Session)
			{
				VaultHost.SignedOut();
			}
			if (s.Step == AuthStep.Closed && session == Session && !_shuttingDown)
			{
				Plan = Entitlement.Everyone;
				AccountId = 0L;
				AccountPhotoPath = null;
				StartSession();
				SessionReplaced?.Invoke();
			}
		};
		session.Start();
	}

	public static void Shutdown()
	{
		_shuttingDown = true;
		try
		{
			Task.Run((Func<Task?>)FlushUsageAsync).Wait(TimeSpan.FromSeconds(3L));
		}
		catch
		{
		}
		Sync?.Dispose();
		try
		{
			Uploaded?.Dispose();
		}
		catch
		{
		}
		Session?.Dispose();
	}

	public static async Task LoadAccountAsync()
	{
		(AccountId, AccountName, AccountUsername, AccountPhone) = await Cloud.GetMeAsync();
		AccountChanged?.Invoke();
		await RefreshPlanAsync();
		Task.Run(async () =>
		{
			AccountPhotoPath = await Cloud.MyPhotoAsync();
			if (AccountPhotoPath != null)
			{
				AccountChanged?.Invoke();
			}
		});
	}

	public static Task EnsureAccountAsync()
	{
		if (AccountId != 0L)
		{
			return Task.CompletedTask;
		}
		Task accountTask = _accountTask;
		if (accountTask != null && !accountTask.IsCompleted)
		{
			return accountTask;
		}
		return _accountTask = LoadAccountAsync();
	}

	private static void StartSync()
	{
		if (Sync == null)
		{
			Sync = new FolderSyncEngine(Path.Combine(DataDirectory, "sync.json"), (IReadOnlyList<SyncUpload> files, CancellationToken ct) => Transfers.UploadForSyncAsync(files.Select((SyncUpload f) => (LocalPath: f.LocalPath, CloudFolder: f.CloudFolder)).ToList(), ct), () => Session.State.Step == AuthStep.Ready && IsPro, new CloudSyncBack());
			Sync.Interval = TimeSpan.FromMinutes(AppSettings.Current.SyncIntervalMinutes);
		}
		Task.Run(async () =>
		{
			try
			{
				await EnsureAccountAsync();
			}
			catch (Exception)
			{
			}
			Sync.Start();
		});
	}

	public static void ReportUsage(int files, long bytesUploaded, long bytesDownloaded = 0L)
	{
		Interlocked.Add(ref _pendingFiles, files);
		Interlocked.Add(ref _pendingBytes, bytesUploaded);
		Interlocked.Add(ref _pendingDown, bytesDownloaded);
		_usageTimer?.Dispose();
		_usageTimer = new Timer((object? _) =>
		{
			_ = FlushUsageAsync();
		}, null, TimeSpan.FromSeconds(4L), Timeout.InfiniteTimeSpan);
	}

	private static Task FlushUsageAsync()
	{
		// Clawgram is free - usage is neither metered nor reported anywhere.
		Interlocked.Exchange(ref _pendingFiles, 0);
		Interlocked.Exchange(ref _pendingBytes, 0L);
		Interlocked.Exchange(ref _pendingDown, 0L);
		return Task.CompletedTask;
	}

	public static Task RefreshPlanAsync()
	{
		// Clawgram is free for everyone: there is nothing to fetch or validate.
		Plan = Entitlement.Everyone;
		PlanChanged?.Invoke();
		if (IsPro)
		{
			Sync?.Trigger(TimeSpan.FromSeconds(2L));
		}
		return Task.CompletedTask;
	}

	public static Task<Entitlement> RedeemAsync(string code)
	{
		// Nothing to redeem any more - Clawgram is free for everyone.
		_ = code;
		Plan = Entitlement.Everyone;
		PlanChanged?.Invoke();
		return Task.FromResult(Entitlement.Everyone);
	}

	private static string ResolveDataDirectory()
	{
		string text;
		try
		{
			text = ApplicationData.Current.LocalFolder.Path;
		}
		catch
		{
			text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clawgram");
		}
		Directory.CreateDirectory(text);
		return text;
	}

	private static string DatabaseKey()
	{
		string path = Path.Combine(DataDirectory, "session.key");
		try
		{
			if (File.Exists(path))
			{
				return Convert.ToBase64String(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
			}
		}
		catch (CryptographicException)
		{
			TryDelete(Path.Combine(DataDirectory, "tdlib"));
		}
		byte[] bytes = RandomNumberGenerator.GetBytes(32);
		File.WriteAllBytes(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
		return Convert.ToBase64String(bytes);
	}

	private static void TryDelete(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static string DeviceModel()
	{
		try
		{
			EasClientDeviceInformation easClientDeviceInformation = new EasClientDeviceInformation();
			string text = (easClientDeviceInformation.SystemManufacturer + " " + easClientDeviceInformation.SystemProductName).Trim();
			if (text.Length > 0 && !text.Contains("To be filled", StringComparison.OrdinalIgnoreCase))
			{
				return text;
			}
		}
		catch
		{
		}
		return "Windows PC";
	}
}