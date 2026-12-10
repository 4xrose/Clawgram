using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Cloud;
using Clawgram.Core.Td;

namespace Clawgram.Core.Vault;

public sealed class VaultChannel
{
	private const int Page = 100;

	private const int MaxMessages = 50000;

	private const int MaxScan = 500;

	private readonly TelegramSession _session;

	private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _waiters = new ConcurrentDictionary<long, TaskCompletionSource<JsonElement>>();

	private readonly Dictionary<long, JsonElement> _early = new Dictionary<long, JsonElement>();

	private readonly object _lock = new object();

	private readonly ConcurrentDictionary<int, Action<TdFile>> _watchers = new ConcurrentDictionary<int, Action<TdFile>>();

	private TdClient Td => _session.Client;

	public VaultChannel(TelegramSession session)
	{
		_session = session;
		_session.RawUpdate += OnUpdate;
		_session.FileUpdated += (TdFile f) =>
		{
			if (_watchers.TryGetValue(f.Id, out Action<TdFile> value))
			{
				value(f);
			}
		};
	}

	private void OnUpdate(JsonElement u)
	{
		string text = u.Type();
		if (text != "updateMessageSendSucceeded" && text != "updateMessageSendFailed")
		{
			return;
		}
		long key = u.Long("old_message_id");
		lock (_lock)
		{
			if (_waiters.TryRemove(key, out TaskCompletionSource<JsonElement> value))
			{
				value.TrySetResult(u.Clone());
				return;
			}
			_early[key] = u.Clone();
			if (_early.Count > 500)
			{
				_early.Clear();
			}
		}
	}

	public async Task<long?> FindAsync(CancellationToken ct = default(CancellationToken))
	{
		long known = VaultChatRegistry.ChatId;
		bool flag = known != 0;
		if (flag)
		{
			flag = await IsOwnVaultChannelAsync(known);
		}
		if (flag)
		{
			return known;
		}
		List<long> ids = new List<long>();
		string[] array = new string[2] { "chatListMain", "chatListArchive" };
		foreach (string list in array)
		{
			for (int j = 0; j < 5; j++)
			{
				try
				{
					await Td.SendAsync(new JsonObject
					{
						["@type"] = "loadChats",
						["chat_list"] = new JsonObject { ["@type"] = list },
						["limit"] = 100
					}, ct);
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
						["limit"] = 500
					}, ct)).Arr("chat_ids")
					select x.GetInt64());
			}
			catch (TdException)
			{
			}
		}
		List<(long Id, string Title)> candidates = new List<(long, string)>();
		foreach (long id in ids.Distinct())
		{
			try
			{
				JsonElement e = await Td.SendAsync(new JsonObject
				{
					["@type"] = "getChat",
					["chat_id"] = id
				}, ct);
				JsonElement? jsonElement = e.Obj("type");
				if (jsonElement?.Type() == "chatTypeSupergroup" && jsonElement.Value.Bool("is_channel"))
				{
					candidates.Add((id, e.Str("title")));
				}
			}
			catch (TdException)
			{
			}
		}
		foreach (var (id, _) in candidates.OrderByDescending(((long Id, string Title) c) => c.Title == "Clawgram Vault"))
		{
			if (await IsOwnVaultChannelAsync(id))
			{
				VaultChatRegistry.Remember(id);
				return id;
			}
		}
		return null;
	}

	private async Task<bool> IsOwnVaultChannelAsync(long chatId)
	{
		_ = 2;
		try
		{
			JsonElement? jsonElement = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getChat",
				["chat_id"] = chatId
			})).Obj("type");
			if (jsonElement?.Type() != "chatTypeSupergroup" || !jsonElement.Value.Bool("is_channel"))
			{
				return false;
			}
			long sgId = jsonElement.Value.Long("supergroup_id");
			if ((await Td.SendAsync(new JsonObject
			{
				["@type"] = "getSupergroup",
				["supergroup_id"] = sgId
			})).Obj("status")?.Type() != "chatMemberStatusCreator")
			{
				return false;
			}
			return VaultChannelRules.IsVaultAbout((await Td.SendAsync(new JsonObject
			{
				["@type"] = "getSupergroupFullInfo",
				["supergroup_id"] = sgId
			})).Str("description"));
		}
		catch (TdException)
		{
			return false;
		}
	}

	public async Task<long> CreateAsync()
	{
		long chatId = (await Td.SendAsync(new JsonObject
		{
			["@type"] = "createNewSupergroupChat",
			["title"] = "Clawgram Vault",
			["is_forum"] = false,
			["is_channel"] = true,
			["description"] = "#CLAWGRAMVAULT v1\nEnd-to-end encrypted Clawgram Private Vault. Do not post here or edit this text.",
			["message_auto_delete_time"] = 0,
			["for_import"] = false
		})).Long("id");
		VaultChatRegistry.Remember(chatId);
		await HideAsync(chatId);
		return chatId;
	}

	private async Task HideAsync(long chatId)
	{
		try
		{
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "setChatNotificationSettings",
				["chat_id"] = chatId,
				["notification_settings"] = new JsonObject
				{
					["@type"] = "chatNotificationSettings",
					["use_default_mute_for"] = false,
					["mute_for"] = int.MaxValue,
					["use_default_sound"] = true,
					["sound_id"] = 0,
					["use_default_show_preview"] = false,
					["show_preview"] = false,
					["use_default_mute_stories"] = true,
					["mute_stories"] = false,
					["use_default_story_sound"] = true,
					["story_sound_id"] = 0,
					["use_default_show_story_poster"] = true,
					["show_story_poster"] = false,
					["use_default_disable_pinned_message_notifications"] = false,
					["disable_pinned_message_notifications"] = true,
					["use_default_disable_mention_notifications"] = true,
					["disable_mention_notifications"] = false
				}
			});
		}
		catch (TdException)
		{
		}
		try
		{
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "addChatToList",
				["chat_id"] = chatId,
				["chat_list"] = new JsonObject { ["@type"] = "chatListArchive" }
			});
		}
		catch (TdException)
		{
		}
	}

	public static VaultRawMessage? ToRaw(JsonElement m)
	{
		JsonElement? jsonElement = m.Obj("content");
		if (!jsonElement.HasValue)
		{
			return null;
		}
		string text = jsonElement.Value.Type();
		if (!(text == "messageText"))
		{
			if (text == "messageDocument")
			{
				JsonElement? jsonElement2 = jsonElement.Value.Obj("document");
				VaultRawDocument document = null;
				JsonElement? jsonElement3 = jsonElement2?.Obj("document");
				if (jsonElement3.HasValue)
				{
					JsonElement valueOrDefault = jsonElement3.GetValueOrDefault();
					TdFile tdFile = TdFile.From(valueOrDefault);
					document = new VaultRawDocument(tdFile.Id, tdFile.TotalSize, jsonElement2.Value.Str("file_name"), (tdFile.IsDownloadingCompleted && tdFile.LocalPath.Length > 0) ? tdFile.LocalPath : null);
				}
				return new VaultRawMessage(m.Long("id"), m.Long("date"), m.Bool("is_pinned"), jsonElement.Value.Obj("caption")?.Str("text") ?? "", document);
			}
			return null;
		}
		return new VaultRawMessage(m.Long("id"), m.Long("date"), m.Bool("is_pinned"), jsonElement.Value.Obj("text")?.Str("text") ?? "", null);
	}

	public async Task<List<VaultRawMessage>> ListAllAsync(long chatId, Action<int>? onBatch = null, CancellationToken ct = default(CancellationToken))
	{
		Td.SendFireAndForget(new JsonObject
		{
			["@type"] = "openChat",
			["chat_id"] = chatId
		});
		List<VaultRawMessage> output = new List<VaultRawMessage>();
		long from = 0L;
		int empty = 0;
		while (output.Count < 50000)
		{
			ct.ThrowIfCancellationRequested();
			List<JsonElement> list = (await Td.SendAsync(new JsonObject
			{
				["@type"] = "getChatHistory",
				["chat_id"] = chatId,
				["from_message_id"] = from,
				["offset"] = 0,
				["limit"] = 100,
				["only_local"] = false
			}, ct)).Arr("messages").ToList();
			if (list.Count == 0)
			{
				int num = empty + 1;
				empty = num;
				if (num >= 3 || from != 0L)
				{
					break;
				}
				await Task.Delay(300, ct);
				continue;
			}
			foreach (JsonElement item in list)
			{
				VaultRawMessage vaultRawMessage = ToRaw(item);
				if ((object)vaultRawMessage != null)
				{
					output.Add(vaultRawMessage);
				}
			}
			onBatch?.Invoke(output.Count);
			long num2 = list[list.Count - 1].Long("id");
			if (num2 == from)
			{
				break;
			}
			from = num2;
		}
		return output;
	}

	public async Task<VaultRawMessage?> PinnedAsync(long chatId)
	{
		try
		{
			return ToRaw(await Td.SendAsync(new JsonObject
			{
				["@type"] = "getChatPinnedMessage",
				["chat_id"] = chatId
			}));
		}
		catch (TdException)
		{
			return null;
		}
	}

	private static JsonObject Formatted(string text)
	{
		return new JsonObject
		{
			["@type"] = "formattedText",
			["text"] = text
		};
	}

	private static JsonObject TextContent(string text)
	{
		return new JsonObject
		{
			["@type"] = "inputMessageText",
			["text"] = Formatted(text),
			["link_preview_options"] = new JsonObject
			{
				["@type"] = "linkPreviewOptions",
				["is_disabled"] = true
			},
			["clear_draft"] = false
		};
	}

	public Task<(long MessageId, long StoredSize, int FileId)> SendTextAsync(long chatId, string text, CancellationToken ct = default(CancellationToken))
	{
		return SendAndAwaitAsync(chatId, TextContent(text), null, ct);
	}

	public Task<(long MessageId, long StoredSize, int FileId)> SendDocumentAsync(long chatId, string localPath, string caption, Action<long, long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		return SendAndAwaitAsync(chatId, TelegramCloud.DocumentContent(localPath, caption), onProgress, ct);
	}

	private async Task<(long, long, int)> SendAndAwaitAsync(long chatId, JsonObject content, Action<long, long>? onProgress, CancellationToken ct)
	{
		JsonElement e = await Td.SendAsync(new JsonObject
		{
			["@type"] = "sendMessage",
			["chat_id"] = chatId,
			["input_message_content"] = content
		}, ct);
		long provisional = e.Long("id");
		int fileId = (e.Obj("content")?.Obj("document")?.Obj("document")?.Int("id")).GetValueOrDefault();
		if (fileId != 0 && onProgress != null)
		{
			_watchers[fileId] = (TdFile f) =>
			{
				onProgress(f.UploadedSize, f.TotalSize);
			};
		}
		Task<JsonElement> task;
		lock (_lock)
		{
			if (_early.Remove(provisional, out var value))
			{
				task = Task.FromResult(value);
			}
			else
			{
				TaskCompletionSource<JsonElement> taskCompletionSource = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
				_waiters[provisional] = taskCompletionSource;
				task = taskCompletionSource.Task;
			}
		}
		try
		{
			JsonElement e2 = await task.WaitAsync(ct);
			if (e2.Type() == "updateMessageSendFailed")
			{
				string text = e2.Obj("error")?.Str("message") ?? "";
				throw new VaultException((text.Contains("TOO_BIG", StringComparison.OrdinalIgnoreCase) || text.Contains("too big", StringComparison.OrdinalIgnoreCase)) ? "That file is bigger than Telegram allows for your account." : ("Telegram refused the upload" + ((text.Length > 0) ? (": " + text) : ".")));
			}
			JsonElement? jsonElement = e2.Obj("message");
			JsonElement? jsonElement2 = jsonElement?.Obj("content")?.Obj("document")?.Obj("document");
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
			long item = num;
			int num2;
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement2.GetValueOrDefault();
				num2 = TdFile.From(valueOrDefault2).Id;
			}
			else
			{
				num2 = 0;
			}
			int item2 = num2;
			return (jsonElement?.Long("id") ?? provisional, item, item2);
		}
		catch (OperationCanceledException)
		{
			Td.SendFireAndForget(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = chatId,
				["message_ids"] = new JsonArray((JsonNode)provisional),
				["revoke"] = true
			});
			throw;
		}
		finally
		{
			_waiters.TryRemove(provisional, out TaskCompletionSource<JsonElement> _);
			if (fileId != 0)
			{
				_watchers.TryRemove(fileId, out Action<TdFile> _);
			}
		}
	}

	public Task PinAsync(long chatId, long messageId)
	{
		return Td.SendAsync(new JsonObject
		{
			["@type"] = "pinChatMessage",
			["chat_id"] = chatId,
			["message_id"] = messageId,
			["disable_notification"] = true,
			["only_for_self"] = false
		});
	}

	public Task EditTextAsync(long chatId, long messageId, string text)
	{
		return Td.SendAsync(new JsonObject
		{
			["@type"] = "editMessageText",
			["chat_id"] = chatId,
			["message_id"] = messageId,
			["input_message_content"] = TextContent(text)
		});
	}

	public Task EditCaptionAsync(long chatId, long messageId, string caption)
	{
		return Td.SendAsync(new JsonObject
		{
			["@type"] = "editMessageCaption",
			["chat_id"] = chatId,
			["message_id"] = messageId,
			["caption"] = Formatted(caption),
			["show_caption_above_media"] = false
		});
	}

	public async Task DeleteAsync(long chatId, IEnumerable<long> messageIds)
	{
		foreach (long[] item in messageIds.Distinct().Chunk(100))
		{
			await Td.SendAsync(new JsonObject
			{
				["@type"] = "deleteMessages",
				["chat_id"] = chatId,
				["message_ids"] = new JsonArray(((IEnumerable<long>)item).Select((Func<long, JsonNode>)((long id) => id)).ToArray()),
				["revoke"] = true
			});
		}
	}

	public async Task<string> DownloadAsync(int fileId, Action<long, long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		if (onProgress != null)
		{
			_watchers[fileId] = (TdFile tdFile2) =>
			{
				onProgress(tdFile2.DownloadedSize, tdFile2.TotalSize);
			};
		}
		try
		{
			using (ct.Register(() =>
			{
				Td.SendFireAndForget(new JsonObject
				{
					["@type"] = "cancelDownloadFile",
					["file_id"] = fileId,
					["only_if_pending"] = false
				});
			}))
			{
				JsonElement f = await Td.SendAsync(new JsonObject
				{
					["@type"] = "downloadFile",
					["file_id"] = fileId,
					["priority"] = 32,
					["offset"] = 0,
					["limit"] = 0,
					["synchronous"] = true
				}, ct);
				ct.ThrowIfCancellationRequested();
				TdFile tdFile = TdFile.From(f);
				if (!tdFile.IsDownloadingCompleted || tdFile.LocalPath.Length == 0)
				{
					throw new VaultException("The encrypted file didn't finish downloading.");
				}
				return tdFile.LocalPath;
			}
		}
		finally
		{
			_watchers.TryRemove(fileId, out Action<TdFile> _);
		}
	}

	public async Task<long> MaxUploadBytesAsync()
	{
		try
		{
			return (await Td.SendAsync(new JsonObject { ["@type"] = "getMe" })).Bool("is_premium") ? 4194304000u : 2097152000;
		}
		catch (TdException)
		{
			return 2097152000L;
		}
	}
}