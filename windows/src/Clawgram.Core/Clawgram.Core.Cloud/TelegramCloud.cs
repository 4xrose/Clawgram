using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Protocol;
using Clawgram.Core.Td;
using Clawgram.Core.Vault;

namespace Clawgram.Core.Cloud;

public sealed class TelegramCloud
{
	private sealed class InlineProgress(Action<TransferProgress> report) : IProgress<TransferProgress>
	{
		public void Report(TransferProgress value)
		{
			report(value);
		}
	}

	private const int HistoryPageSize = 100;

	private const int MaxHistoryScan = 5000;

	private const int MaxGroupHistoryScan = 60000;

	private const int ChecksumPrefixLength = 16;

	private const int ForegroundPriority = 32;

	private const int ThumbnailPriority = 8;

	private const int MaxThumbnailPrefetch = 120;

	private static readonly TimeSpan ScanCacheTtl = TimeSpan.FromSeconds(45L);

	private readonly TelegramSession _session;

	private readonly ConcurrentDictionary<long, (DateTimeOffset At, List<CloudFile> Files, bool Truncated)> _scanCache = new ConcurrentDictionary<long, (DateTimeOffset, List<CloudFile>, bool)>();

	private readonly ConcurrentDictionary<int, Action<TdFile>> _fileWatchers = new ConcurrentDictionary<int, Action<TdFile>>();

	private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _sendWaiters = new ConcurrentDictionary<long, TaskCompletionSource<JsonElement>>();

	private readonly HashSet<string> _virtualFolders = new HashSet<string>(StringComparer.Ordinal);

	private readonly SemaphoreSlim _folderLock = new SemaphoreSlim(1, 1);

	private readonly SemaphoreSlim _createLock = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<string, CloudFolder> _createdFolders = new ConcurrentDictionary<string, CloudFolder>(StringComparer.OrdinalIgnoreCase);

	private long? _savedChatId;

	private long? _myUserId;

	private List<CloudFolder>? _folders;

	private DateTimeOffset _foldersAt;

	private readonly ConcurrentDictionary<int, byte> _thumbWanted = new ConcurrentDictionary<int, byte>();

	private readonly Dictionary<long, JsonElement> _finishedSends = new Dictionary<long, JsonElement>();

	private readonly object _sendLock = new object();

	private const string VaultAccentSentinel = "\0vault";

	private const int MaxTitleLength = 128;

	private (DateTimeOffset At, List<(long MessageId, NexaDirMarker Marker)> Markers)? _savedMarkers;

	private long _maxUpload = -1L;

	private readonly ConcurrentDictionary<int, int> _userDownloads = new ConcurrentDictionary<int, int>();

	private TdClient Td => _session.Client;

	public event Action<int, string>? ThumbnailReady;

	public TelegramCloud(TelegramSession session)
	{
		_session = session;
		_session.FileUpdated += (TdFile f) =>
		{
			if (_fileWatchers.TryGetValue(f.Id, out Action<TdFile> value))
			{
				value(f);
			}
		};
		_session.RawUpdate += OnUpdate;
	}

	private void OnUpdate(JsonElement update)
	{
		switch (update.Type())
		{
		case "updateMessageSendSucceeded":
		case "updateMessageSendFailed":
		{
			long key = update.Long("old_message_id");
			lock (_sendLock)
			{
				if (_sendWaiters.TryRemove(key, out TaskCompletionSource<JsonElement> value2))
				{
					value2.TrySetResult(update);
					break;
				}
				_finishedSends[key] = update;
				if (_finishedSends.Count > 500)
				{
					_finishedSends.Clear();
				}
				break;
			}
		}
		case "updateFile":
		{
			JsonElement? jsonElement = update.Obj("file");
			if (jsonElement.HasValue)
			{
				TdFile tdFile = TdFile.From(jsonElement.Value);
				if (tdFile.IsDownloadingCompleted && tdFile.LocalPath.Length > 0 && _thumbWanted.TryRemove(tdFile.Id, out var _))
				{
					ThumbnailReady?.Invoke(tdFile.Id, tdFile.LocalPath);
				}
			}
			break;
		}
		}
	}

	private Task<JsonElement> WaitForSendAsync(long provisionalId)
	{
		lock (_sendLock)
		{
			if (_finishedSends.Remove(provisionalId, out var value))
			{
				return Task.FromResult(value);
			}
			TaskCompletionSource<JsonElement> taskCompletionSource = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
			_sendWaiters[provisionalId] = taskCompletionSource;
			return taskCompletionSource.Task;
		}
	}

	public int? CachedFileCount(long chatId)
	{
		if (!_scanCache.TryGetValue(chatId, out (DateTimeOffset, List<CloudFile>, bool) value))
		{
			return null;
		}
		return SplitFiles.Group(value.Item2).Count;
	}

	public void InvalidateCaches()
	{
		_scanCache.Clear();
		_folders = null;
	}

	public async Task<(long Id, string Name, string? Username, string? Phone)> GetMeAsync()
	{
		JsonElement e = await Td.SendAsync(new JsonObject { ["@type"] = "getMe" });
		_myUserId = e.Long("id");
		string text = (e.Str("first_name") + " " + e.Str("last_name")).Trim();
		JsonElement? jsonElement = e.Obj("usernames");
		string item = null;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			item = (from x in valueOrDefault.Arr("active_usernames")
				select x.GetString()).FirstOrDefault((string x) => !string.IsNullOrEmpty(x));
		}
		string text2 = e.Str("phone_number");
		return (Id: _myUserId.Value, Name: (text.Length == 0) ? "Telegram user" : text, Username: item, Phone: (text2.Length == 0) ? null : ("+" + text2));
	}

	public async Task<string?> MyPhotoAsync()
	{
		_ = 2;
		try
		{
			long? myUserId = _myUserId;
			if (!myUserId.HasValue)
			{
				await GetMeAsync();
			}
			JsonElement? jsonElement = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getUser",
				["user_id"] = _myUserId
			})).Obj("profile_photo")?.Obj("small");
			if (!jsonElement.HasValue)
			{
				return null;
			}
			TdFile tdFile = TdFile.From(jsonElement.Value);
			if (tdFile.IsDownloadingCompleted && tdFile.LocalPath.Length > 0)
			{
				return tdFile.LocalPath;
			}
			TdFile tdFile2 = TdFile.From(await Td.SendAsync(new JsonObject
			{
				["@type"] = "downloadFile",
				["file_id"] = tdFile.Id,
				["priority"] = 4,
				["offset"] = 0,
				["limit"] = 0,
				["synchronous"] = true
			}).WaitAsync(TimeSpan.FromSeconds(20L)));
			return (tdFile2.IsDownloadingCompleted && tdFile2.LocalPath.Length > 0) ? tdFile2.LocalPath : null;
		}
		catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
		{
			return null;
		}
	}

	public IReadOnlyList<CloudFile> CachedEverything()
	{
		return _scanCache.Values.SelectMany(((DateTimeOffset At, List<CloudFile> Files, bool Truncated) c) => SplitFiles.Group(c.Files)).DistinctBy((CloudFile f) => f.Metadata.Id).ToList();
	}

	private async Task<long> SavedMessagesChatAsync()
	{
		long? savedChatId = _savedChatId;
		if (savedChatId.HasValue)
		{
			return savedChatId.GetValueOrDefault();
		}
		savedChatId = _myUserId;
		if (!savedChatId.HasValue)
		{
			await GetMeAsync();
		}
		_savedChatId = (await Td.SendAsync(new JsonObject
		{
			["@type"] = "createPrivateChat",
			["user_id"] = _myUserId,
			["force"] = true
		})).Long("id");
		Td.SendFireAndForget(new JsonObject
		{
			["@type"] = "openChat",
			["chat_id"] = _savedChatId
		});
		return _savedChatId.Value;
	}

	public async Task<IReadOnlyList<CloudFolder>> ListFoldersAsync(bool force = false)
	{
		if (!force && _folders != null && DateTimeOffset.UtcNow - _foldersAt < ScanCacheTtl)
		{
			return _folders;
		}
		await _folderLock.WaitAsync();
		try
		{
			if (!force && _folders != null && DateTimeOffset.UtcNow - _foldersAt < ScanCacheTtl)
			{
				return _folders;
			}
			List<long> ids = new List<long>();
			string[] array = new string[2] { "chatListMain", "chatListArchive" };
			foreach (string list in array)
			{
				for (int j = 0; j < 30; j++)
				{
					try
					{
						await Td.SendAsync(new JsonObject
						{
							["@type"] = "loadChats",
							["chat_list"] = new JsonObject { ["@type"] = list },
							["limit"] = 100
						});
					}
					catch (TdException ex) when (ex.Code == 404)
					{
						break;
					}
					catch (TdException)
					{
						break;
					}
				}
				try
				{
					ids.AddRange(from x in (await Td.SendAsync(new JsonObject
						{
							["@type"] = "getChats",
							["chat_list"] = new JsonObject { ["@type"] = list },
							["limit"] = 3000
						})).Arr("chat_ids")
						select x.GetInt64());
				}
				catch (TdException) when (list != "chatListMain")
				{
				}
			}
			ids = ids.Distinct().ToList();
			List<CloudFolder> list2 = (await Task.WhenAll(ids.Select(async (long chatId) =>
			{
				JsonElement e;
				try
				{
					e = await Td.SendAsync(new JsonObject
					{
						["@type"] = "getChat",
						["chat_id"] = chatId
					});
				}
				catch (TdException)
				{
					return (CloudFolder)null;
				}
				if (VaultChatRegistry.IsVaultChat(chatId))
				{
					return (CloudFolder)null;
				}
				JsonElement? jsonElement = e.Obj("type");
				if (!jsonElement.HasValue || jsonElement.Value.Type() != "chatTypeSupergroup" || jsonElement.Value.Bool("is_channel"))
				{
					return (CloudFolder)null;
				}
				string title = e.Str("title");
				if (!FolderProtocol.IsFolderTitle(title))
				{
					return (CloudFolder)null;
				}
				var (text, flag) = await ReadAccentAsync(jsonElement.Value.Long("supergroup_id"));
				return (text == "\0vault") ? null : new CloudFolder(chatId, FolderProtocol.TitleToName(title), title, flag ? text : FolderProtocol.AccentForChat(chatId), flag);
			}))).OfType<CloudFolder>().ToList();
			foreach (CloudFolder created in _createdFolders.Values)
			{
				if (!list2.Any((CloudFolder f) => f.ChatId == created.ChatId))
				{
					list2.Add(created);
				}
			}
			List<CloudFolder> result = (_folders = list2.OrderBy((CloudFolder f) => f.Name, StringComparer.CurrentCultureIgnoreCase).ThenByDescending((CloudFolder f) => f.ChatId).ToList());
			_foldersAt = DateTimeOffset.UtcNow;
			return result;
		}
		finally
		{
			_folderLock.Release();
		}
	}

	private async Task<(string, bool)> ReadAccentAsync(long supergroupId)
	{
		for (int attempt = 0; attempt < 3; attempt++)
		{
			try
			{
				string text = (await Td.SendAsync(new JsonObject
				{
					["@type"] = "getSupergroupFullInfo",
					["supergroup_id"] = supergroupId
				})).Str("description");
				if (text.Length != 0 || attempt >= 2)
				{
					if (VaultChannelRules.IsVaultAbout(text))
					{
						return ("\0vault", false);
					}
					return FolderProtocol.ParseAccent(text);
				}
				await Task.Delay(250);
			}
			catch (TdException) when (attempt < 2)
			{
				await Task.Delay(250);
			}
			catch (TdException)
			{
				break;
			}
		}
		return ("MINT", false);
	}

	private async Task<CloudFolder?> FindFolderAsync(string name, bool force = false)
	{
		IReadOnlyList<CloudFolder> source = await ListFoldersAsync(force);
		CloudFolder value;
		return source.FirstOrDefault((CloudFolder f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? (_createdFolders.TryGetValue(name, out value) ? value : null) ?? source.FirstOrDefault((CloudFolder f) => f.Title.Length >= 126 && TitleTruncationOf(name, f.Title));
	}

	private static bool TitleTruncationOf(string name, string title)
	{
		string text = FolderProtocol.FolderTitle(name);
		if (text.Length <= 128)
		{
			return false;
		}
		string value = text.Substring(0, 128).TrimEnd();
		return title.TrimEnd().Equals(value, StringComparison.OrdinalIgnoreCase);
	}

	private async Task<List<(long MessageId, NexaDirMarker Marker)>> SavedMarkersAsync(bool force)
	{
		if (!force)
		{
			(DateTimeOffset, List<(long, NexaDirMarker)>)? savedMarkers = _savedMarkers;
			if (savedMarkers.HasValue)
			{
				(DateTimeOffset, List<(long, NexaDirMarker)>) valueOrDefault = savedMarkers.GetValueOrDefault();
				if (DateTimeOffset.UtcNow - valueOrDefault.Item1 < ScanCacheTtl)
				{
					return valueOrDefault.Item2;
				}
			}
		}
		long savedChat = await SavedMessagesChatAsync();
		Dictionary<long, NexaDirMarker> found = new Dictionary<long, NexaDirMarker>();
		bool searched = true;
		try
		{
			long from = 0L;
			for (int page = 0; page < 100; page++)
			{
				JsonElement e = await Td.SendAsync(new JsonObject
				{
					["@type"] = "searchChatMessages",
					["chat_id"] = savedChat,
					["query"] = "#NEXADIR",
					["from_message_id"] = from,
					["offset"] = 0,
					["limit"] = 100
				}).WaitAsync(TimeSpan.FromSeconds(30L));
				List<JsonElement> list = e.Arr("messages").ToList();
				foreach (JsonElement item in list)
				{
					Take(item);
				}
				long num = e.Long("next_from_message_id");
				if (list.Count != 0 && num != 0L && num != from)
				{
					from = num;
					continue;
				}
				break;
			}
		}
		catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
		{
			searched = false;
		}
		long fromId = 0L;
		int maxPages = (searched ? 2 : 50);
		for (int page = 0; page < maxPages; page++)
		{
			JsonElement e2;
			try
			{
				e2 = await Td.SendAsync(new JsonObject
				{
					["@type"] = "getChatHistory",
					["chat_id"] = savedChat,
					["from_message_id"] = fromId,
					["offset"] = 0,
					["limit"] = 100,
					["only_local"] = false
				}).WaitAsync(TimeSpan.FromSeconds(30L));
			}
			catch (Exception ex2) when ((ex2 is TdException || ex2 is TimeoutException) ? true : false)
			{
				break;
			}
			List<JsonElement> list2 = e2.Arr("messages").ToList();
			if (list2.Count == 0)
			{
				break;
			}
			foreach (JsonElement item2 in list2)
			{
				Take(item2);
			}
			long num2 = list2[list2.Count - 1].Long("id");
			if (num2 == fromId)
			{
				break;
			}
			fromId = num2;
		}
		List<(long, NexaDirMarker)> list3 = (from kv in found
			orderby kv.Key descending
			select (Key: kv.Key, Value: kv.Value)).ToList();
		_savedMarkers = (DateTimeOffset.UtcNow, list3);
		return list3;
		void Take(JsonElement m)
		{
			JsonElement? jsonElement = m.Obj("content");
			if (jsonElement.HasValue && !(jsonElement.Value.Type() != "messageText"))
			{
				NexaDirMarker nexaDirMarker = NexaDirMarker.Parse(jsonElement.Value.Obj("text")?.Str("text"), allowTopLevel: true);
				if ((object)nexaDirMarker != null)
				{
					found[m.Long("id")] = nexaDirMarker;
				}
			}
		}
	}

	public async Task<IReadOnlyList<CloudFolder>> ListSavedFoldersAsync(bool force = false)
	{
		long savedChat = await SavedMessagesChatAsync();
		IReadOnlyList<CloudFolder> groups = await ListFoldersAsync(force);
		List<CloudFile> files = (await ScanChatRawAsync(savedChat, null, force, null)).Item1;
		List<(long, NexaDirMarker)> source = await SavedMarkersAsync(force);
		return (from x in SavedFolders.Build(files.Select((CloudFile f) => f.Metadata.VirtualPath), source.Select(((long MessageId, NexaDirMarker Marker) m) => m.Marker), groups.Select((CloudFolder g) => g.Name))
			select new CloudFolder(savedChat, x.Name, x.Name, x.Accent ?? "MINT", x.Accent != null, Saved: true)).ToList();
	}

	public async Task<IReadOnlyList<CloudFolder>> ListAllFoldersAsync(bool force = false)
	{
		IReadOnlyList<CloudFolder> groups = await ListFoldersAsync(force);
		IReadOnlyList<CloudFolder> readOnlyList = await ListSavedFoldersAsync(force);
		IReadOnlyList<CloudFolder> readOnlyList2 = groups;
		IReadOnlyList<CloudFolder> readOnlyList3 = readOnlyList;
		int num = 0;
		CloudFolder[] array = new CloudFolder[readOnlyList2.Count + readOnlyList3.Count];
		foreach (CloudFolder item in readOnlyList2)
		{
			array[num] = item;
			num++;
		}
		foreach (CloudFolder item2 in readOnlyList3)
		{
			array[num] = item2;
			num++;
		}
		return new _003C_003Ez__ReadOnlyArray<CloudFolder>(array);
	}

	private async Task<CloudFolder?> FindSavedFolderAsync(string name, bool force = false)
	{
		return (await ListSavedFoldersAsync(force)).FirstOrDefault((CloudFolder f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	private static JsonObject MarkerContent(string text)
	{
		return new JsonObject
		{
			["@type"] = "inputMessageText",
			["text"] = new JsonObject
			{
				["@type"] = "formattedText",
				["text"] = text
			},
			["link_preview_options"] = new JsonObject
			{
				["@type"] = "linkPreviewOptions",
				["is_disabled"] = true
			},
			["clear_draft"] = false
		};
	}

	private async Task PostSavedMarkerAsync(string path, string? accent)
	{
		long num = await SavedMessagesChatAsync();
		NexaDirMarker nexaDirMarker = new NexaDirMarker(Guid.NewGuid().ToString(), PathUtil.Normalize(path), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), accent);
		await Td.SendAsync(new JsonObject
		{
			["@type"] = "sendMessage",
			["chat_id"] = num,
			["input_message_content"] = MarkerContent(nexaDirMarker.ToText())
		});
		_savedMarkers = null;
	}

	private async Task EditSavedMarkerAsync(long messageId, NexaDirMarker marker)
	{
		TdClient td = Td;
		JsonObject jsonObject = new JsonObject { ["@type"] = "editMessageText" };
		JsonObject jsonObject2 = jsonObject;
		jsonObject2["chat_id"] = await SavedMessagesChatAsync();
		jsonObject["message_id"] = messageId;
		jsonObject["input_message_content"] = MarkerContent(marker.ToText());
		await td.SendAsync(jsonObject);
		_savedMarkers = null;
	}

	private async Task CreateSavedFolderAsync(string name, string accent)
	{
		if ((object)(await FindSavedFolderAsync(name, force: true)) == null)
		{
			await PostSavedMarkerAsync("/" + name, FolderProtocol.NormalizeAccent(accent));
		}
	}

	private async Task RenameSavedFolderAsync(CloudFolder folder, string newName)
	{
		bool flag = (object)(await FindFolderAsync(newName, force: true)) != null;
		if (!flag)
		{
			flag = (await ListSavedFoldersAsync(force: true)).Any((CloudFolder f) => f.Name.Equals(newName, StringComparison.OrdinalIgnoreCase) && f.Name != folder.Name);
		}
		if (flag)
		{
			throw new CloudException("A folder named \"" + newName + "\" already exists.");
		}
		long savedChat = await SavedMessagesChatAsync();
		List<CloudFile> item = (await ScanChatRawAsync(savedChat, null, force: true, null)).Item1;
		foreach (CloudFile item4 in item.Where((CloudFile f) => SavedFolders.IsStrictlyUnder(f.Metadata.VirtualPath, folder.Name)))
		{
			await EditCaptionAsync(savedChat, item4.MessageId, item4.Metadata with
			{
				VirtualPath = SavedFolders.Rebase(item4.Metadata.VirtualPath, folder.Name, newName)
			});
		}
		List<(long, NexaDirMarker)> source = await SavedMarkersAsync(force: true);
		bool hadOwn = false;
		foreach (var item5 in source.Where(((long MessageId, NexaDirMarker Marker) m) => SavedFolders.IsAtOrUnder(m.Marker.VirtualPath, folder.Name)))
		{
			long item2 = item5.Item1;
			NexaDirMarker item3 = item5.Item2;
			hadOwn |= item3.VirtualPath.Equals("/" + folder.Name, StringComparison.Ordinal);
			await EditSavedMarkerAsync(item2, item3 with
			{
				VirtualPath = SavedFolders.Rebase(item3.VirtualPath, folder.Name, newName)
			});
		}
		if (!hadOwn)
		{
			await PostSavedMarkerAsync("/" + newName, folder.AccentFromDescription ? folder.Accent : null);
		}
		_scanCache.TryRemove(savedChat, out (DateTimeOffset, List<CloudFile>, bool) _);
		_savedMarkers = null;
		lock (_virtualFolders)
		{
			_virtualFolders.RemoveWhere((string p) => PathUtil.IsUnder(p, folder.Path));
		}
	}

	private async Task SetSavedFolderAccentAsync(CloudFolder folder, string accent)
	{
		string normalized = FolderProtocol.NormalizeAccent(accent);
		List<(long, NexaDirMarker)> list = (await SavedMarkersAsync(force: true)).Where(((long MessageId, NexaDirMarker Marker) m) => m.Marker.VirtualPath.Equals("/" + folder.Name, StringComparison.Ordinal)).ToList();
		if (list.Count == 0)
		{
			await PostSavedMarkerAsync("/" + folder.Name, normalized);
			return;
		}
		foreach (var (messageId, nexaDirMarker) in list)
		{
			await EditSavedMarkerAsync(messageId, nexaDirMarker with
			{
				Accent = normalized
			});
		}
	}

	private async Task DeleteSavedFolderAsync(CloudFolder folder)
	{
		long savedChat = await SavedMessagesChatAsync();
		List<CloudFile> item = (await ScanChatRawAsync(savedChat, null, force: true, null)).Item1;
		IEnumerable<long> first = from f in item
			where SavedFolders.IsStrictlyUnder(f.Metadata.VirtualPath, folder.Name)
			select f.MessageId;
		List<long> list = first.Concat((await SavedMarkersAsync(force: true)).Where(((long MessageId, NexaDirMarker Marker) m) => SavedFolders.IsAtOrUnder(m.Marker.VirtualPath, folder.Name)).Select(((long MessageId, NexaDirMarker Marker) m) => m.MessageId)).ToList();
		if (list.Count > 0)
		{
			await DeleteMessagesAsync(savedChat, list);
		}
		_savedMarkers = null;
		lock (_virtualFolders)
		{
			_virtualFolders.RemoveWhere((string p) => PathUtil.IsUnder(p, folder.Path));
		}
	}

	public async Task<string> CreateFolderAsync(string parentPath, string name, string accent, bool isPro)
	{
		return (await CreateFolderWithNoticeAsync(parentPath, name, accent, isPro)).Item1;
	}

	public async Task<(string Path, string? Notice)> CreateFolderWithNoticeAsync(string parentPath, string name, string accent, bool isPro)
	{
		string text = PathUtil.ValidateName(name);
		if (text != null)
		{
			throw new CloudException(text);
		}
		name = name.Trim();
		string text2 = PathUtil.Normalize(parentPath);
		string path = PathUtil.Combine(text2, name);
		if (text2 != "/")
		{
			lock (_virtualFolders)
			{
				_virtualFolders.Add(path);
			}
			return (Path: path, Notice: null);
		}
		await _createLock.WaitAsync();
		try
		{
			return await CreateTopFolderLockedAsync(name, path, accent, isPro);
		}
		finally
		{
			_createLock.Release();
		}
	}

	private async Task<(string Path, string? Notice)> CreateTopFolderLockedAsync(string name, string path, string accent, bool isPro)
	{
		bool flag = (object)(await FindFolderAsync(name, force: true)) != null;
		if (!flag)
		{
			flag = (object)(await FindSavedFolderAsync(name, force: true)) != null;
		}
		if (flag)
		{
			throw new CloudException("A folder named \"" + name + "\" already exists.");
		}
		IReadOnlyList<CloudFolder> readOnlyList = await ListFoldersAsync();
		if (!isPro && readOnlyList.Count >= 2)
		{
			throw new CloudException($"The free plan includes {2} folders. Upgrade to Pro for unlimited folders.");
		}
		string normalizedAccent = FolderProtocol.NormalizeAccent(accent);
		if (!isPro && !FolderProtocol.IsFreeAccent(normalizedAccent))
		{
			normalizedAccent = "MINT";
		}
		try
		{
			long num = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "createNewSupergroupChat",
				["title"] = FolderProtocol.FolderTitle(name),
				["is_forum"] = false,
				["is_channel"] = false,
				["description"] = FolderProtocol.NewFolderDescription(normalizedAccent),
				["message_auto_delete_time"] = 0,
				["for_import"] = false
			})).Long("id");
			if (num != 0L)
			{
				_createdFolders[name] = new CloudFolder(num, name, FolderProtocol.FolderTitle(name), normalizedAccent, AccentFromDescription: true);
			}
		}
		catch (TdException ex) when (SavedFolders.IsGroupCreationRefused(ex.Message))
		{
			try
			{
				await CreateSavedFolderAsync(name, normalizedAccent);
			}
			catch (TdException)
			{
				throw new CloudException(ex.FolderFriendly, ex);
			}
			return (Path: path, Notice: "Telegram wouldn't create a new group right now, so this folder was created in your Saved Messages. It works the same.");
		}
		catch (TdException ex3)
		{
			throw new CloudException(ex3.FolderFriendly, ex3);
		}
		_folders = null;
		return (Path: path, Notice: null);
	}

	public async Task RenameFolderAsync(CloudFolder folder, string newName)
	{
		string text = PathUtil.ValidateName(newName);
		if (text != null)
		{
			throw new CloudException(text);
		}
		newName = newName.Trim();
		if (newName == folder.Name)
		{
			return;
		}
		if (folder.Saved)
		{
			await RenameSavedFolderAsync(folder, newName);
			return;
		}
		bool flag = folder.ChatId == 0;
		if (!flag)
		{
			long chatId = folder.ChatId;
			flag = chatId == await SavedMessagesChatAsync();
		}
		if (flag || folder.ChatId > 0)
		{
			throw new CloudException("This folder lives in Saved Messages and can't be renamed as a group.");
		}
		CloudFolder cloudFolder = await FindFolderAsync(newName, force: true);
		if ((object)cloudFolder != null && cloudFolder.ChatId != folder.ChatId)
		{
			throw new CloudException("A folder named \"" + newName + "\" already exists.");
		}
		await Td.SendAsync(new JsonObject
		{
			["@type"] = "setChatTitle",
			["chat_id"] = folder.ChatId,
			["title"] = FolderProtocol.FolderTitle(newName)
		});
		_folders = null;
		ForgetCreated(folder.ChatId);
		_scanCache.TryRemove(folder.ChatId, out (DateTimeOffset, List<CloudFile>, bool) _);
	}

	private void ForgetCreated(long chatId)
	{
		foreach (KeyValuePair<string, CloudFolder> createdFolder in _createdFolders)
		{
			if (createdFolder.Value.ChatId == chatId)
			{
				_createdFolders.TryRemove(createdFolder.Key, out CloudFolder _);
			}
		}
	}

	public async Task SetFolderAccentAsync(CloudFolder folder, string accent)
	{
		if (folder.Saved)
		{
			await SetSavedFolderAccentAsync(folder, accent);
			return;
		}
		bool flag = folder.ChatId == 0;
		if (!flag)
		{
			long chatId = folder.ChatId;
			flag = chatId == await SavedMessagesChatAsync();
		}
		if (flag || folder.ChatId > 0)
		{
			throw new CloudException("That isn't a folder group.");
		}
		long num = (await Td.SendAsync(new JsonObject
		{
			["@type"] = "getChat",
			["chat_id"] = folder.ChatId
		})).Obj("type")?.Long("supergroup_id") ?? 0;
		if (num == 0L)
		{
			throw new CloudException("That isn't a folder group.");
		}
		JsonElement e = await Td.SendAsync(new JsonObject
		{
			["@type"] = "getSupergroupFullInfo",
			["supergroup_id"] = num
		});
		await Td.SendAsync(new JsonObject
		{
			["@type"] = "setChatDescription",
			["chat_id"] = folder.ChatId,
			["description"] = FolderProtocol.WithAccentTag(e.Str("description"), FolderProtocol.NormalizeAccent(accent))
		});
		_folders = null;
	}

	public async Task DeleteFolderAsync(CloudFolder folder)
	{
		if (folder.Saved)
		{
			await DeleteSavedFolderAsync(folder);
			return;
		}
		bool flag = folder.ChatId == 0;
		if (!flag)
		{
			long chatId = folder.ChatId;
			flag = chatId == await SavedMessagesChatAsync();
		}
		if (flag || folder.ChatId > 0)
		{
			throw new CloudException("This folder lives in Saved Messages and can't be deleted as a group.");
		}
		try
		{
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "deleteChat",
				["chat_id"] = folder.ChatId
			});
		}
		catch (TdException)
		{
			if (!(await IsChatGoneAsync(folder.ChatId)))
			{
				throw;
			}
		}
		_folders = null;
		ForgetCreated(folder.ChatId);
		_scanCache.TryRemove(folder.ChatId, out (DateTimeOffset, List<CloudFile>, bool) _);
		lock (_virtualFolders)
		{
			_virtualFolders.RemoveWhere((string p) => PathUtil.IsUnder(p, folder.Path));
		}
	}

	private async Task<bool> IsChatGoneAsync(long chatId)
	{
		_ = 1;
		try
		{
			long num = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getChat",
				["chat_id"] = chatId
			})).Obj("type")?.Long("supergroup_id") ?? 0;
			if (num == 0L)
			{
				return false;
			}
			string text = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getSupergroup",
				["supergroup_id"] = num
			})).Obj("status")?.Type();
			return (text == "chatMemberStatusLeft" || text == "chatMemberStatusBanned") ? true : false;
		}
		catch (TdException)
		{
			return true;
		}
	}

	private async Task<(List<CloudFile> Files, bool Truncated)> ScanChatAsync(long chatId, string? folderName, bool force, Action<List<CloudFile>>? onPage = null)
	{
		var (files, item) = await ScanChatRawAsync(chatId, folderName, force, onPage);
		return (Files: SplitFiles.Group(files), Truncated: item);
	}

	private async Task<(List<CloudFile> Files, bool Truncated)> ScanChatRawAsync(long chatId, string? folderName, bool force, Action<List<CloudFile>>? onPage)
	{
		if (!force && _scanCache.TryGetValue(chatId, out (DateTimeOffset, List<CloudFile>, bool) value) && DateTimeOffset.UtcNow - value.Item1 < ScanCacheTtl)
		{
			return (Files: value.Item2, Truncated: value.Item3);
		}
		Td.SendFireAndForget(new JsonObject
		{
			["@type"] = "openChat",
			["chat_id"] = chatId
		});
		if (!force && _scanCache.TryGetValue(chatId, out var stale) && stale.Files.Count > 0)
		{
			long stopAtMessageId = stale.Files.Max((CloudFile f) => f.MessageId);
			List<CloudFile> list = (from f in (await HistoryPagesAsync(chatId, folderName, 5000, null, stopAtMessageId)).Item1.Concat(stale.Files)
				orderby f.MessageId descending
				select f).DistinctBy((CloudFile f) => f.Metadata.Id).ToList();
			_scanCache[chatId] = (DateTimeOffset.UtcNow, list, stale.Truncated);
			return (Files: list, Truncated: stale.Truncated);
		}
		if (chatId == _savedChatId)
		{
			List<CloudFile> found = await SearchTaggedAsync(chatId, folderName);
			if (found != null)
			{
				List<CloudFile> list2 = (from f in found.Concat((await HistoryPagesAsync(chatId, folderName, 200, null, 0L)).Item1)
					orderby f.MessageId descending
					select f).DistinctBy((CloudFile f) => f.Metadata.Id).ToList();
				_scanCache[chatId] = (DateTimeOffset.UtcNow, list2, false);
				return (Files: list2, Truncated: false);
			}
		}
		(List<CloudFile>, bool) tuple = await HistoryPagesAsync(chatId, folderName, (chatId == _savedChatId) ? 5000 : 60000, onPage, 0L);
		List<CloudFile> item = tuple.Item1;
		bool item2 = tuple.Item2;
		List<CloudFile> list3 = item.OrderByDescending((CloudFile f) => f.MessageId).DistinctBy((CloudFile f) => f.Metadata.Id).ToList();
		_scanCache[chatId] = (DateTimeOffset.UtcNow, list3, item2);
		return (Files: list3, Truncated: item2);
	}

	private async Task<List<CloudFile>?> SearchTaggedAsync(long chatId, string? folderName)
	{
		List<CloudFile> collected = new List<CloudFile>();
		long from = 0L;
		try
		{
			for (int page = 0; page < 1000; page++)
			{
				JsonElement e = await Td.SendAsync(new JsonObject
				{
					["@type"] = "searchChatMessages",
					["chat_id"] = chatId,
					["query"] = "#NEXAFILE",
					["from_message_id"] = from,
					["offset"] = 0,
					["limit"] = 100
				}).WaitAsync(TimeSpan.FromSeconds(30L));
				List<JsonElement> list = e.Arr("messages").ToList();
				foreach (JsonElement item in list)
				{
					CloudFile cloudFile = ParseMessage(item, folderName);
					if ((object)cloudFile != null)
					{
						collected.Add(cloudFile);
					}
				}
				long num = e.Long("next_from_message_id");
				if (list.Count == 0 || num == 0L || num == from)
				{
					break;
				}
				from = num;
			}
			return collected;
		}
		catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
		{
			return (collected.Count > 0) ? collected : null;
		}
	}

	private async Task<(List<CloudFile> Files, bool Truncated)> HistoryPagesAsync(long chatId, string? folderName, int maxMessages, Action<List<CloudFile>>? onPage = null, long stopAtMessageId = 0L)
	{
		List<CloudFile> collected = new List<CloudFile>();
		long fromMessageId = 0L;
		int scanned = 0;
		bool truncated = false;
		int emptyRetries = 0;
		while (true)
		{
			if (scanned >= maxMessages)
			{
				truncated = true;
				break;
			}
			List<JsonElement> list = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getChatHistory",
				["chat_id"] = chatId,
				["from_message_id"] = fromMessageId,
				["offset"] = 0,
				["limit"] = 100,
				["only_local"] = false
			}).WaitAsync(TimeSpan.FromSeconds(30L))).Arr("messages").ToList();
			if (list.Count == 0)
			{
				if (fromMessageId != 0L || emptyRetries++ >= 1)
				{
					break;
				}
				await Task.Delay(400);
				continue;
			}
			bool flag = false;
			foreach (JsonElement item in list)
			{
				scanned++;
				if (stopAtMessageId != 0L && item.Long("id") <= stopAtMessageId)
				{
					flag = true;
					break;
				}
				CloudFile cloudFile = ParseMessage(item, folderName);
				if ((object)cloudFile != null)
				{
					collected.Add(cloudFile);
				}
			}
			if (flag)
			{
				break;
			}
			onPage?.Invoke(collected);
			long num = list[list.Count - 1].Long("id");
			if (num == fromMessageId)
			{
				break;
			}
			fromMessageId = num;
		}
		return (Files: collected, Truncated: truncated);
	}

	private static CloudFile? ParseMessage(JsonElement message, string? folderName)
	{
		JsonElement? jsonElement = message.Obj("content");
		if (!jsonElement.HasValue)
		{
			return null;
		}
		JsonElement value = jsonElement.Value;
		JsonElement? jsonElement2 = null;
		string text = null;
		string text2 = null;
		JsonElement? jsonElement3 = null;
		byte[] array = null;
		switch (value.Type())
		{
		case "messageDocument":
		{
			JsonElement? jsonElement5 = value.Obj("document");
			jsonElement2 = jsonElement5?.Obj("document");
			text = jsonElement5?.Str("file_name");
			text2 = jsonElement5?.Str("mime_type");
			jsonElement3 = jsonElement5?.Obj("thumbnail")?.Obj("file");
			array = jsonElement5?.Obj("minithumbnail")?.Bytes("data");
			break;
		}
		case "messageVideo":
		{
			JsonElement? jsonElement6 = value.Obj("video");
			jsonElement2 = jsonElement6?.Obj("video");
			text = jsonElement6?.Str("file_name");
			text2 = jsonElement6?.Str("mime_type");
			jsonElement3 = jsonElement6?.Obj("thumbnail")?.Obj("file");
			array = jsonElement6?.Obj("minithumbnail")?.Bytes("data");
			break;
		}
		case "messageAudio":
		{
			JsonElement? jsonElement7 = value.Obj("audio");
			jsonElement2 = jsonElement7?.Obj("audio");
			text = jsonElement7?.Str("file_name");
			text2 = jsonElement7?.Str("mime_type");
			jsonElement3 = jsonElement7?.Obj("album_cover_thumbnail")?.Obj("file");
			array = jsonElement7?.Obj("album_cover_minithumbnail")?.Bytes("data");
			break;
		}
		case "messagePhoto":
		{
			JsonElement? jsonElement4 = value.Obj("photo");
			List<JsonElement> source = jsonElement4?.Arr("sizes").ToList() ?? new List<JsonElement>();
			JsonElement e = source.OrderByDescending((JsonElement s) => s.Long("width") * s.Long("height")).FirstOrDefault();
			jsonElement2 = ((e.ValueKind == JsonValueKind.Object) ? e.Obj("photo") : ((JsonElement?)null));
			text2 = "image/jpeg";
			JsonElement e2 = (from s in source
				where s.Int("width") >= 160
				orderby s.Long("width") * s.Long("height")
				select s).FirstOrDefault();
			if (e2.ValueKind == JsonValueKind.Object)
			{
				jsonElement3 = e2.Obj("photo");
			}
			array = jsonElement4?.Obj("minithumbnail")?.Bytes("data");
			break;
		}
		default:
			return null;
		}
		NexaFileMetadata nexaFileMetadata = NexaFileMetadata.Parse(value.Obj("caption")?.Str("text"));
		if ((object)nexaFileMetadata == null || !jsonElement2.HasValue)
		{
			return null;
		}
		TdFile tdFile = TdFile.From(jsonElement2.Value);
		object obj;
		if (jsonElement3.HasValue)
		{
			JsonElement valueOrDefault = jsonElement3.GetValueOrDefault();
			obj = TdFile.From(valueOrDefault);
		}
		else
		{
			obj = null;
		}
		TdFile tdFile2 = (TdFile)obj;
		string virtualPath = ReRoot(nexaFileMetadata.VirtualPath, folderName);
		long chatId = message.Long("chat_id");
		long messageId = message.Long("id");
		int id = tdFile.Id;
		string? remoteUniqueId = tdFile.RemoteUniqueId;
		long totalSize = tdFile.TotalSize;
		string fileName = (string.IsNullOrEmpty(text) ? PathUtil.NameOf(nexaFileMetadata.VirtualPath) : text);
		string mimeType = (string.IsNullOrEmpty(text2) ? null : text2);
		DateTimeOffset date = DateTimeOffset.FromUnixTimeSeconds(message.Long("date"));
		string localPath = ((tdFile.IsDownloadingCompleted && tdFile.LocalPath.Length > 0) ? tdFile.LocalPath : null);
		int? thumbnailFileId = tdFile2?.Id;
		object thumbnailPath;
		if ((object)tdFile2 != null && tdFile2.IsDownloadingCompleted)
		{
			string localPath2 = tdFile2.LocalPath;
			if (localPath2 != null && localPath2.Length > 0)
			{
				thumbnailPath = tdFile2.LocalPath;
				goto IL_0615;
			}
		}
		thumbnailPath = null;
		goto IL_0615;
		IL_0615:
		return new CloudFile(nexaFileMetadata, virtualPath, chatId, messageId, id, remoteUniqueId, totalSize, fileName, mimeType, date, localPath, thumbnailFileId, (string?)thumbnailPath, array);
	}

	public static string ReRoot(string captionPath, string? folderName)
	{
		string text = PathUtil.Normalize(captionPath);
		if (folderName == null)
		{
			return text;
		}
		string[] array = text.Trim('/').Split('/');
		if (array.Length <= 1)
		{
			return "/" + folderName + "/" + array[^1];
		}
		array[0] = folderName;
		return "/" + string.Join('/', array);
	}

	public async Task<FolderListing> ListAsync(string path, bool force = false, Action<FolderListing>? partial = null)
	{
		string normalized = PathUtil.Normalize(path);
		long savedChat = await SavedMessagesChatAsync();
		IReadOnlyList<CloudFolder> folders = await ListFoldersAsync(force);
		if (normalized == "/")
		{
			partial?.Invoke(BuildListing(normalized, folders, null, new List<CloudFile>(), truncated: false, 0L));
		}
		string top = PathUtil.TopLevelOf(normalized);
		CloudFolder group = ((top == null) ? null : folders.FirstOrDefault((CloudFolder f) => f.Name.Equals(top, StringComparison.OrdinalIgnoreCase)));
		DateTimeOffset lastReport = DateTimeOffset.MinValue;
		List<CloudFile> savedSoFar = new List<CloudFile>();
		List<CloudFile> groupSoFar = new List<CloudFile>();
		object reportLock = new object();
		Task<(List<CloudFile> Files, bool Truncated)> task = ScanChatAsync(savedChat, null, force, (List<CloudFile> page) =>
		{
			Report(page, fromSaved: true);
		});
		List<CloudFolder> twins = (((object)group == null) ? new List<CloudFolder>() : folders.Where((CloudFolder f) => f.ChatId != group.ChatId && f.Name.Equals(group.Name, StringComparison.OrdinalIgnoreCase)).ToList());
		Task<(List<CloudFile> Files, bool Truncated)> groupTask = (((object)group == null) ? Task.FromResult((new List<CloudFile>(), false)) : ScanGroupAndTwinsAsync(group, twins, force, (List<CloudFile> page) =>
		{
			Report(page, fromSaved: false);
		}));
		(List<CloudFile> Files, bool Truncated) saved = await task;
		(List<CloudFile> Files, bool Truncated) g = await groupTask;
		List<NexaDirMarker> savedMarkers;
		try
		{
			savedMarkers = (await SavedMarkersAsync(force)).Select(((long MessageId, NexaDirMarker Marker) m) => m.Marker).ToList();
		}
		catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
		{
			savedMarkers = new List<NexaDirMarker>();
		}
		TelegramCloud telegramCloud = this;
		string normalized2 = normalized;
		IReadOnlyList<CloudFolder> folders2 = folders;
		CloudFolder cloudFolder = group;
		List<CloudFile> item = saved.Files;
		List<CloudFile> item2 = g.Files;
		List<CloudFile> list = new List<CloudFile>(item.Count + item2.Count);
		list.AddRange(item);
		list.AddRange(item2);
		FolderListing folderListing = telegramCloud.BuildListing(normalized2, folders2, cloudFolder, list, saved.Truncated || g.Truncated, savedChat, savedMarkers);
		PrefetchThumbnails(folderListing.Files);
		return folderListing;
		void Report(List<CloudFile> page, bool fromSaved)
		{
			if (partial != null)
			{
				FolderListing obj;
				lock (reportLock)
				{
					if (fromSaved)
					{
						savedSoFar = page.ToList();
					}
					else
					{
						groupSoFar = page.ToList();
					}
					if (DateTimeOffset.UtcNow - lastReport < TimeSpan.FromMilliseconds(400L))
					{
						return;
					}
					lastReport = DateTimeOffset.UtcNow;
					TelegramCloud telegramCloud2 = this;
					string normalized3 = normalized;
					IReadOnlyList<CloudFolder> folders3 = folders;
					CloudFolder cloudFolder2 = group;
					List<CloudFile> list2 = savedSoFar;
					List<CloudFile> list3 = groupSoFar;
					int num = list2.Count + list3.Count;
					List<CloudFile> list4 = new List<CloudFile>(num);
					CollectionsMarshal.SetCount(list4, num);
					Span<CloudFile> span = CollectionsMarshal.AsSpan(list4);
					int num2 = 0;
					Span<CloudFile> span2 = CollectionsMarshal.AsSpan(list2);
					span2.CopyTo(span.Slice(num2, span2.Length));
					num2 += span2.Length;
					Span<CloudFile> span3 = CollectionsMarshal.AsSpan(list3);
					span3.CopyTo(span.Slice(num2, span3.Length));
					num2 += span3.Length;
					obj = telegramCloud2.BuildListing(normalized3, folders3, cloudFolder2, list4, truncated: false, 0L);
				}
				partial(obj);
			}
		}
	}

	private async Task<(List<CloudFile> Files, bool Truncated)> ScanGroupAndTwinsAsync(CloudFolder group, List<CloudFolder> twins, bool force, Action<List<CloudFile>> onPage)
	{
		(List<CloudFile>, bool) result = await ScanChatAsync(group.ChatId, group.Name, force, onPage);
		if (twins.Count == 0)
		{
			return result;
		}
		List<CloudFile> files = new List<CloudFile>(result.Item1);
		bool truncated = result.Item2;
		foreach (CloudFolder twin in twins)
		{
			try
			{
				(List<CloudFile>, bool) tuple = await ScanChatAsync(twin.ChatId, group.Name, force);
				files.AddRange(tuple.Item1);
				truncated |= tuple.Item2;
			}
			catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
			{
			}
		}
		return (Files: files, Truncated: truncated);
	}

	private FolderListing BuildListing(string normalized, IReadOnlyList<CloudFolder> folders, CloudFolder? group, List<CloudFile> sources, bool truncated, long savedChat = 0L, IReadOnlyList<NexaDirMarker>? savedMarkers = null)
	{
		List<CloudFile> list = SplitFiles.Group(sources);
		List<CloudFile> source = list.Where((CloudFile f) => f.Parent.Equals(normalized, StringComparison.Ordinal)).ToList();
		Dictionary<string, int> dictionary = FolderCounts.ByChild(list, normalized);
		List<CloudFolderEntry> list2 = new List<CloudFolderEntry>();
		string key;
		int value;
		if (normalized == "/")
		{
			foreach (CloudFolder item3 in folders.DistinctBy((CloudFolder f) => f.Name, StringComparer.OrdinalIgnoreCase))
			{
				list2.Add(new CloudFolderEntry(item3.Name, item3.Path, item3.Accent, item3, -1));
			}
			foreach (var item4 in SavedFolders.Build(from f in sources
				where savedChat != 0L && f.ChatId == savedChat
				select f.Metadata.VirtualPath, savedMarkers ?? Array.Empty<NexaDirMarker>(), folders.Select((CloudFolder f) => f.Name)))
			{
				string item = item4.Name;
				string item2 = item4.Accent;
				CloudFolder cloudFolder = ((savedChat == 0L) ? null : new CloudFolder(savedChat, item, item, item2 ?? "MINT", item2 != null, Saved: true));
				list2.Add(new CloudFolderEntry(item, "/" + item, item2 ?? "MINT", cloudFolder, dictionary.GetValueOrDefault(item)));
			}
			foreach (KeyValuePair<string, int> item5 in dictionary)
			{
				item5.Deconstruct(out key, out value);
				string name = key;
				int fileCount = value;
				if (!list2.Any((CloudFolderEntry e) => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
				{
					list2.Add(new CloudFolderEntry(name, "/" + name, "MINT", null, fileCount));
				}
			}
		}
		else
		{
			string accent = group?.Accent ?? "MINT";
			lock (_virtualFolders)
			{
				foreach (string item6 in _virtualFolders.Where((string v) => PathUtil.ParentOf(v) == normalized))
				{
					dictionary.TryAdd(PathUtil.NameOf(item6), 0);
				}
			}
			if ((object)group == null && savedMarkers != null)
			{
				string top = PathUtil.TopLevelOf(normalized);
				if (top != null)
				{
					string text = savedMarkers.FirstOrDefault((NexaDirMarker m) => m.VirtualPath.Equals("/" + top, StringComparison.Ordinal))?.Accent;
					if (text != null)
					{
						accent = text;
					}
				}
				foreach (NexaDirMarker savedMarker in savedMarkers)
				{
					string text2 = PathUtil.Normalize(savedMarker.VirtualPath);
					if (text2 != normalized && PathUtil.IsUnder(text2, normalized))
					{
						dictionary.TryAdd(text2.Substring(normalized.Length + 1).Split('/')[0], 0);
					}
				}
			}
			foreach (KeyValuePair<string, int> item7 in dictionary.OrderBy((KeyValuePair<string, int> k) => k.Key, StringComparer.CurrentCultureIgnoreCase))
			{
				item7.Deconstruct(out key, out value);
				string name2 = key;
				int fileCount2 = value;
				list2.Add(new CloudFolderEntry(name2, PathUtil.Combine(normalized, name2), accent, null, fileCount2));
			}
		}
		List<CloudFile> files = (from f in source.DistinctBy((CloudFile f) => f.Metadata.Id)
			orderby f.Date descending
			select f).ToList();
		return new FolderListing(normalized, list2, files, truncated);
	}

	public async Task<IReadOnlyList<CloudFile>> ListStarredAsync(bool force = false)
	{
		return (from f in await ListEverythingAsync(force)
			where f.IsStarred
			orderby f.Metadata.StarredAt descending
			select f).ToList();
	}

	public async Task<IReadOnlyList<CloudFile>> ListEverythingAsync(bool force = false, Action<IReadOnlyList<CloudFile>, int, int>? progress = null)
	{
		long savedChat = await SavedMessagesChatAsync();
		IReadOnlyList<CloudFolder> readOnlyList = await ListFoldersAsync(force);
		SemaphoreSlim gate = new SemaphoreSlim(4);
		ConcurrentBag<CloudFile> done;
		int finished;
		int total;
		try
		{
			done = new ConcurrentBag<CloudFile>();
			finished = 0;
			total = readOnlyList.Count + 1;
			List<Task<(List<CloudFile>, bool)>> list = new List<Task<(List<CloudFile>, bool)>>();
			list.Add(Throttled(savedChat, null));
			list.AddRange(readOnlyList.Select((CloudFolder f) => Throttled(f.ChatId, f.Name)));
			List<CloudFile> list2 = (await Task.WhenAll(list)).SelectMany(((List<CloudFile> Files, bool Truncated) r) => r.Files).DistinctBy((CloudFile f) => f.Metadata.Id).ToList();
			PrefetchThumbnails(list2.OrderByDescending((CloudFile f) => f.Date));
			return list2;
		}
		finally
		{
			if (gate != null)
			{
				((IDisposable)gate).Dispose();
			}
		}
		async Task<(List<CloudFile> Files, bool Truncated)> Throttled(long chat, string? name)
		{
			await gate.WaitAsync();
			try
			{
				(List<CloudFile>, bool) result = await ScanChatAsync(chat, name, force);
				foreach (CloudFile item in result.Item1)
				{
					done.Add(item);
				}
				int arg = Interlocked.Increment(ref finished);
				progress?.Invoke(done.DistinctBy((CloudFile f) => f.Metadata.Id).ToList(), arg, total);
				return result;
			}
			catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
			{
				Interlocked.Increment(ref finished);
				return (Files: new List<CloudFile>(), Truncated: false);
			}
			finally
			{
				gate.Release();
			}
		}
	}

	// Ask TDLib for a single thumbnail.  PrefetchThumbnails only covers the first
	// 120 files of a listing, so anything scrolled into view later never got its
	// real thumbnail and stayed on the tiny minithumbnail.  EnsureThumbnail calls
	// this for the tile that is actually on screen; completion arrives as updateFile
	// and raises ThumbnailReady, which the pages hand back to the tile.
	public void RequestThumbnail(int thumbnailFileId)
	{
		if (_thumbWanted.TryAdd(thumbnailFileId, 0))
		{
			Td.SendFireAndForget(new JsonObject
			{
				["@type"] = "downloadFile",
				["file_id"] = thumbnailFileId,
				["priority"] = 8,
				["offset"] = 0,
				["limit"] = 0,
				["synchronous"] = false
			});
		}
	}

	private void PrefetchThumbnails(IEnumerable<CloudFile> files)
	{
		foreach (int item in (from f in files
			where f.ThumbnailPath == null && f.ThumbnailFileId.HasValue
			select f.ThumbnailFileId.Value).Distinct().Take(120))
		{
			RequestThumbnail(item);
		}
	}

	private async Task<(long ChatId, string Folder)> TargetChatAsync(string folder, bool isPro)
	{
		string normalized = PathUtil.Normalize(folder);
		string top = PathUtil.TopLevelOf(normalized);
		if (top == null)
		{
			return (ChatId: await SavedMessagesChatAsync(), Folder: "/");
		}
		CloudFolder cloudFolder = await FindFolderAsync(top);
		if ((object)cloudFolder == null)
		{
			cloudFolder = await FindFolderAsync(top, force: true);
		}
		CloudFolder group = cloudFolder;
		bool flag = (object)group == null;
		CloudFolder savedFolder = default;
		if (flag)
		{
			savedFolder = await FindSavedFolderAsync(top);
			flag = (object)savedFolder != null;
		}
		if (flag)
		{
			return SavedTarget(savedFolder);
		}
		if ((object)group == null)
		{
			string notice = null;
			CloudException failure = null;
			try
			{
				notice = (await CreateFolderWithNoticeAsync("/", top, "MINT", isPro)).Item2;
			}
			catch (CloudException ex)
			{
				failure = ex;
			}
			if (failure != null)
			{
				group = await FindFolderAsync(top, force: true);
				flag = (object)group == null;
				CloudFolder otherSaved = default;
				if (flag)
				{
					otherSaved = await FindSavedFolderAsync(top, force: true);
					flag = (object)otherSaved != null;
				}
				if (flag)
				{
					return SavedTarget(otherSaved);
				}
				if ((object)group == null)
				{
					throw failure;
				}
			}
			if (notice != null)
			{
				cloudFolder = await FindSavedFolderAsync(top, force: true);
				if ((object)cloudFolder == null)
				{
					cloudFolder = new CloudFolder(await SavedMessagesChatAsync(), top, top, "MINT", AccentFromDescription: false, Saved: true);
				}
				return SavedTarget(cloudFolder);
			}
			for (int i = 0; i < 10; i++)
			{
				if ((object)group != null)
				{
					break;
				}
				group = await FindFolderAsync(top, force: true);
				if ((object)group == null)
				{
					await Task.Delay(300);
				}
			}
			if ((object)group == null)
			{
				throw new CloudException("Couldn't create the folder \"" + top + "\".");
			}
		}
		string[] array = normalized.Trim('/').Split('/');
		array[0] = group.Name;
		return (ChatId: group.ChatId, Folder: "/" + string.Join('/', array));
		(long, string) SavedTarget(CloudFolder f)
		{
			string[] array2 = normalized.Trim('/').Split('/');
			array2[0] = f.Name;
			return (f.ChatId, "/" + string.Join('/', array2));
		}
	}

	public static string? ChecksumPrefix(string filePath)
	{
		try
		{
			using FileStream source = File.OpenRead(filePath);
			return Convert.ToHexStringLower(SHA256.HashData(source)).Substring(0, 16);
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public async Task<UploadResult> UploadAsync(string localPath, string folder, bool isPro, IProgress<TransferProgress>? progress = null, string? displayName = null, CancellationToken ct = default(CancellationToken))
	{
		FileInfo info = new FileInfo(localPath);
		if (!info.Exists)
		{
			throw new CloudException("\"" + info.Name + "\" no longer exists.");
		}
		string name = displayName ?? info.Name;
		(long, string) tuple = await TargetChatAsync(folder, isPro);
		long chatId = tuple.Item1;
		string effectiveFolder = tuple.Item2;
		long maxBytes = await MaxUploadBytesAsync();
		bool needsSplit = maxBytes > 0 && info.Length > maxBytes;
		string checksum = await Task.Run(() => ChecksumPrefix(localPath), ct);
		string text = PathUtil.TopLevelOf(effectiveFolder);
		List<CloudFile> item = (await ScanChatAsync(chatId, (chatId == _savedChatId) ? null : text, force: false)).Item1;
		CloudFile cloudFile = item.Where((CloudFile o) => o.IsComplete).FirstOrDefault((CloudFile o) => o.Parent == effectiveFolder && ((checksum == null || o.Metadata.ChecksumPrefix == null) ? (o.FileName == name && o.SizeBytes == info.Length) : (o.Metadata.ChecksumPrefix == checksum)));
		if ((object)cloudFile != null)
		{
			return new UploadResult(UploadOutcome.SkippedDuplicate, cloudFile.VirtualPath, cloudFile.MessageId, cloudFile.SizeBytes, cloudFile.Metadata.Id);
		}
		string virtualPath = PathUtil.Combine(effectiveFolder, name);
		if (needsSplit)
		{
			return await UploadSplitAsync(info, chatId, effectiveFolder, name, virtualPath, checksum, maxBytes, item, progress, ct);
		}
		string objectId = Guid.NewGuid().ToString();
		string caption = NexaFileMetadata.BuildCaption(objectId, virtualPath, checksum, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
		(string Path, int Width, int Height)? thumb = await Task.Run(() => MakeUploadThumbnail(info.FullName), ct);
		JsonElement e;
		try
		{
			e = await Td.SendAsync(new JsonObject
			{
				["@type"] = "sendMessage",
				["chat_id"] = chatId,
				["input_message_content"] = DocumentContent(info.FullName, caption, thumb)
			}, ct);
		}
		catch
		{
			if (thumb.HasValue)
			{
				TryDeleteFile(thumb.GetValueOrDefault().Path);
			}
			throw;
		}
		long provisionalId = e.Long("id");
		int fileId = (e.Obj("content")?.Obj("document")?.Obj("document")?.Int("id")).GetValueOrDefault();
		if (fileId != 0 && progress != null)
		{
			_fileWatchers[fileId] = (TdFile f) =>
			{
				progress.Report(new TransferProgress(f.UploadedSize, (f.TotalSize > 0) ? f.TotalSize : info.Length));
			};
		}
		try
		{
			JsonElement e2 = await WaitForSendAsync(provisionalId).WaitAsync(ct);
			if (e2.Type() == "updateMessageSendFailed")
			{
				JsonElement? jsonElement = e2.Obj("error");
				throw new CloudException("Telegram couldn't store \"" + name + "\": " + jsonElement?.Str("message"));
			}
			progress?.Report(new TransferProgress(info.Length, info.Length));
			_scanCache.TryRemove(chatId, out (DateTimeOffset, List<CloudFile>, bool) _);
			lock (_virtualFolders)
			{
				_virtualFolders.Remove(effectiveFolder);
			}
			JsonElement? jsonElement2 = e2.Obj("message")?.Obj("content")?.Obj("document")?.Obj("document");
			long num;
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault = jsonElement2.GetValueOrDefault();
				num = TdFile.From(valueOrDefault).TotalSize;
			}
			else
			{
				num = -1L;
			}
			long storedBytes = num;
			return new UploadResult(UploadOutcome.Uploaded, virtualPath, e2.Obj("message")?.Long("id") ?? provisionalId, storedBytes, objectId);
		}
		catch (OperationCanceledException)
		{
			Td.SendFireAndForget(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = chatId,
				["message_ids"] = new JsonArray((JsonNode)provisionalId),
				["revoke"] = true
			});
			throw;
		}
		finally
		{
			_sendWaiters.TryRemove(provisionalId, out TaskCompletionSource<JsonElement> _);
			if (fileId != 0)
			{
				_fileWatchers.TryRemove(fileId, out Action<TdFile> _);
			}
			if (thumb.HasValue)
			{
				TryDeleteFile(thumb.GetValueOrDefault().Path);
			}
		}
	}

	private async Task<UploadResult> UploadSplitAsync(FileInfo info, long chatId, string folder, string name, string virtualPath, string? checksum, long maxBytes, IReadOnlyList<CloudFile> existing, IProgress<TransferProgress>? progress, CancellationToken ct)
	{
		long total = info.Length;
		long partSize = SplitFiles.PartSize(maxBytes);
		int count = SplitFiles.PartCount(total, partSize);
		if (count > 999)
		{
			throw new CloudException($"\"{name}\" is too large to upload (the most is {FormatBytes(partSize * 999)}).");
		}
		CloudFile cloudFile = ((checksum == null) ? null : existing.FirstOrDefault((CloudFile o) => o.IsSplit && !o.IsComplete && o.VirtualPath == virtualPath && o.Metadata.ChecksumPrefix == checksum && o.SizeBytes == total));
		CloudFile reusable = (((object)cloudFile != null && cloudFile.ExpectedParts == count && cloudFile.Parts.All((CloudFile p) => p.SizeBytes == SplitFiles.SizeOfPart(p.Metadata.PartIndex.Value, total, partSize))) ? cloudFile : null);
		if ((object)cloudFile != null && (object)reusable == null)
		{
			await DeleteMessagesAsync(chatId, cloudFile.Parts.Select((CloudFile p) => p.MessageId));
		}
		string groupId = reusable?.Metadata.Id ?? SplitFiles.NewGroupId();
		Dictionary<int, CloudFile> already = reusable?.Parts.ToDictionary((CloudFile p) => p.Metadata.PartIndex.Value) ?? new Dictionary<int, CloudFile>();
		List<long> sent = already.Values.Select((CloudFile p) => p.MessageId).ToList();
		long stored = already.Values.Sum((CloudFile p) => p.SizeBytes);
		long firstMessageId = (already.TryGetValue(1, out var value) ? value.MessageId : 0);
		string staging = Path.Combine(Path.GetTempPath(), "Clawgram", "split", groupId);
		long done = 0L;
		try
		{
			Directory.CreateDirectory(staging);
			for (int index = 1; index <= count; index++)
			{
				ct.ThrowIfCancellationRequested();
				long size = SplitFiles.SizeOfPart(index, total, partSize);
				if (already.ContainsKey(index))
				{
					done += size;
					progress?.Report(new TransferProgress(done, total));
					continue;
				}
				long num = FreeSpace(staging);
				if (num >= 0 && num < size + 67108864)
				{
					throw new CloudException($"Not enough disk space to upload \"{name}\": each part needs {FormatBytes(size + 67108864)} free on the drive with your temp folder, but only {FormatBytes(num)} is free.");
				}
				string partFile = Path.Combine(staging, SafeFileName(name + NexaFileMetadata.PartSuffix(index)));
				try
				{
					await CopyRangeAsync(info.FullName, partFile, (index - 1) * partSize, size, ct);
					if (new FileInfo(partFile).Length != size)
					{
						throw new CloudException($"Couldn't prepare part {index} of \"{name}\".");
					}
					string id = Guid.NewGuid().ToString();
					string virtualPath2 = virtualPath + NexaFileMetadata.PartSuffix(index);
					long uploadedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
					string groupId2 = groupId;
					int? partIndex = index;
					int? partCount = count;
					long? totalSize = total;
					string groupChecksum = checksum;
					string caption = new NexaFileMetadata(id, virtualPath2, null, uploadedAt, 1, null, null, groupId2, partIndex, partCount, totalSize, groupChecksum).ToCaptionWithinLimit();
					long baseDone = done;
					var (num2, num3) = await SendDocumentAndWaitAsync(chatId, partFile, caption, $"part {index} of {count} of \"{name}\"", (long uploaded) =>
					{
						progress?.Report(new TransferProgress(baseDone + Math.Min(uploaded, size), total));
					}, ct);
					sent.Add(num2);
					if (index == 1)
					{
						firstMessageId = num2;
					}
					stored += ((num3 >= 0) ? num3 : 0);
				}
				finally
				{
					TryDeleteFile(partFile);
				}
				done += size;
				progress?.Report(new TransferProgress(done, total));
			}
		}
		catch (OperationCanceledException)
		{
			if (sent.Count > 0)
			{
				DeleteMessagesAsync(chatId, sent).ContinueWith((Task _) =>
				{
				}, TaskScheduler.Default);
			}
			throw;
		}
		finally
		{
			_scanCache.TryRemove(chatId, out (DateTimeOffset, List<CloudFile>, bool) _);
			try
			{
				if (Directory.Exists(staging))
				{
					Directory.Delete(staging, recursive: true);
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
		lock (_virtualFolders)
		{
			_virtualFolders.Remove(folder);
		}
		progress?.Report(new TransferProgress(total, total));
		return new UploadResult(UploadOutcome.Uploaded, virtualPath, firstMessageId, stored, groupId);
	}

	private async Task<(long MessageId, long StoredBytes)> SendDocumentAndWaitAsync(long chatId, string path, string caption, string what, Action<long>? onUploaded, CancellationToken ct)
	{
		JsonElement sent = await Td.SendAsync(new JsonObject
		{
			["@type"] = "sendMessage",
			["chat_id"] = chatId,
			["input_message_content"] = DocumentContent(path, caption)
		}, ct);
		long provisionalId = sent.Long("id");
		int fileId = (sent.Obj("content")?.Obj("document")?.Obj("document")?.Int("id")).GetValueOrDefault();
		if (fileId != 0 && onUploaded != null)
		{
			_fileWatchers[fileId] = (TdFile f) =>
			{
				onUploaded(f.UploadedSize);
			};
		}
		try
		{
			JsonElement e;
			if (!sent.Obj("sending_state").HasValue)
			{
				e = default;
			}
			else
			{
				e = await WaitForSendAsync(provisionalId).WaitAsync(ct);
				if (e.Type() == "updateMessageSendFailed")
				{
					throw new CloudException("Telegram couldn't store " + what + ": " + e.Obj("error")?.Str("message"));
				}
			}
			JsonElement? jsonElement = ((e.ValueKind == JsonValueKind.Object) ? e.Obj("message") : new JsonElement?(sent));
			JsonElement? jsonElement2 = jsonElement?.Obj("content")?.Obj("document")?.Obj("document");
			long item = jsonElement?.Long("id") ?? provisionalId;
			long item2;
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault = jsonElement2.GetValueOrDefault();
				item2 = TdFile.From(valueOrDefault).TotalSize;
			}
			else
			{
				item2 = -1L;
			}
			return (MessageId: item, StoredBytes: item2);
		}
		catch (OperationCanceledException)
		{
			Td.SendFireAndForget(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = chatId,
				["message_ids"] = new JsonArray((JsonNode)provisionalId),
				["revoke"] = true
			});
			throw;
		}
		finally
		{
			_sendWaiters.TryRemove(provisionalId, out TaskCompletionSource<JsonElement> _);
			if (fileId != 0)
			{
				_fileWatchers.TryRemove(fileId, out Action<TdFile> _);
			}
		}
	}

	private static async Task CopyRangeAsync(string source, string destination, long offset, long length, CancellationToken ct)
	{
		await using FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576, useAsync: true);
		await using FileStream dst = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.Read, 1048576, useAsync: true);
		src.Seek(offset, SeekOrigin.Begin);
		byte[] buffer = new byte[1048576];
		long remaining = length;
		while (remaining > 0)
		{
			int read = await src.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);
			if (read == 0)
			{
				break;
			}
			await dst.WriteAsync(buffer.AsMemory(0, read), ct);
			remaining -= read;
		}
	}

	private static long FreeSpace(string path)
	{
		try
		{
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(path));
			return string.IsNullOrEmpty(pathRoot) ? (-1) : new DriveInfo(pathRoot).AvailableFreeSpace;
		}
		catch (Exception ex) when ((ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) ? true : false)
		{
			return -1L;
		}
	}

	private static string SafeFileName(string name)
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

	private async Task DeleteMessagesAsync(long chatId, IEnumerable<long> messageIds)
	{
		foreach (long[] item in messageIds.Distinct().Chunk(100))
		{
			JsonArray jsonArray = new JsonArray();
			long[] array = item;
			foreach (long value in array)
			{
				jsonArray.Add(value);
			}
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = chatId,
				["message_ids"] = jsonArray,
				["revoke"] = true
			});
		}
		_scanCache.TryRemove(chatId, out (DateTimeOffset, List<CloudFile>, bool) _);
	}

	public static JsonObject DocumentContent(string localPath, string caption, (string Path, int Width, int Height)? thumbnail = null)
	{
		JsonObject jsonObject = new JsonObject
		{
			["@type"] = "inputDocument",
			["document"] = new JsonObject
			{
				["@type"] = "inputFileLocal",
				["path"] = localPath
			},
			["disable_content_type_detection"] = true
		};
		if (thumbnail.HasValue)
		{
			(string, int, int) valueOrDefault = thumbnail.GetValueOrDefault();
			jsonObject["thumbnail"] = new JsonObject
			{
				["@type"] = "inputThumbnail",
				["thumbnail"] = new JsonObject
				{
					["@type"] = "inputFileLocal",
					["path"] = valueOrDefault.Item1
				},
				["width"] = valueOrDefault.Item2,
				["height"] = valueOrDefault.Item3
			};
		}
		return new JsonObject
		{
			["@type"] = "inputMessageDocument",
			["document"] = jsonObject,
			["caption"] = new JsonObject
			{
				["@type"] = "formattedText",
				["text"] = caption
			}
		};
	}

	private static (string Path, int Width, int Height)? MakeUploadThumbnail(string localPath)
	{
		string text = Path.Combine(Path.GetTempPath(), "Clawgram", "upthumb-" + Guid.NewGuid().ToString("N") + ".jpg");
		try
		{
			(int, int)? tuple = ImageThumbs.TryWriteUploadThumbnail(localPath, text);
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault = tuple.GetValueOrDefault();
				return (text, valueOrDefault.Item1, valueOrDefault.Item2);
			}
		}
		catch (Exception)
		{
		}
		TryDeleteFile(text);
		return null;
	}

	private static void TryDeleteFile(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private async Task<long> MaxUploadBytesAsync()
	{
		if (_maxUpload >= 0)
		{
			return _maxUpload;
		}
		try
		{
			_maxUpload = ((await Td.SendAsync(new JsonObject { ["@type"] = "getMe" })).Bool("is_premium") ? 4194304000u : 2097152000);
		}
		catch (TdException)
		{
			_maxUpload = 0L;
		}
		return _maxUpload;
	}

	public async Task<(string Path, bool WasLocal)> DownloadForThumbnailAsync(CloudFile file, CancellationToken ct)
	{
		if (file.IsSplit)
		{
			throw new CloudException("\"" + file.FileName + "\" has no preview.");
		}
		string localPath = file.LocalPath;
		if (localPath != null && File.Exists(localPath))
		{
			return (Path: localPath, WasLocal: true);
		}
		TdFile tdFile = TdFile.From(await Td.SendAsync(new JsonObject
		{
			["@type"] = "getFile",
			["file_id"] = file.FileId
		}, ct));
		if (tdFile.IsDownloadingCompleted && tdFile.LocalPath.Length > 0 && File.Exists(tdFile.LocalPath))
		{
			return (Path: tdFile.LocalPath, WasLocal: true);
		}
		using (ct.Register(() =>
		{
			if (!_userDownloads.ContainsKey(file.FileId))
			{
				Td.SendFireAndForget(new JsonObject
				{
					["@type"] = "cancelDownloadFile",
					["file_id"] = file.FileId,
					["only_if_pending"] = false
				});
			}
		}))
		{
			JsonElement f = await Td.SendAsync(new JsonObject
			{
				["@type"] = "downloadFile",
				["file_id"] = file.FileId,
				["priority"] = 1,
				["offset"] = 0,
				["limit"] = 0,
				["synchronous"] = true
			}, ct);
			ct.ThrowIfCancellationRequested();
			TdFile tdFile2 = TdFile.From(f);
			if (!tdFile2.IsDownloadingCompleted || tdFile2.LocalPath.Length == 0)
			{
				throw new CloudException("\"" + file.FileName + "\" didn't finish downloading.");
			}
			return (Path: tdFile2.LocalPath, WasLocal: false);
		}
	}

	public void ReleaseThumbnailSource(CloudFile file)
	{
		if (!file.IsSplit && !_userDownloads.ContainsKey(file.FileId))
		{
			Td.SendFireAndForget(new JsonObject
			{
				["@type"] = "deleteFile",
				["file_id"] = file.FileId
			});
		}
	}

	public async Task<string> DownloadAsync(CloudFile file, IProgress<TransferProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (file.IsSplit)
		{
			return await DownloadJoinedAsync(file, progress, ct);
		}
		_userDownloads.AddOrUpdate(file.FileId, 1, (int _, int n) => n + 1);
		try
		{
			return await DownloadCoreAsync(file, progress, ct);
		}
		finally
		{
			Task.Delay(TimeSpan.FromMinutes(10L)).ContinueWith((Task _t) =>
			{
				if (_userDownloads.AddOrUpdate(file.FileId, 0, (int _, int n) => n - 1) <= 0)
				{
					_userDownloads.TryRemove(file.FileId, out var _);
				}
			}, TaskScheduler.Default);
		}
	}

	private async Task<string> DownloadCoreAsync(CloudFile file, IProgress<TransferProgress>? progress, CancellationToken ct)
	{
		string localPath = file.LocalPath;
		if (localPath != null && File.Exists(localPath))
		{
			return localPath;
		}
		if (progress != null)
		{
			_fileWatchers[file.FileId] = (TdFile tdFile2) =>
			{
				progress.Report(new TransferProgress(tdFile2.DownloadedSize, (tdFile2.TotalSize > 0) ? tdFile2.TotalSize : file.SizeBytes));
			};
		}
		try
		{
			using (ct.Register(() =>
			{
				Td.SendFireAndForget(new JsonObject
				{
					["@type"] = "cancelDownloadFile",
					["file_id"] = file.FileId,
					["only_if_pending"] = false
				});
			}))
			{
				JsonElement f = await Td.SendAsync(new JsonObject
				{
					["@type"] = "downloadFile",
					["file_id"] = file.FileId,
					["priority"] = 32,
					["offset"] = 0,
					["limit"] = 0,
					["synchronous"] = true
				}, ct);
				ct.ThrowIfCancellationRequested();
				TdFile tdFile = TdFile.From(f);
				if (!tdFile.IsDownloadingCompleted || tdFile.LocalPath.Length == 0)
				{
					throw new CloudException("\"" + file.FileName + "\" didn't finish downloading.");
				}
				progress?.Report(new TransferProgress(tdFile.TotalSize, tdFile.TotalSize));
				return tdFile.LocalPath;
			}
		}
		finally
		{
			_fileWatchers.TryRemove(file.FileId, out Action<TdFile> _);
		}
	}

	public async Task SaveAsAsync(CloudFile file, string destination, IProgress<TransferProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (file.IsSplit)
		{
			string workDir = Path.GetDirectoryName(Path.GetFullPath(destination)) ?? Path.GetTempPath();
			await JoinPartsAsync(file, destination, workDir, progress, ct);
			return;
		}
		await using FileStream src = File.OpenRead(await DownloadAsync(file, progress, ct));
		await using FileStream dst = File.Create(destination);
		await src.CopyToAsync(dst, ct);
	}

	private async Task<string> DownloadJoinedAsync(CloudFile file, IProgress<TransferProgress>? progress, CancellationToken ct)
	{
		string text = Path.Combine(Path.GetTempPath(), "Clawgram", "joined");
		string text2 = Path.Combine(text, SafeFileName(file.Metadata.Id));
		string output = Path.Combine(text2, SafeFileName(file.FileName));
		if (File.Exists(output) && new FileInfo(output).Length == file.SizeBytes)
		{
			return output;
		}
		Directory.CreateDirectory(text);
		foreach (string item in Directory.EnumerateDirectories(text))
		{
			if (!string.Equals(Path.GetFullPath(item), Path.GetFullPath(text2), StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					Directory.Delete(item, recursive: true);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
		Directory.CreateDirectory(text2);
		await JoinPartsAsync(file, output, text2, progress, ct);
		return output;
	}

	private async Task JoinPartsAsync(CloudFile file, string destination, string workDir, IProgress<TransferProgress>? progress, CancellationToken ct)
	{
		if (!file.IsComplete)
		{
			int value = SplitFiles.FirstMissingPart(file);
			throw new CloudException($"Part {value} of {file.ExpectedParts} of \"{file.FileName}\" is missing from Telegram, so it can't be downloaded.");
		}
		long total = file.SizeBytes;
		long num = file.Parts.Max((CloudFile p) => p.SizeBytes);
		long num2 = FreeSpace(workDir);
		if (num2 >= 0 && num2 < total + num)
		{
			throw new CloudException($"Not enough disk space to download \"{file.FileName}\": it needs {FormatBytes(total + num)} free, but only {FormatBytes(num2)} is free.");
		}
		string joining = destination + ".joining";
		TryDeleteFile(joining);
		long done = 0L;
		try
		{
			await using (FileStream sink = new FileStream(joining, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true))
			{
				foreach (CloudFile part in file.Parts)
				{
					ct.ThrowIfCancellationRequested();
					long baseDone = done;
					InlineProgress progress2 = ((progress == null) ? null : new InlineProgress((TransferProgress p) =>
					{
						progress.Report(new TransferProgress(baseDone + Math.Min(p.Transferred, part.SizeBytes), total));
					}));
					await using (FileStream piece = new FileStream(await DownloadCoreAsync(part, progress2, ct), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576, useAsync: true))
					{
						await piece.CopyToAsync(sink, 1048576, ct);
						done += piece.Length;
					}
					progress?.Report(new TransferProgress(done, total));
					Td.SendFireAndForget(new JsonObject
					{
						["@type"] = "deleteFile",
						["file_id"] = part.FileId
					});
				}
			}
			long length = new FileInfo(joining).Length;
			if (length != total)
			{
				throw new CloudException($"\"{file.FileName}\" didn't join correctly ({FormatBytes(length)} of {FormatBytes(total)}).");
			}
			File.Move(joining, destination, overwrite: true);
		}
		finally
		{
			TryDeleteFile(joining);
		}
	}

	private async Task EditCaptionAsync(long chatId, long messageId, NexaFileMetadata metadata)
	{
		await Td.SendAsync(new JsonObject
		{
			["@type"] = "editMessageCaption",
			["chat_id"] = chatId,
			["message_id"] = messageId,
			["caption"] = new JsonObject
			{
				["@type"] = "formattedText",
				["text"] = metadata.ToCaptionWithinLimit()
			},
			["show_caption_above_media"] = false
		});
		_scanCache.TryRemove(chatId, out (DateTimeOffset, List<CloudFile>, bool) _);
	}

	public async Task RenameFileAsync(CloudFile file, string newName)
	{
		string text = PathUtil.ValidateName(newName);
		if (text != null)
		{
			throw new CloudException(text);
		}
		string newLogicalPath = PathUtil.Combine(file.Parent, newName.Trim());
		foreach (var (cloudFile, metadata) in CaptionTargets(file, newLogicalPath, file.Metadata.StarredAt))
		{
			await EditCaptionAsync(cloudFile.ChatId, cloudFile.MessageId, metadata);
		}
	}

	public async Task SetStarredAsync(CloudFile file, bool starred)
	{
		long? starredAt = (starred ? new long?(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : ((long?)null));
		foreach (var (cloudFile, metadata) in CaptionTargets(file, file.VirtualPath, starredAt))
		{
			await EditCaptionAsync(cloudFile.ChatId, cloudFile.MessageId, metadata);
		}
	}

	public static List<(CloudFile Message, NexaFileMetadata Metadata)> CaptionTargets(CloudFile file, string newLogicalPath, long? starredAt)
	{
		if (!file.IsSplit)
		{
			int num = 1;
			List<(CloudFile, NexaFileMetadata)> list = new List<(CloudFile, NexaFileMetadata)>(num);
			CollectionsMarshal.SetCount(list, num);
			CollectionsMarshal.AsSpan(list)[0] = (file, file.Metadata with
			{
				VirtualPath = newLogicalPath,
				StarredAt = starredAt
			});
			return list;
		}
		return file.Parts.Select((CloudFile part) => (part: part, part.Metadata with
		{
			VirtualPath = newLogicalPath + NexaFileMetadata.PartSuffix(part.Metadata.PartIndex.Value),
			StarredAt = starredAt
		})).ToList();
	}

	public async Task DeleteFilesAsync(IEnumerable<CloudFile> files)
	{
		foreach (IGrouping<long, CloudFile> item in from f in files.SelectMany((CloudFile f) => f.Messages)
			group f by f.ChatId)
		{
			await DeleteMessagesAsync(item.Key, item.Select((CloudFile f) => f.MessageId));
		}
	}

	public async Task MoveFilesAsync(IEnumerable<CloudFile> files, string destinationFolder, bool isPro)
	{
		(long, string) tuple = await TargetChatAsync(destinationFolder, isPro);
		long destChat = tuple.Item1;
		string destFolder = tuple.Item2;
		IEnumerable<(CloudFile, NexaFileMetadata, string)> enumerable = files.SelectMany((CloudFile f) => from t in CaptionTargets(f, PathUtil.Combine(destFolder, PathUtil.NameOf(f.VirtualPath)), f.Metadata.StarredAt)
			select (File: t.Message, Updated: t.Metadata, Name: f.FileName));
		(DateTimeOffset, List<CloudFile>, bool) value2;
		foreach (var (file, updated, displayName) in enumerable)
		{
			if (file.ChatId == destChat)
			{
				await EditCaptionAsync(file.ChatId, file.MessageId, updated);
				continue;
			}
			JsonElement e = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "forwardMessages",
				["chat_id"] = destChat,
				["from_chat_id"] = file.ChatId,
				["message_ids"] = new JsonArray((JsonNode)file.MessageId),
				["send_copy"] = true,
				["remove_caption"] = true
			})).Arr("messages").FirstOrDefault();
			if (e.ValueKind != JsonValueKind.Object)
			{
				throw new CloudException("Telegram refused to copy \"" + displayName + "\".");
			}
			long copyId = e.Long("id");
			if (e.Obj("sending_state").HasValue)
			{
				JsonElement e2;
				try
				{
					e2 = await WaitForSendAsync(copyId).WaitAsync(TimeSpan.FromMinutes(2L));
				}
				catch (TimeoutException)
				{
					_sendWaiters.TryRemove(copyId, out TaskCompletionSource<JsonElement> _);
					throw new CloudException("Moving \"" + displayName + "\" timed out.");
				}
				if (e2.Type() == "updateMessageSendFailed")
				{
					throw new CloudException("Telegram refused to copy \"" + displayName + "\".");
				}
				copyId = e2.Obj("message")?.Long("id") ?? copyId;
			}
			await EditCaptionAsync(destChat, copyId, updated);
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = file.ChatId,
				["message_ids"] = new JsonArray((JsonNode)file.MessageId),
				["revoke"] = true
			});
			_scanCache.TryRemove(file.ChatId, out value2);
		}
		_scanCache.TryRemove(destChat, out value2);
	}

	public async Task<IReadOnlyList<string>> AllFolderPathsAsync()
	{
		IReadOnlyList<CloudFile> everything = await ListEverythingAsync();
		SortedSet<string> set = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase) { "/" };
		foreach (CloudFolder item2 in await ListFoldersAsync())
		{
			set.Add(item2.Path);
		}
		try
		{
			foreach (var item3 in await SavedMarkersAsync(force: false))
			{
				NexaDirMarker item = item3.Item2;
				set.Add(PathUtil.Normalize(item.VirtualPath));
			}
		}
		catch (Exception ex) when ((ex is TdException || ex is TimeoutException) ? true : false)
		{
		}
		foreach (CloudFile item4 in everything)
		{
			string text = item4.Parent;
			while (text != "/")
			{
				set.Add(text);
				text = PathUtil.ParentOf(text);
			}
		}
		lock (_virtualFolders)
		{
			foreach (string virtualFolder in _virtualFolders)
			{
				set.Add(virtualFolder);
			}
		}
		return set.ToList();
	}

	public static string FormatBytes(long bytes)
	{
		string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
		double num = bytes;
		int num2 = 0;
		while (num >= 1024.0 && num2 < array.Length - 1)
		{
			num /= 1024.0;
			num2++;
		}
		if (num2 == 0)
		{
			return $"{bytes} B";
		}
		return $"{num:0.#} {array[num2]}";
	}
}
