using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Clawgram.Core.Td;

public sealed class TelegramSession : IDisposable
{
	private readonly SessionConfig _config;

	private TdClient? _client;

	public AuthState State { get; private set; } = new AuthState(AuthStep.Starting);

	public TdClient Client => _client ?? throw new InvalidOperationException("Session not started.");

	public bool IsReady => State.Step == AuthStep.Ready;

	public event Action<AuthState>? StateChanged;

	public event Action<TdFile>? FileUpdated;

	public event Action<JsonElement>? RawUpdate;

	public TelegramSession(SessionConfig config)
	{
		_config = config;
	}

	public void Start()
	{
		if (_client == null)
		{
			Directory.CreateDirectory(_config.DatabaseDirectory);
			Directory.CreateDirectory(_config.FilesDirectory);
			_client = TdClient.Create();
			_client.Update += OnUpdate;
		}
	}

	private void OnUpdate(JsonElement update)
	{
		string text = update.Type();
		if (!(text == "updateAuthorizationState"))
		{
			if (text == "updateFile")
			{
				JsonElement? jsonElement = update.Obj("file");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
					FileUpdated?.Invoke(TdFile.From(valueOrDefault));
				}
			}
		}
		else
		{
			HandleAuth(update.GetProperty("authorization_state"));
		}
		RawUpdate?.Invoke(update);
	}

	private void HandleAuth(JsonElement state)
	{
		string text = state.Type();
		if (text == null)
		{
			return;
		}
		AuthState authState;
		switch (text.Length)
		{
		case 34:
		{
			char c = text[22];
			if (c != 'E')
			{
				if (c != 'R' || !(text == "authorizationStateWaitRegistration"))
				{
					return;
				}
				authState = new AuthState(AuthStep.WaitRegistration);
				break;
			}
			if (!(text == "authorizationStateWaitEmailAddress"))
			{
				return;
			}
			goto IL_021e;
		}
		case 37:
			if (text == "authorizationStateWaitTdlibParameters")
			{
				SendParameters();
			}
			return;
		case 33:
			if (!(text == "authorizationStateWaitPhoneNumber"))
			{
				return;
			}
			authState = new AuthState(AuthStep.WaitPhone);
			break;
		case 26:
		{
			if (!(text == "authorizationStateWaitCode"))
			{
				return;
			}
			JsonElement? jsonElement = state.Obj("code_info");
			JsonElement? jsonElement2 = jsonElement?.Obj("type");
			authState = new AuthState(AuthStep.WaitCode, null, null, jsonElement?.Str("phone_number"), DescribeCodeType(jsonElement2?.Type()), jsonElement2?.Int("length") ?? 0);
			break;
		}
		case 30:
			if (!(text == "authorizationStateWaitPassword"))
			{
				return;
			}
			authState = new AuthState(AuthStep.WaitPassword, null, state.Str("password_hint"));
			break;
		case 45:
			if (!(text == "authorizationStateWaitOtherDeviceConfirmation"))
			{
				return;
			}
			authState = new AuthState(AuthStep.WaitQrConfirmation, state.Str("link"));
			break;
		case 31:
			if (!(text == "authorizationStateWaitEmailCode"))
			{
				return;
			}
			goto IL_021e;
		case 23:
			if (!(text == "authorizationStateReady"))
			{
				return;
			}
			authState = new AuthState(AuthStep.Ready);
			break;
		case 28:
			if (!(text == "authorizationStateLoggingOut"))
			{
				return;
			}
			goto IL_0248;
		case 25:
			if (!(text == "authorizationStateClosing"))
			{
				return;
			}
			goto IL_0248;
		case 24:
			if (!(text == "authorizationStateClosed"))
			{
				return;
			}
			authState = new AuthState(AuthStep.Closed);
			break;
		default:
			return;
			IL_021e:
			authState = new AuthState(AuthStep.WaitEmail);
			break;
			IL_0248:
			authState = new AuthState(AuthStep.LoggingOut);
			break;
		}
		State = authState;
		StateChanged?.Invoke(authState);
	}

	private static string DescribeCodeType(string? type)
	{
		switch (type)
		{
		case "authenticationCodeTypeTelegramMessage":
			return "in your Telegram app";
		case "authenticationCodeTypeSmsPhrase":
		case "authenticationCodeTypeSms":
		case "authenticationCodeTypeSmsWord":
			return "by SMS";
		case "authenticationCodeTypeCall":
			return "by phone call";
		case "authenticationCodeTypeFlashCall":
		case "authenticationCodeTypeMissedCall":
			return "by a missed call";
		case "authenticationCodeTypeFragment":
			return "on Fragment";
		default:
			return "from Telegram";
		}
	}

	private void SendParameters()
	{
		Client.SendFireAndForget(new JsonObject
		{
			["@type"] = "setTdlibParameters",
			["use_test_dc"] = false,
			["database_directory"] = _config.DatabaseDirectory,
			["files_directory"] = _config.FilesDirectory,
			["database_encryption_key"] = _config.DatabaseEncryptionKeyBase64,
			["use_file_database"] = true,
			["use_chat_info_database"] = true,
			["use_message_database"] = true,
			["use_secret_chats"] = false,
			["api_id"] = _config.ApiId,
			["api_hash"] = _config.ApiHash,
			["system_language_code"] = _config.LanguageCode,
			["device_model"] = _config.DeviceModel,
			["system_version"] = _config.SystemVersion,
			["application_version"] = _config.ApplicationVersion
		});
	}

	public Task SubmitPhoneAsync(string phone)
	{
		return Client.SendAsync(new JsonObject
		{
			["@type"] = "setAuthenticationPhoneNumber",
			["phone_number"] = phone.Trim()
		});
	}

	public Task SubmitCodeAsync(string code)
	{
		return Client.SendAsync(new JsonObject
		{
			["@type"] = "checkAuthenticationCode",
			["code"] = code.Trim()
		});
	}

	public Task SubmitPasswordAsync(string password)
	{
		return Client.SendAsync(new JsonObject
		{
			["@type"] = "checkAuthenticationPassword",
			["password"] = password
		});
	}

	public Task ResendCodeAsync()
	{
		return Client.SendAsync(new JsonObject
		{
			["@type"] = "resendAuthenticationCode",
			["reason"] = new JsonObject { ["@type"] = "resendCodeReasonUserRequest" }
		});
	}

	public Task RequestQrAsync()
	{
		return Client.SendAsync(new JsonObject
		{
			["@type"] = "requestQrCodeAuthentication",
			["other_user_ids"] = new JsonArray()
		});
	}

	public Task LogOutAsync()
	{
		return Client.SendAsync(new JsonObject { ["@type"] = "logOut" });
	}

	public void Dispose()
	{
		_client?.Dispose();
	}
}
