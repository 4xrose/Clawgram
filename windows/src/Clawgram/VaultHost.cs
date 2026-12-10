using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Clawgram.Core.Vault;

namespace Clawgram;

public static class VaultHost
{
	private sealed record HelloBlob(string Fingerprint, string Data);

	private static VaultService? _service;

	private static readonly object Gate = new object();

	public static string TempRoot => Path.Combine(AppServices.DataDirectory, "vault_tmp");

	private static string HelloFile => Path.Combine(AppServices.DataDirectory, "vault_hello.bin");

	private static string ThrottleFile => Path.Combine(AppServices.DataDirectory, "vault_attempts.json");

	public static VaultService Service
	{
		get
		{
			lock (Gate)
			{
				if (_service == null)
				{
					_service = new VaultService(AppServices.Session, TempRoot);
					_service.Locked += () =>
					{
						Locked?.Invoke();
					};
				}
				return _service;
			}
		}
	}

	public static bool IsUnlocked => _service?.IsUnlocked ?? false;

	public static bool HasHelloKey
	{
		get
		{
			if (AppSettings.Current.VaultHelloEnabled)
			{
				return File.Exists(HelloFile);
			}
			return false;
		}
	}

	public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public static event Action? Locked;

	public static void WipeOnStart()
	{
		VaultService.WipeTemp(TempRoot);
	}

	public static void Lock()
	{
		_service?.Lock();
	}

	public static void SignedOut()
	{
		VaultService service;
		lock (Gate)
		{
			service = _service;
			_service = null;
		}
		service?.Reset();
		VaultService.WipeTemp(TempRoot);
		ForgetHello();
		VaultChatRegistry.Forget();
	}

	public static void EnrolHello()
	{
		VaultService service = Service;
		byte[] array = service.ExportMasterKey() ?? throw new VaultException("Unlock the vault first.");
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes("ClawgramVault-Hello:" + service.HeaderFingerprint);
			byte[] inArray = ProtectedData.Protect(array, bytes, DataProtectionScope.CurrentUser);
			File.WriteAllText(HelloFile, JsonSerializer.Serialize(new HelloBlob(service.HeaderFingerprint ?? "", Convert.ToBase64String(inArray))));
			AppSettings.Current.VaultHelloEnabled = true;
			AppSettings.Current.Save();
		}
		finally
		{
			VaultService.Zero(array);
		}
	}

	public static byte[]? ReadHelloKey()
	{
		try
		{
			if (!File.Exists(HelloFile))
			{
				return null;
			}
			HelloBlob helloBlob = JsonSerializer.Deserialize<HelloBlob>(File.ReadAllText(HelloFile));
			string headerFingerprint = Service.HeaderFingerprint;
			if ((object)helloBlob == null || headerFingerprint == null || helloBlob.Fingerprint != headerFingerprint)
			{
				ForgetHello();
				return null;
			}
			byte[] bytes = Encoding.UTF8.GetBytes("ClawgramVault-Hello:" + headerFingerprint);
			return ProtectedData.Unprotect(Convert.FromBase64String(helloBlob.Data), bytes, DataProtectionScope.CurrentUser);
		}
		catch (Exception ex) when ((ex is CryptographicException || ex is IOException || ex is JsonException || ex is FormatException) ? true : false)
		{
			ForgetHello();
			return null;
		}
	}

	public static void ForgetHello()
	{
		try
		{
			if (File.Exists(HelloFile))
			{
				File.Delete(HelloFile);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		if (AppSettings.Current.VaultHelloEnabled)
		{
			AppSettings.Current.VaultHelloEnabled = false;
			AppSettings.Current.Save();
		}
	}

	public static VaultThrottleState LoadThrottle()
	{
		try
		{
			return File.Exists(ThrottleFile) ? (JsonSerializer.Deserialize<VaultThrottleState>(File.ReadAllText(ThrottleFile)) ?? new VaultThrottleState()) : new VaultThrottleState();
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException) ? true : false)
		{
			return new VaultThrottleState();
		}
	}

	public static void SaveThrottle(VaultThrottleState s)
	{
		try
		{
			File.WriteAllText(ThrottleFile, JsonSerializer.Serialize(s));
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
