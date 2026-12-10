using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Clawgram.Core.Td;

public sealed class TdClient : IDisposable
{
	private static readonly ConcurrentDictionary<int, TdClient> Clients = new ConcurrentDictionary<int, TdClient>();

	private static readonly object LoopLock = new object();

	private static Thread? _loop;

	private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pending = new ConcurrentDictionary<string, TaskCompletionSource<JsonElement>>();

	private long _nextExtra;

	private volatile bool _closed;

	public int Id { get; }

	public event Action<JsonElement>? Update;

	private TdClient(int id)
	{
		Id = id;
	}

	public static TdClient Create()
	{
		Execute(new JsonObject
		{
			["@type"] = "setLogVerbosityLevel",
			["new_verbosity_level"] = 1
		});
		TdClient tdClient = new TdClient(TdJson.td_create_client_id());
		Clients[tdClient.Id] = tdClient;
		EnsureLoop();
		tdClient.SendFireAndForget(new JsonObject
		{
			["@type"] = "getOption",
			["name"] = "version"
		});
		return tdClient;
	}

	public static JsonElement? Execute(JsonObject request)
	{
		string text = TdJson.Execute(request.ToJsonString());
		if (text == null)
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		return jsonDocument.RootElement.Clone();
	}

	public Task<JsonElement> SendAsync(JsonObject request, CancellationToken ct = default(CancellationToken))
	{
		if (_closed)
		{
			return Task.FromException<JsonElement>(new TdException(500, "Telegram client is closed."));
		}
		string extra = Interlocked.Increment(ref _nextExtra).ToString(CultureInfo.InvariantCulture);
		TaskCompletionSource<JsonElement> taskCompletionSource = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pending[extra] = taskCompletionSource;
		request["@extra"] = extra;
		TdJson.td_send(Id, request.ToJsonString());
		if (ct.CanBeCanceled)
		{
			CancellationTokenRegistration reg = ct.Register(() =>
			{
				if (_pending.TryRemove(extra, out TaskCompletionSource<JsonElement> value))
				{
					value.TrySetCanceled(ct);
				}
			});
			taskCompletionSource.Task.ContinueWith((Task<JsonElement> _) =>
			{
				reg.Dispose();
			}, TaskScheduler.Default);
		}
		return taskCompletionSource.Task;
	}

	public void SendFireAndForget(JsonObject request)
	{
		if (!_closed)
		{
			TdJson.td_send(Id, request.ToJsonString());
		}
	}

	private static void EnsureLoop()
	{
		lock (LoopLock)
		{
			if (_loop == null)
			{
				_loop = new Thread(ReceiveLoop)
				{
					IsBackground = true,
					Name = "TDLib receive"
				};
				_loop.Start();
			}
		}
	}

	private static void ReceiveLoop()
	{
		while (true)
		{
			string text;
			try
			{
				text = TdJson.Receive(1.0);
			}
			catch
			{
				Thread.Sleep(200);
				continue;
			}
			if (text == null)
			{
				continue;
			}
			JsonElement root;
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(text);
				root = jsonDocument.RootElement.Clone();
			}
			catch (JsonException)
			{
				continue;
			}
			if (root.TryGetProperty("@client_id", out var value) && Clients.TryGetValue(value.GetInt32(), out TdClient value2))
			{
				value2.Dispatch(root);
			}
		}
	}

	private void Dispatch(JsonElement root)
	{
		if (root.TryGetProperty("@extra", out var value))
		{
			string text = ((value.ValueKind == JsonValueKind.String) ? value.GetString() : value.GetRawText());
			if (text != null && _pending.TryRemove(text, out TaskCompletionSource<JsonElement> value2))
			{
				if (root.Type() == "error")
				{
					value2.TrySetException(new TdException(root.Int("code"), root.Str("message")));
				}
				else
				{
					value2.TrySetResult(root);
				}
				return;
			}
		}
		if (root.Type() == "updateAuthorizationState" && root.GetProperty("authorization_state").Type() == "authorizationStateClosed")
		{
			_closed = true;
			foreach (TaskCompletionSource<JsonElement> value4 in _pending.Values)
			{
				value4.TrySetException(new TdException(500, "Telegram client closed."));
			}
			_pending.Clear();
		}
		try
		{
			Update?.Invoke(root);
		}
		catch
		{
		}
		if (_closed)
		{
			Clients.TryRemove(Id, out TdClient _);
		}
	}

	public void Dispose()
	{
		if (!_closed)
		{
			SendFireAndForget(new JsonObject { ["@type"] = "close" });
		}
	}
}
