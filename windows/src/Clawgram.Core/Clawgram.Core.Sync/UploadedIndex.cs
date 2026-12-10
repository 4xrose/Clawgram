using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Sync;

public sealed class UploadedIndex : IDisposable
{
	private sealed class State
	{
		public List<string> Files { get; set; } = new List<string>();

		public List<string> Cloud { get; set; } = new List<string>();

		public List<string> Ids { get; set; } = new List<string>();
	}

	private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(2L);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	private readonly string _path;

	private readonly object _lock = new object();

	private readonly HashSet<string> _files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _cloud = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _ids = new HashSet<string>(StringComparer.Ordinal);

	private Timer? _saveTimer;

	private bool _dirty;

	public int Count
	{
		get
		{
			lock (_lock)
			{
				return _files.Count;
			}
		}
	}

	public event Action? Changed;

	public UploadedIndex(string path)
	{
		_path = path;
		Load();
	}

	public static string LocalKey(string fullPath, long size, DateTime mtimeUtc)
	{
		return $"{Path.GetFullPath(fullPath)}|{size}|{((mtimeUtc.Kind == DateTimeKind.Local) ? mtimeUtc.ToUniversalTime() : mtimeUtc).Ticks}";
	}

	public static string CloudKey(string cloudFolder, string name, long size)
	{
		return $"{PathUtil.Normalize(cloudFolder)}|{name}|{size}";
	}

	public void Record(string localPath, long size, DateTime mtimeUtc, string cloudFolder, string name, string? cloudId = null)
	{
		lock (_lock)
		{
			_files.Add(LocalKey(localPath, size, mtimeUtc));
			_cloud.Add(CloudKey(cloudFolder, name, size));
			if (cloudId != null && cloudId.Length > 0)
			{
				_ids.Add(cloudId);
			}
			_dirty = true;
			_saveTimer?.Dispose();
			_saveTimer = new Timer((object? _) =>
			{
				Save();
			}, null, SaveDelay, Timeout.InfiniteTimeSpan);
		}
		Changed?.Invoke();
	}

	public bool IsUploaded(string fullPath, long size, DateTime mtimeUtc)
	{
		string item = LocalKey(fullPath, size, mtimeUtc);
		lock (_lock)
		{
			return _files.Contains(item);
		}
	}

	public bool IsUploaded(FileInfo file)
	{
		try
		{
			file.Refresh();
			return file.Exists && IsUploaded(file.FullName, file.Length, file.LastWriteTimeUtc);
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	public bool ContainsCloud(string cloudFolder, string name, long size)
	{
		string item = CloudKey(cloudFolder, name, size);
		lock (_lock)
		{
			return _cloud.Contains(item);
		}
	}

	public bool ContainsCloudId(string id)
	{
		lock (_lock)
		{
			return _ids.Contains(id);
		}
	}

	public bool IsOwnUpload(CloudItem item)
	{
		if (!ContainsCloudId(item.Id))
		{
			return ContainsCloud(item.Folder, item.Name, item.Size);
		}
		return true;
	}

	public void Save()
	{
		string contents;
		lock (_lock)
		{
			_saveTimer?.Dispose();
			_saveTimer = null;
			if (!_dirty)
			{
				return;
			}
			contents = JsonSerializer.Serialize(new State
			{
				Files = _files.ToList(),
				Cloud = _cloud.ToList(),
				Ids = _ids.ToList()
			}, Json);
			_dirty = false;
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path));
			string text = _path + ".tmp";
			File.WriteAllText(text, contents);
			File.Move(text, _path, overwrite: true);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			lock (_lock)
			{
				_dirty = true;
			}
		}
	}

	public void Dispose()
	{
		Save();
	}

	private void Load()
	{
		try
		{
			if (!File.Exists(_path))
			{
				return;
			}
			State state = JsonSerializer.Deserialize<State>(File.ReadAllText(_path), Json);
			if (state == null)
			{
				return;
			}
			foreach (string item in state.Files ?? new List<string>())
			{
				_files.Add(item);
			}
			foreach (string item2 in state.Cloud ?? new List<string>())
			{
				_cloud.Add(item2);
			}
			foreach (string item3 in state.Ids ?? new List<string>())
			{
				_ids.Add(item3);
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}
}
