using System;
using System.IO;
using System.Text.Json;

namespace Clawgram;

public sealed class AppSettings
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public bool GridView { get; set; } = true;

	public SortField Sort { get; set; }

	public bool SortDescending { get; set; } = true;

	public int ParallelUploads { get; set; } = 3;

	public string? DownloadFolder { get; set; }

	public bool ConfirmBeforeDelete { get; set; } = true;

	public bool RunInBackground { get; set; } = true;

	public bool StartWithWindows { get; set; }

	public int SyncIntervalMinutes { get; set; } = 15;

	public bool SyncNotifications { get; set; } = true;

	public bool FreeUpSpaceAfterUpload { get; set; }

	public bool BackgroundHintShown { get; set; }

	/// <summary>True once the "Clawgram is free for everyone" welcome has been shown.</summary>
	public bool FreeAnnouncementSeen { get; set; }

	public AppTheme Theme { get; set; }

	public UiTheme UiTheme { get; set; }

	public long? ThemeTrialStartedAt { get; set; }

	public bool AppLockEnabled { get; set; }

	public int AppLockAfterMinutes { get; set; }

	public int VaultAutoLockMinutes { get; set; } = 1;

	public bool VaultHelloEnabled { get; set; }

	public bool VaultOpenWarningShown { get; set; }

	public bool VaultIntroSeen { get; set; }

	public bool VaultDeleteOriginals { get; set; }

	public bool VaultGridView { get; set; } = true;

	public string VaultSort { get; set; } = "date";

	private static string FilePath => Path.Combine(AppServices.DataDirectory, "settings.json");

	public static AppSettings Current { get; } = Load();

	public string EffectiveDownloadFolder
	{
		get
		{
			string downloadFolder = DownloadFolder;
			if (downloadFolder != null && downloadFolder.Length > 0 && Directory.Exists(downloadFolder))
			{
				return downloadFolder;
			}
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Clawgram");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	public event Action? Changed;

	private static AppSettings Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		return new AppSettings();
	}

	public void Save()
	{
		ParallelUploads = Math.Clamp(ParallelUploads, 1, 6);
		SyncIntervalMinutes = Math.Clamp(SyncIntervalMinutes, 1, 1440);
		try
		{
			string text = FilePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(this, Json));
			File.Move(text, FilePath, overwrite: true);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		Changed?.Invoke();
	}
}
