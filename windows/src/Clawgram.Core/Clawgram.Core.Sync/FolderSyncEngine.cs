using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Sync;

public sealed class FolderSyncEngine : IDisposable
{
	public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5L);

	private const int MaxFilesPerPass = 500;

	private static readonly HashSet<string> SkippedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".tmp", ".temp", ".crdownload", ".part", ".partial", ".download", ".opdownload", ".lnk", ".url", ".lock" };

	private static readonly HashSet<string> SkippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "desktop.ini", "thumbs.db", ".ds_store" };

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly string _statePath;

	private readonly Func<IReadOnlyList<SyncUpload>, CancellationToken, Task<IReadOnlyList<bool>>> _upload;

	private readonly Func<bool> _canRun;

	private readonly object _lock = new object();

	private readonly SemaphoreSlim _scanGate = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, FileSystemWatcher> _watchers = new Dictionary<string, FileSystemWatcher>();

	private List<SyncPair> _pairs;

	private Timer? _timer;

	private Timer? _debounce;

	private TimeSpan _interval = TimeSpan.FromMinutes(15L);

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private DateTimeOffset? _lastScanAt;

	private DateTimeOffset? _nextScanAt;

	private string? _currentPair;

	private int _pending;

	private int _downloading;

	private int _downloaded;

	private bool _started;

	private readonly ISyncBackSource? _syncBack;

	private const int MaxDownloadsPerPass = 200;

	public IReadOnlyList<SyncPair> Pairs
	{
		get
		{
			lock (_lock)
			{
				return _pairs.ToList();
			}
		}
	}

	public SyncStatus Status
	{
		get
		{
			lock (_lock)
			{
				return new SyncStatus(_currentPair != null, _currentPair, _pending, _lastScanAt, _nextScanAt, _downloading, _downloaded);
			}
		}
	}

	public TimeSpan Interval
	{
		get
		{
			return _interval;
		}
		set
		{
			_interval = ((value < TimeSpan.FromMinutes(1L)) ? TimeSpan.FromMinutes(1L) : value);
			if (_started)
			{
				ScheduleTimer();
			}
		}
	}

	public event Action? Changed;

	public FolderSyncEngine(string statePath, Func<IReadOnlyList<SyncUpload>, CancellationToken, Task<IReadOnlyList<bool>>> upload, Func<bool> canRun, ISyncBackSource? syncBack = null)
	{
		_statePath = statePath;
		_upload = upload;
		_canRun = canRun;
		_syncBack = syncBack;
		_pairs = Load(statePath);
	}

	public void Start()
	{
		if (!_started)
		{
			_started = true;
			_cts = new CancellationTokenSource();
			ScheduleTimer();
			RefreshWatchers();
			Trigger(TimeSpan.FromSeconds(3L));
		}
	}

	public void Stop()
	{
		_started = false;
		_cts.Cancel();
		_timer?.Dispose();
		_timer = null;
		_debounce?.Dispose();
		_debounce = null;
		lock (_lock)
		{
			foreach (FileSystemWatcher value in _watchers.Values)
			{
				value.Dispose();
			}
			_watchers.Clear();
			_nextScanAt = null;
		}
		Changed?.Invoke();
	}

	public void Dispose()
	{
		Stop();
	}

	private void ScheduleTimer()
	{
		_timer?.Dispose();
		_timer = new Timer((object? _) =>
		{
			_ = ScanAsync();
		}, null, _interval, _interval);
		lock (_lock)
		{
			_nextScanAt = DateTimeOffset.UtcNow + _interval;
		}
	}

	public void Trigger(TimeSpan? delay = null)
	{
		TimeSpan dueTime = delay ?? TimeSpan.FromSeconds(8L);
		_debounce?.Dispose();
		_debounce = new Timer((object? _) =>
		{
			_ = ScanAsync();
		}, null, dueTime, Timeout.InfiniteTimeSpan);
	}

	private void RefreshWatchers()
	{
		lock (_lock)
		{
			Dictionary<string, SyncPair> wanted = _pairs.Where((SyncPair p) => !p.Paused && Directory.Exists(p.LocalPath)).ToDictionary((SyncPair p) => p.Id);
			foreach (string item in _watchers.Keys.Where((string id) => !wanted.ContainsKey(id)).ToList())
			{
				_watchers[item].Dispose();
				_watchers.Remove(item);
			}
			if (!_started)
			{
				return;
			}
			foreach (var (key, syncPair2) in wanted)
			{
				if (_watchers.ContainsKey(key))
				{
					continue;
				}
				try
				{
					FileSystemWatcher fileSystemWatcher = new FileSystemWatcher(syncPair2.LocalPath)
					{
						IncludeSubdirectories = syncPair2.IncludeSubfolders,
						NotifyFilter = (NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite),
						InternalBufferSize = 65536
					};
					fileSystemWatcher.Created += (object _, FileSystemEventArgs _) =>
					{
						Trigger();
					};
					fileSystemWatcher.Changed += (object _, FileSystemEventArgs _) =>
					{
						Trigger();
					};
					fileSystemWatcher.Renamed += (object _, RenamedEventArgs _) =>
					{
						Trigger();
					};
					fileSystemWatcher.Error += (object _, ErrorEventArgs _) =>
					{
						Trigger();
					};
					fileSystemWatcher.EnableRaisingEvents = true;
					_watchers[key] = fileSystemWatcher;
				}
				catch (Exception ex) when ((ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
		}
	}

	public SyncPair Assign(string localPath, string cloudPath, bool includeExisting, bool includeSubfolders = true)
	{
		string full = Path.GetFullPath(localPath).TrimEnd(Path.DirectorySeparatorChar);
		if (!Directory.Exists(full))
		{
			throw new DirectoryNotFoundException("\"" + full + "\" doesn't exist.");
		}
		string cloudPath2 = PathUtil.Normalize(cloudPath);
		SyncPair syncPair;
		lock (_lock)
		{
			if (_pairs.Any((SyncPair p) => string.Equals(p.LocalPath, full, StringComparison.OrdinalIgnoreCase)))
			{
				throw new InvalidOperationException("That folder is already being backed up.");
			}
			if (_pairs.Any((SyncPair p) => IsNested(p.LocalPath, full) || IsNested(full, p.LocalPath)))
			{
				throw new InvalidOperationException("That folder is inside (or contains) a folder already being backed up.");
			}
			syncPair = new SyncPair
			{
				LocalPath = full,
				CloudPath = cloudPath2,
				IncludeSubfolders = includeSubfolders
			};
			if (!includeExisting)
			{
				foreach (FileInfo item in Enumerate(syncPair))
				{
					syncPair.Known.Add(KeyOf(syncPair, item));
				}
			}
			syncPair.LastStatus = (includeExisting ? "Waiting for the first backup" : "Watching for new files");
			_pairs.Add(syncPair);
			SaveLocked();
		}
		RefreshWatchers();
		Changed?.Invoke();
		Trigger(TimeSpan.FromSeconds(1L));
		return syncPair;
	}

	public void Remove(string pairId)
	{
		lock (_lock)
		{
			_pairs.RemoveAll((SyncPair p) => p.Id == pairId);
			SaveLocked();
		}
		RefreshWatchers();
		Changed?.Invoke();
	}

	public void SetPaused(string pairId, bool paused)
	{
		lock (_lock)
		{
			SyncPair syncPair = _pairs.FirstOrDefault((SyncPair x) => x.Id == pairId);
			if (syncPair == null)
			{
				return;
			}
			syncPair.Paused = paused;
			syncPair.LastStatus = (paused ? "Paused" : "Watching for new files");
			SaveLocked();
		}
		RefreshWatchers();
		Changed?.Invoke();
		if (!paused)
		{
			Trigger(TimeSpan.FromSeconds(1L));
		}
	}

	public async Task SetSyncBackAsync(string pairId, bool on, bool downloadExisting, CancellationToken ct = default(CancellationToken))
	{
		SyncPair pair;
		lock (_lock)
		{
			pair = _pairs.FirstOrDefault((SyncPair x) => x.Id == pairId);
		}
		if (pair == null)
		{
			return;
		}
		if (!on)
		{
			lock (_lock)
			{
				pair.SyncBack = false;
				SaveLocked();
			}
			Changed?.Invoke();
			return;
		}
		if (_syncBack == null)
		{
			throw new InvalidOperationException("Sync back isn't available.");
		}
		if (!_canRun())
		{
			throw new InvalidOperationException("Sync back needs Clawgram Pro.");
		}
		await _scanGate.WaitAsync(ct);
		try
		{
			if (!downloadExisting)
			{
				IReadOnlyList<CloudItem> readOnlyList = await _syncBack.ListAsync(pair.CloudPath, pair.IncludeSubfolders, ct);
				lock (_lock)
				{
					foreach (CloudItem item in readOnlyList)
					{
						pair.HandledCloudIds.Add(item.Id);
					}
				}
			}
			lock (_lock)
			{
				pair.SyncBack = true;
				SaveLocked();
			}
		}
		finally
		{
			_scanGate.Release();
		}
		Changed?.Invoke();
		Trigger(TimeSpan.FromSeconds(1L));
	}

	private static bool IsNested(string parent, string child)
	{
		if (child.Length > parent.Length + 1)
		{
			return child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public IReadOnlyList<FileInfo> PendingFiles(SyncPair pair, DateTime? nowUtc = null)
	{
		DateTime settledBefore = (nowUtc ?? DateTime.UtcNow) - SettleTime;
		return (from f in Enumerate(pair)
			where f.LastWriteTimeUtc <= settledBefore && !pair.Known.Contains(KeyOf(pair, f))
			orderby f.LastWriteTimeUtc
			select f).ToList();
	}

	public async Task ScanAsync()
	{
		if (!(await _scanGate.WaitAsync(0)))
		{
			return;
		}
		try
		{
			if (!_canRun())
			{
				return;
			}
			CancellationToken ct = _cts.Token;
			foreach (SyncPair item in Pairs.Where((SyncPair p) => !p.Paused))
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				await ScanPairAsync(item, ct);
			}
			lock (_lock)
			{
				_lastScanAt = DateTimeOffset.UtcNow;
				if (_started)
				{
					_nextScanAt = DateTimeOffset.UtcNow + _interval;
				}
			}
		}
		catch (Exception)
		{
		}
		finally
		{
			lock (_lock)
			{
				_currentPair = null;
				_pending = 0;
				_downloading = 0;
				_downloaded = 0;
			}
			_scanGate.Release();
			Changed?.Invoke();
		}
	}

	private async Task ScanPairAsync(SyncPair pair, CancellationToken ct)
	{
		if (!Directory.Exists(pair.LocalPath))
		{
			Update(pair, "Folder not found — reconnect the drive or remove this backup", failed: true);
			return;
		}
		await UploadPairAsync(pair, ct);
		if (pair.SyncBack && _syncBack != null && !ct.IsCancellationRequested)
		{
			await SyncBackPairAsync(pair, _syncBack, ct);
		}
	}

	private async Task SyncBackPairAsync(SyncPair pair, ISyncBackSource source, CancellationToken ct)
	{
		IReadOnlyList<CloudItem> source2;
		try
		{
			source2 = await source.ListAsync(pair.CloudPath, pair.IncludeSubfolders, ct);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex2)
		{
			Update(pair, "Couldn't check the cloud folder: " + ex2.Message, failed: true);
			return;
		}
		List<(CloudItem, string)> list = new List<(CloudItem, string)>();
		lock (_lock)
		{
			bool flag = false;
			foreach (CloudItem item2 in source2.OrderBy((CloudItem i) => i.Date))
			{
				SyncBackDecision syncBackDecision = SyncBackPlanner.Decide(pair, item2, source.IsOwnUpload);
				if (syncBackDecision.MarkHandled)
				{
					pair.HandledCloudIds.Add(item2.Id);
					flag = true;
				}
				else if (syncBackDecision.Action == SyncBackAction.Download && list.Count < 200)
				{
					list.Add((item2, syncBackDecision.TargetPath));
				}
			}
			if (flag)
			{
				SaveLocked();
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		lock (_lock)
		{
			_currentPair = pair.Id;
			_downloading = list.Count;
			_downloaded = 0;
		}
		Changed?.Invoke();
		int ok = 0;
		int failed = 0;
		foreach (var (item, target) in list)
		{
			if (ct.IsCancellationRequested || !_canRun())
			{
				break;
			}
			try
			{
				string text = await DownloadOneAsync(pair, source, item, target, ct);
				if (text != null)
				{
					ok++;
					try
					{
						source.Downloaded(item, text);
					}
					catch (Exception)
					{
					}
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception)
			{
				failed++;
			}
			lock (_lock)
			{
				_downloaded++;
			}
			Changed?.Invoke();
		}
		lock (_lock)
		{
			pair.DownloadedTotal += ok;
			SaveLocked();
		}
		if (ok > 0 || failed > 0)
		{
			Update(pair, (failed == 0) ? $"Up to date · {ok} {((ok == 1) ? "file" : "files")} synced back from the cloud" : $"{failed} cloud {((failed == 1) ? "file" : "files")} couldn't be downloaded — will retry", failed > 0);
		}
	}

	private async Task<string?> DownloadOneAsync(SyncPair pair, ISyncBackSource source, CloudItem item, string target, CancellationToken ct)
	{
		string directoryName = Path.GetDirectoryName(target);
		Directory.CreateDirectory(directoryName);
		string temp = Path.Combine(directoryName, "." + Guid.NewGuid().ToString("N") + ".clawgram-part");
		try
		{
			await source.DownloadToAsync(item, temp, ct);
			FileInfo fileInfo = new FileInfo(temp);
			if (!fileInfo.Exists || (item.Size > 0 && fileInfo.Length != item.Size))
			{
				throw new IOException("\"" + item.Name + "\" didn't download completely.");
			}
			for (int i = 0; i < 5; i++)
			{
				SyncBackDecision syncBackDecision;
				lock (_lock)
				{
					syncBackDecision = SyncBackPlanner.Decide(pair, item, (CloudItem _) => false);
				}
				if (syncBackDecision.Action == SyncBackAction.SkipSameSize)
				{
					lock (_lock)
					{
						pair.HandledCloudIds.Add(item.Id);
					}
					return null;
				}
				if (syncBackDecision.Action != SyncBackAction.Download)
				{
					return null;
				}
				try
				{
					File.Move(temp, syncBackDecision.TargetPath, overwrite: false);
				}
				catch (IOException) when (File.Exists(syncBackDecision.TargetPath))
				{
					continue;
				}
				FileInfo fileInfo2 = new FileInfo(syncBackDecision.TargetPath);
				lock (_lock)
				{
					pair.Known.Add(KeyOf(pair, fileInfo2));
					pair.HandledCloudIds.Add(item.Id);
				}
				return fileInfo2.FullName;
			}
			return null;
		}
		finally
		{
			try
			{
				if (File.Exists(temp))
				{
					File.Delete(temp);
				}
			}
			catch (Exception)
			{
			}
		}
	}

	private async Task UploadPairAsync(SyncPair pair, CancellationToken ct)
	{
		List<FileInfo> pending = PendingFiles(pair).Take(500).ToList();
		if (pending.Count == 0)
		{
			Update(pair, "Up to date", failed: false);
			return;
		}
		lock (_lock)
		{
			_currentPair = pair.Id;
			_pending = pending.Count;
		}
		Update(pair, (pending.Count == 1) ? "Backing up 1 file…" : $"Backing up {pending.Count} files…", failed: false, touch: false);
		List<SyncUpload> arg = pending.Select((FileInfo f) => new SyncUpload(f.FullName, CloudFolderFor(pair, f), pair.Id)).ToList();
		IReadOnlyList<bool> readOnlyList;
		try
		{
			readOnlyList = await _upload(arg, ct);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex2)
		{
			Update(pair, "Backup failed: " + ex2.Message, failed: true);
			return;
		}
		int num = 0;
		lock (_lock)
		{
			for (int num2 = 0; num2 < pending.Count && num2 < readOnlyList.Count; num2++)
			{
				if (readOnlyList[num2])
				{
					num++;
					string text = KeyOf(pair, pending[num2]);
					pending[num2].Refresh();
					pair.Known.Add(pending[num2].Exists ? KeyOf(pair, pending[num2]) : text);
				}
			}
			pair.UploadedTotal += num;
			SaveLocked();
		}
		int num3 = pending.Count - num;
		Update(pair, (num3 == 0) ? $"Up to date · backed up {num} new {((num == 1) ? "file" : "files")}" : $"{num3} {((num3 == 1) ? "file" : "files")} couldn't be backed up — will retry", num3 > 0);
	}

	private void Update(SyncPair pair, string status, bool failed, bool touch = true)
	{
		lock (_lock)
		{
			SyncPair syncPair = _pairs.FirstOrDefault((SyncPair p) => p.Id == pair.Id);
			if (syncPair == null)
			{
				return;
			}
			syncPair.LastStatus = status;
			syncPair.LastRunFailed = failed;
			if (touch)
			{
				syncPair.LastRunAt = DateTimeOffset.UtcNow;
			}
			SaveLocked();
		}
		Changed?.Invoke();
	}

	public static string CloudFolderFor(SyncPair pair, FileInfo file)
	{
		string path = file.DirectoryName ?? pair.LocalPath;
		string relativePath = Path.GetRelativePath(pair.LocalPath, path);
		if (relativePath == "." || relativePath.StartsWith("..", StringComparison.Ordinal))
		{
			return PathUtil.Normalize(pair.CloudPath);
		}
		string text = PathUtil.Normalize(pair.CloudPath);
		string[] array = relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
		foreach (string name in array)
		{
			text = PathUtil.Combine(text, name);
		}
		return text;
	}

	public static string KeyOf(SyncPair pair, FileInfo f)
	{
		return $"{Path.GetRelativePath(pair.LocalPath, f.FullName)}|{f.Length}|{f.LastWriteTimeUtc.Ticks}";
	}

	public static IReadOnlyList<FileInfo> LocalFiles(SyncPair pair, int max = 300)
	{
		return (from f in Enumerate(pair)
			orderby f.LastWriteTimeUtc descending
			select f).Take(max).ToList();
	}

	public static bool ShouldSkip(FileInfo f)
	{
		string name = f.Name;
		if (name.StartsWith('.') || name.StartsWith("~$", StringComparison.Ordinal))
		{
			return true;
		}
		if (SkippedNames.Contains(name) || SkippedExtensions.Contains(f.Extension))
		{
			return true;
		}
		try
		{
			if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Temporary)) != 0)
			{
				return true;
			}
		}
		catch (IOException)
		{
			return true;
		}
		return f.Length == 0;
	}

	private static IEnumerable<FileInfo> Enumerate(SyncPair pair)
	{
		DirectoryInfo directoryInfo;
		try
		{
			directoryInfo = new DirectoryInfo(pair.LocalPath);
			if (!directoryInfo.Exists)
			{
				yield break;
			}
		}
		catch (Exception)
		{
			yield break;
		}
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			RecurseSubdirectories = pair.IncludeSubfolders,
			IgnoreInaccessible = true,
			AttributesToSkip = (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint),
			ReturnSpecialDirectories = false
		};
		IEnumerable<FileInfo> enumerable;
		try
		{
			enumerable = directoryInfo.EnumerateFiles("*", enumerationOptions);
		}
		catch (Exception)
		{
			yield break;
		}
		using IEnumerator<FileInfo> e = enumerable.GetEnumerator();
		while (true)
		{
			FileInfo current;
			try
			{
				if (!e.MoveNext())
				{
					break;
				}
				current = e.Current;
			}
			catch (Exception)
			{
				break;
			}
			if (!ShouldSkip(current))
			{
				yield return current;
			}
		}
	}

	private static List<SyncPair> Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return new List<SyncPair>();
			}
			List<SyncPair> list = JsonSerializer.Deserialize<List<SyncPair>>(File.ReadAllText(path), Json) ?? new List<SyncPair>();
			foreach (SyncPair item in list)
			{
				item.Known = new HashSet<string>(item.Known ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
				item.HandledCloudIds = new HashSet<string>(item.HandledCloudIds ?? new HashSet<string>(), StringComparer.Ordinal);
			}
			return list;
		}
		catch (Exception)
		{
			return new List<SyncPair>();
		}
	}

	private void SaveLocked()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_statePath));
			string text = _statePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(_pairs, Json));
			File.Move(text, _statePath, overwrite: true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
