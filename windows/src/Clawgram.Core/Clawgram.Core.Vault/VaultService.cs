using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Cloud;
using Clawgram.Core.Td;

namespace Clawgram.Core.Vault;

public sealed class VaultService
{
	public const bool VaultRequiresPro = false;

	private readonly VaultChannel _channel;

	private readonly IVaultRandom _random;

	private readonly SemaphoreSlim _mutex = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, byte[]> _fileKeys = new Dictionary<string, byte[]>(StringComparer.Ordinal);

	private byte[]? _mk;

	private VaultHeader? _header;

	private long _headerMessageId;

	public static readonly string[] Accents = new string[10] { "MINT", "PEACH", "PURPLE", "BLUE", "ROSE", "AMBER", "TEAL", "INDIGO", "FOREST", "SLATE" };

	public const string DefaultAccent = "PURPLE";

	public const int FreeAccentCount = 3;

	public string TempRoot { get; }

	public VaultState State { get; private set; }

	public long ChatId { get; private set; }

	public VaultIndex Index { get; private set; } = VaultIndex.Empty;

	public bool IsUnlocked => _mk != null;

	public string? LastError { get; private set; }

	public string? HeaderFingerprint
	{
		get
		{
			if ((object)_header != null)
			{
				return $"{ChatId}:{Convert.ToHexString(SHA256.HashData(_header.Rk.Concat(_header.RSalt).ToArray())).Substring(0, 16)}";
			}
			return null;
		}
	}

	private byte[] Mk => _mk ?? throw new VaultException("The vault is locked.");

	public event Action? Changed;

	public event Action? Locked;

	public VaultService(TelegramSession session, string tempRoot, IVaultRandom? random = null)
	{
		_channel = new VaultChannel(session);
		_random = random ?? SecureVaultRandom.Instance;
		TempRoot = tempRoot;
	}

	private void Raise()
	{
		Changed?.Invoke();
	}

	public async Task<VaultState> RefreshStatusAsync()
	{
		if (IsUnlocked)
		{
			return State = VaultState.Unlocked;
		}
		await _mutex.WaitAsync();
		try
		{
			State = VaultState.Checking;
			Raise();
			long? num;
			try
			{
				num = await _channel.FindAsync();
			}
			catch (Exception ex) when ((ex is TdException || ex is InvalidOperationException || ex is TimeoutException) ? true : false)
			{
				LastError = "Couldn't reach Telegram. Check your connection.";
				return Set(VaultState.Error);
			}
			if (!num.HasValue)
			{
				return Set(VaultState.NeedsSetup);
			}
			ChatId = num.Value;
			(VaultHeader, long)? tuple = await ReadHeaderAsync(ChatId);
			if (!tuple.HasValue)
			{
				return Set(VaultState.NeedsSetup);
			}
			(_header, _headerMessageId) = tuple.Value;
			return Set(VaultState.Locked);
		}
		finally
		{
			_mutex.Release();
		}
	}

	private VaultState Set(VaultState s)
	{
		State = s;
		Raise();
		return s;
	}

	private async Task<(VaultHeader, long)?> ReadHeaderAsync(long chatId)
	{
		VaultRawMessage vaultRawMessage = await _channel.PinnedAsync(chatId);
		if ((object)vaultRawMessage != null)
		{
			VaultHeader vaultHeader = VaultHeader.Parse(vaultRawMessage.Text);
			if ((object)vaultHeader != null)
			{
				return (vaultHeader, vaultRawMessage.MessageId);
			}
		}
		List<(VaultRawMessage, VaultHeader)> source = (from m in await _channel.ListAllAsync(chatId)
			select (m: m, h: VaultHeader.Parse(m.Text)) into x
			where (object)x.h != null
			select x).ToList();
		(VaultRawMessage, VaultHeader) tuple = source.Where(((VaultRawMessage m, VaultHeader h) x) => x.m.IsPinned).OrderByDescending(((VaultRawMessage m, VaultHeader h) x) => x.m.MessageId).FirstOrDefault();
		if ((object)tuple.Item2 == null)
		{
			tuple = source.OrderByDescending(((VaultRawMessage m, VaultHeader h) x) => x.m.MessageId).FirstOrDefault();
		}
		return ((object)tuple.Item2 == null) ? (((VaultHeader, long)?)null) : new (VaultHeader, long)?((tuple.Item2, tuple.Item1.MessageId));
	}

	public async Task<string> SetupAsync(string password)
	{
		if (!VaultCrypto.IsValidPassword(password))
		{
			throw new VaultException("Use at least 6 digits or characters.");
		}
		await _mutex.WaitAsync();
		try
		{
			if (ChatId == 0L)
			{
				long chatId = (await _channel.FindAsync()) ?? (await _channel.CreateAsync());
				ChatId = chatId;
			}
			else if ((await ReadHeaderAsync(ChatId)).HasValue)
			{
				throw new VaultException("A vault already exists. Unlock it with your PIN instead.");
			}
			VaultCrypto.NewVault created = await Task.Run(() => VaultCrypto.CreateVault(password, _random, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
			long messageId = (await _channel.SendTextAsync(ChatId, created.Header.Format())).Item1;
			try
			{
				await _channel.PinAsync(ChatId, messageId);
			}
			catch (TdException)
			{
			}
			_header = created.Header;
			_headerMessageId = messageId;
			_mk = created.MasterKey;
			State = VaultState.Unlocked;
			Index = VaultIndex.Empty;
			Raise();
			return created.RecoveryKey;
		}
		finally
		{
			_mutex.Release();
		}
	}

	public async Task<bool> UnlockWithPasswordAsync(string password)
	{
		VaultHeader header = _header ?? throw new VaultException("The vault isn't ready yet.");
		try
		{
			Unlocked(await Task.Run(() => VaultCrypto.UnlockWithPassword(header, password)));
			return true;
		}
		catch (VaultCryptoException)
		{
			return false;
		}
	}

	public async Task<bool> VerifyPasswordAsync(string password)
	{
		VaultHeader header = _header ?? throw new VaultException("The vault isn't ready yet.");
		try
		{
			CryptographicOperations.ZeroMemory(await Task.Run(() => VaultCrypto.UnlockWithPassword(header, password)));
			return true;
		}
		catch (VaultCryptoException)
		{
			return false;
		}
	}

	public async Task<byte[]?> TryRecoveryKeyAsync(string recoveryKey)
	{
		VaultHeader header = _header ?? throw new VaultException("The vault isn't ready yet.");
		if (!VaultCrypto.IsPlausibleRecoveryKey(recoveryKey))
		{
			return null;
		}
		try
		{
			return await Task.Run(() => VaultCrypto.UnlockWithRecoveryKey(header, recoveryKey));
		}
		catch (VaultCryptoException)
		{
			return null;
		}
	}

	public async Task ResetPasswordAsync(byte[] mk, string newPassword)
	{
		await ChangePasswordCoreAsync(mk, newPassword);
		Unlocked(mk);
	}

	public bool UnlockWithMasterKey(byte[] mk)
	{
		if ((object)_header == null || mk.Length != 32)
		{
			return false;
		}
		Unlocked(mk);
		return true;
	}

	private void Unlocked(byte[] mk)
	{
		_mk = mk;
		State = VaultState.Unlocked;
		Raise();
	}

	public byte[]? ExportMasterKey()
	{
		if (_mk != null)
		{
			return (byte[])_mk.Clone();
		}
		return null;
	}

	public Task ChangePasswordAsync(string newPassword)
	{
		return ChangePasswordCoreAsync(_mk ?? throw new VaultException("Unlock the vault first."), newPassword);
	}

	private async Task ChangePasswordCoreAsync(byte[] mk, string newPassword)
	{
		if (!VaultCrypto.IsValidPassword(newPassword))
		{
			throw new VaultException("Use at least 6 digits or characters.");
		}
		VaultHeader header = _header ?? throw new VaultException("The vault isn't ready yet.");
		await WriteHeaderAsync(await Task.Run(() => VaultCrypto.RewrapPassword(header, mk, newPassword, _random)));
	}

	public async Task<string> NewRecoveryKeyAsync()
	{
		byte[] mk = _mk ?? throw new VaultException("Unlock the vault first.");
		var (updated, display) = await Task.Run(() => VaultCrypto.RegenerateRecoveryKey(_header, mk, _random));
		await WriteHeaderAsync(updated);
		return display;
	}

	private async Task WriteHeaderAsync(VaultHeader updated)
	{
		try
		{
			await _channel.EditTextAsync(ChatId, _headerMessageId, updated.Format());
		}
		catch (TdException)
		{
			long id = (await _channel.SendTextAsync(ChatId, updated.Format())).Item1;
			try
			{
				await _channel.PinAsync(ChatId, id);
			}
			catch (TdException)
			{
			}
			_headerMessageId = id;
		}
		_header = updated;
	}

	public void Lock()
	{
		bool flag = _mk != null;
		byte[] mk = _mk;
		if (mk != null)
		{
			CryptographicOperations.ZeroMemory(mk);
		}
		_mk = null;
		lock (_fileKeys)
		{
			foreach (byte[] value in _fileKeys.Values)
			{
				CryptographicOperations.ZeroMemory(value);
			}
			_fileKeys.Clear();
		}
		Index = VaultIndex.Empty;
		WipeTemp(TempRoot);
		if (State == VaultState.Unlocked)
		{
			State = (((object)_header != null) ? VaultState.Locked : VaultState.Unknown);
		}
		if (flag)
		{
			Locked?.Invoke();
		}
		Raise();
	}

	public void Reset()
	{
		Lock();
		_header = null;
		ChatId = 0L;
		VaultChatRegistry.Forget();
		State = VaultState.Unknown;
		Raise();
	}

	public static void WipeTemp(string root)
	{
		try
		{
			if (!Directory.Exists(root))
			{
				return;
			}
			foreach (string item in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
			{
				try
				{
					File.SetAttributes(item, FileAttributes.Normal);
					File.Delete(item);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
			foreach (string item2 in Directory.EnumerateDirectories(root).ToList())
			{
				try
				{
					Directory.Delete(item2, recursive: true);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
		catch (Exception ex5) when ((ex5 is IOException || ex5 is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	private string NewTempPath(string ext)
	{
		Directory.CreateDirectory(TempRoot);
		return Path.Combine(TempRoot, Guid.NewGuid().ToString("N") + ext);
	}

	public async Task<string?> CheckSizeAsync(long plainSize)
	{
		long num = await _channel.MaxUploadBytesAsync();
		long num2 = TfvStream.EncryptedSize(plainSize);
		return (num2 <= num) ? null : $"Too big for the vault: encrypted it would be {TelegramCloud.FormatBytes(num2)}, and Telegram allows {TelegramCloud.FormatBytes(num)} per file on this account. Splitting large files isn't supported in the vault yet.";
	}

	public async Task<VaultAddResult> AddFileAsync(string localPath, string folder, IProgress<VaultProgress>? progress = null, CancellationToken ct = default(CancellationToken), string? displayName = null)
	{
		byte[] mk = Mk;
		FileInfo info = new FileInfo(localPath);
		if (!info.Exists)
		{
			throw new VaultException("That file no longer exists.");
		}
		string text = await CheckSizeAsync(info.Length);
		if (text != null)
		{
			throw new VaultException(text);
		}
		string id = Guid.NewGuid().ToString();
		byte[] fk = VaultCrypto.NewFileKey(_random);
		string text2 = displayName ?? info.Name;
		long added = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		VaultMeta meta = new VaultMeta(text2, VaultMeta.NormalisePath(folder), info.Length, MimeOf(text2), new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds(), added);
		string thumbPlain = null;
		string thumbEnc = null;
		try
		{
			if (ImageThumbs.CanDecode(text2))
			{
				thumbPlain = NewTempPath(".jpg");
				(int, int) tuple = await Task.Run(() => ImageThumbs.WriteJpeg(localPath, thumbPlain, 320, 70), ct);
				int w = tuple.Item1;
				int h = tuple.Item2;
				thumbEnc = NewTempPath(".tfvt");
				await TfvStream.EncryptFileAsync(fk, thumbPlain, thumbEnc, null, ct);
				meta = meta with
				{
					Width = w,
					Height = h
				};
			}
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			thumbEnc = null;
		}
		finally
		{
			TryDelete(thumbPlain);
		}
		string tfv = Path.Combine(Directory.CreateDirectory(Path.Combine(TempRoot, id)).FullName, id + ".tfv");
		try
		{
			long total = Math.Max(1L, info.Length);
			await Task.Run(() => TfvStream.EncryptFileAsync(fk, localPath, tfv, (long done) =>
			{
				progress?.Report(new VaultProgress("Encrypting", 0.3 * (double)done / (double)total));
			}, ct), ct);
			long encSize = new FileInfo(tfv).Length;
			(FileCaption, VaultMeta) tuple2 = VaultCrypto.BuildFileCaption(id, mk, fk, meta, _random);
			FileCaption item = tuple2.Item1;
			VaultMeta fitted = tuple2.Item2;
			(long, long, int) tuple3 = await _channel.SendDocumentAsync(ChatId, tfv, item.Format(), (long up, long tot) =>
			{
				progress?.Report(new VaultProgress("Uploading", 0.3 + 0.7 * (double)up / (double)Math.Max(1L, (tot > 0) ? tot : encSize)));
			}, ct);
			long messageId = tuple3.Item1;
			long stored = tuple3.Item2;
			int h = tuple3.Item3;
			long? thumbMsg = null;
			int? thumbFile = null;
			if (thumbEnc != null)
			{
				try
				{
					string text3 = Path.Combine(Path.GetDirectoryName(tfv), id + ".tfvt");
					File.Move(thumbEnc, text3);
					thumbEnc = text3;
					(long, long, int) tuple4 = await _channel.SendDocumentAsync(ChatId, text3, ThumbCaption.Format(id), null, ct);
					long item2 = tuple4.Item1;
					int item3 = tuple4.Item3;
					thumbMsg = item2;
					thumbFile = ((item3 == 0) ? ((int?)null) : new int?(item3));
				}
				catch (Exception ex2) when (!(ex2 is OperationCanceledException))
				{
				}
			}
			RememberKey(id, fk);
			VaultFile entry = new VaultFile(id, fitted, messageId, h, (stored > 0) ? stored : encSize, thumbMsg, thumbFile);
			Publish((VaultIndex i) =>
			{
				VaultFile vaultFile = entry;
				IReadOnlyList<VaultFile> files = i.Files;
				int num = 0;
				VaultFile[] array = new VaultFile[1 + files.Count];
				array[num] = vaultFile;
				num++;
				foreach (VaultFile item4 in files)
				{
					array[num] = item4;
					num++;
				}
				return i with
				{
					Files = new _003C_003Ez__ReadOnlyArray<VaultFile>(array)
				};
			});
			progress?.Report(new VaultProgress("Done", 1.0));
			return new VaultAddResult(entry, stored == encSize);
		}
		finally
		{
			TryDelete(tfv);
			TryDelete(thumbEnc);
			try
			{
				Directory.Delete(Path.GetDirectoryName(tfv), recursive: true);
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}

	public async Task DecryptToAsync(VaultFile file, string destination, IProgress<VaultProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		byte[] fk = FileKey(file.Id) ?? throw new VaultException("The vault is locked.");
		int num = file.FileId;
		if (num == 0)
		{
			await LoadIndexAsync(null, ct);
			num = Index.Files.FirstOrDefault((VaultFile f) => f.Id == file.Id)?.FileId ?? 0;
			if (num == 0)
			{
				throw new VaultException("Couldn't find that file in the vault any more.");
			}
		}
		string encPath = await _channel.DownloadAsync(num, (long d, long t) =>
		{
			progress?.Report(new VaultProgress("Downloading", 0.7 * (double)d / (double)Math.Max(1L, (t > 0) ? t : file.EncryptedSize)));
		}, ct);
		long size = Math.Max(1L, file.Size);
		try
		{
			await Task.Run(() => TfvStream.DecryptFileAsync(fk, encPath, destination, (long done) =>
			{
				progress?.Report(new VaultProgress("Decrypting", 0.7 + 0.3 * (double)done / (double)size));
			}, ct), ct);
		}
		catch (VaultCryptoException inner)
		{
			throw new VaultException("This file is corrupted or was tampered with, so it can't be opened.", inner);
		}
		progress?.Report(new VaultProgress("Done", 1.0));
	}

	public async Task<string> DecryptForViewingAsync(VaultFile file, IProgress<VaultProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		string fullName = Directory.CreateDirectory(Path.Combine(TempRoot, "open", Guid.NewGuid().ToString("N").Substring(0, 8))).FullName;
		string path = Path.Combine(fullName, SafeFileName(file.Name));
		await DecryptToAsync(file, path, progress, ct);
		return path;
	}

	public static string SafeFileName(string name)
	{
		char[] invalid = Path.GetInvalidFileNameChars();
		string text = new string(name.Select((char c) => (!invalid.Contains(c)) ? c : '_').ToArray()).Trim().TrimEnd('.');
		if (text.Length != 0)
		{
			return text;
		}
		return "file";
	}

	public static string MimeOf(string name)
	{
		string text = Path.GetExtension(name).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length == 4)
			{
				switch (text[2])
				{
				case 'p':
					break;
				case 'n':
					if (!(text == ".png"))
					{
						goto IL_031f;
					}
					return "image/png";
				case 'i':
					goto IL_0123;
				case 'm':
					if (!(text == ".bmp"))
					{
						goto IL_031f;
					}
					return "image/bmp";
				case 'o':
					goto IL_015d;
				case 'k':
					if (!(text == ".mkv"))
					{
						goto IL_031f;
					}
					return "video/x-matroska";
				case '4':
					if (!(text == ".m4a"))
					{
						goto IL_031f;
					}
					return "audio/mp4";
				case 'a':
					if (!(text == ".wav"))
					{
						goto IL_031f;
					}
					return "audio/wav";
				case 'd':
					if (!(text == ".pdf"))
					{
						goto IL_031f;
					}
					return "application/pdf";
				case 'x':
					if (!(text == ".txt"))
					{
						goto IL_031f;
					}
					return "text/plain";
				default:
					goto IL_031f;
				}
				switch (text)
				{
				case ".jpg":
					break;
				case ".mp4":
					return "video/mp4";
				case ".mp3":
					return "audio/mpeg";
				default:
					goto IL_031f;
				}
				goto IL_0273;
			}
			if (length == 5)
			{
				char c = text[1];
				if ((uint)c <= 106u)
				{
					if (c != 'd')
					{
						if (c != 'h')
						{
							if (c == 'j' && text == ".jpeg")
							{
								goto IL_0273;
							}
						}
						else if (text == ".heic")
						{
							return "image/heic";
						}
					}
					else if (text == ".docx")
					{
						return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
					}
				}
				else
				{
					switch (c)
					{
					case 'w':
						if (!(text == ".webp"))
						{
							if (!(text == ".webm"))
							{
								break;
							}
							return "video/webm";
						}
						return "image/webp";
					case 'x':
						if (!(text == ".xlsx"))
						{
							break;
						}
						return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
					case 'p':
						if (!(text == ".pptx"))
						{
							break;
						}
						return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
					}
				}
			}
		}
		goto IL_031f;
		IL_031f:
		return "application/octet-stream";
		IL_015d:
		if (!(text == ".mov"))
		{
			if (!(text == ".doc"))
			{
				goto IL_031f;
			}
			return "application/msword";
		}
		return "video/quicktime";
		IL_0123:
		if (!(text == ".gif"))
		{
			if (!(text == ".zip"))
			{
				goto IL_031f;
			}
			return "application/zip";
		}
		return "image/gif";
		IL_0273:
		return "image/jpeg";
	}

	private static void TryDelete(string? path)
	{
		if (path == null)
		{
			return;
		}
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

	public static void Zero(byte[]? key)
	{
		if (key != null)
		{
			CryptographicOperations.ZeroMemory(key);
		}
	}

	private byte[]? FileKey(string id)
	{
		lock (_fileKeys)
		{
			byte[] value;
			return _fileKeys.TryGetValue(id, out value) ? value : null;
		}
	}

	private void RememberKey(string id, byte[] fk)
	{
		lock (_fileKeys)
		{
			_fileKeys[id] = fk;
		}
	}

	public async Task<VaultIndex> LoadIndexAsync(Action<int>? onBatch = null, CancellationToken ct = default(CancellationToken))
	{
		byte[] mk = Mk;
		List<VaultRawMessage> all = await _channel.ListAllAsync(ChatId, onBatch, ct);
		VaultIndex vaultIndex = await Task.Run(() => BuildIndex(mk, all), ct);
		if (_mk == null)
		{
			return VaultIndex.Empty;
		}
		Index = vaultIndex;
		Raise();
		await MigrateLegacyAsync(all, ct);
		return vaultIndex;
	}

	/// <summary>
	/// Best-effort upgrade of vault captions written by earlier builds: rewrites the
	/// retired marker of each message to the current one, in place, leaving the
	/// encrypted payload byte-for-byte untouched. Never throws, so it can never break
	/// unlocking; after the first successful pass it is a no-op scan.
	/// </summary>
	public async Task MigrateLegacyAsync(List<VaultRawMessage>? messages = null, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			if (_mk == null)
			{
				return;
			}
			List<VaultRawMessage> list = messages ?? await _channel.ListAllAsync(ChatId, null, ct);
			foreach (VaultRawMessage item in list)
			{
				string text = VaultLegacy.Rewrite(item.Text);
				if (text == null)
				{
					continue;
				}
				if (item.Document != null)
				{
					await _channel.EditCaptionAsync(ChatId, item.MessageId, text);
				}
				else
				{
					await _channel.EditTextAsync(ChatId, item.MessageId, text);
				}
			}
		}
		catch
		{
		}
	}

	private VaultIndex BuildIndex(byte[] mk, List<VaultRawMessage> messages)
	{
		Dictionary<string, VaultRawMessage> dictionary = new Dictionary<string, VaultRawMessage>(StringComparer.Ordinal);
		foreach (VaultRawMessage message in messages)
		{
			if ((object)message.Document != null)
			{
				string text = ThumbCaption.Parse(message.Text);
				if (text != null && !dictionary.ContainsKey(text))
				{
					dictionary[text] = message;
				}
			}
		}
		List<VaultFile> list = new List<VaultFile>();
		List<VaultDir> list2 = new List<VaultDir>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		int num = 0;
		foreach (VaultRawMessage message2 in messages)
		{
			VaultRawDocument document = message2.Document;
			if ((object)document != null)
			{
				FileCaption fileCaption = FileCaption.Parse(message2.Text);
				if ((object)fileCaption != null)
				{
					if (hashSet.Add(fileCaption.Id))
					{
						try
						{
							byte[] fk = VaultCrypto.UnwrapFileKey(mk, fileCaption.K);
							VaultMeta meta = VaultCrypto.OpenMeta(fk, fileCaption.M);
							RememberKey(fileCaption.Id, fk);
							dictionary.TryGetValue(fileCaption.Id, out var value);
							list.Add(new VaultFile(fileCaption.Id, meta, message2.MessageId, document.FileId, document.Size, value?.MessageId, value?.Document?.FileId));
						}
						catch (VaultCryptoException)
						{
							num++;
						}
					}
					continue;
				}
			}
			byte[] array = DirMessage.Parse(message2.Text);
			if (array == null)
			{
				continue;
			}
			try
			{
				string path = VaultMeta.NormalisePath(VaultCrypto.OpenDir(mk, array));
				string accent = null;
				byte[] array2 = DirMessage.ParseColor(message2.Text);
				if (array2 != null)
				{
					try
					{
						accent = CleanAccent(VaultCrypto.OpenDirColor(mk, array2));
					}
					catch (VaultCryptoException)
					{
					}
				}
				list2.Add(new VaultDir(path, message2.MessageId, accent));
			}
			catch (VaultCryptoException)
			{
			}
		}
		return new VaultIndex(list, list2, num);
	}

	private void Publish(Func<VaultIndex, VaultIndex> change)
	{
		if (_mk != null)
		{
			Index = change(Index);
			Raise();
		}
	}

	public async Task<byte[]?> ThumbnailAsync(VaultFile file, CancellationToken ct = default(CancellationToken))
	{
		int? thumbFileId = file.ThumbFileId;
		if (thumbFileId.HasValue)
		{
			int valueOrDefault = thumbFileId.GetValueOrDefault();
			byte[] fk = FileKey(file.Id);
			if (fk != null)
			{
				try
				{
					byte[] result;
					await using (FileStream input = new FileStream(await _channel.DownloadAsync(valueOrDefault, null, ct), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
					{
						if (input.Length > 4194304)
						{
							result = null;
						}
						else
						{
							using MemoryStream output = new MemoryStream();
							await TfvStream.DecryptAsync(fk, input, output, null, ct);
							result = output.ToArray();
						}
					}
					return result;
				}
				catch (Exception ex) when ((ex is VaultCryptoException || ex is VaultException || ex is TdException || ex is IOException) ? true : false)
				{
					return null;
				}
			}
		}
		return null;
	}

	public static string? ValidateFolderName(string? name)
	{
		string text = name?.Trim() ?? "";
		if (text.Length == 0)
		{
			return "Enter a name.";
		}
		if (text.Contains('/') || text.Contains('\\'))
		{
			return "A name can't contain / or \\.";
		}
		if ((text == "." || text == "..") ? true : false)
		{
			return "That name isn't allowed.";
		}
		if (text.Length <= 120)
		{
			return null;
		}
		return "That name is too long.";
	}

	private static string? CleanAccent(string? a)
	{
		string text = a?.Trim().ToUpperInvariant();
		if (text == null || !Accents.Contains(text))
		{
			return null;
		}
		return text;
	}

	private string DirText(byte[] mk, string path, string? accent)
	{
		return DirMessage.Format(VaultCrypto.SealDir(mk, path, _random), (accent == null) ? null : VaultCrypto.SealDirColor(mk, accent, _random));
	}

	public async Task<string> CreateFolderAsync(string parent, string name, string? accent = null)
	{
		string text = ValidateFolderName(name);
		if (text != null)
		{
			throw new VaultException(text);
		}
		string path = VaultMeta.Combine(parent, name.Trim());
		if (Encoding.UTF8.GetByteCount(path) > 240)
		{
			throw new VaultException("That folder path is too long.");
		}
		if (Index.AllFolders().Contains(path, StringComparer.Ordinal))
		{
			throw new VaultException("A folder with that name already exists.");
		}
		accent = CleanAccent(accent);
		long id = (await _channel.SendTextAsync(ChatId, DirText(Mk, path, accent))).Item1;
		Publish((VaultIndex i) =>
		{
			IReadOnlyList<VaultDir> dirs = i.Dirs;
			int num = 0;
			VaultDir[] array = new VaultDir[1 + dirs.Count];
			foreach (VaultDir item in dirs)
			{
				array[num] = item;
				num++;
			}
			array[num] = new VaultDir(path, id, accent);
			return i with
			{
				Dirs = new _003C_003Ez__ReadOnlyArray<VaultDir>(array)
			};
		});
		return path;
	}

	public async Task SetFolderColorAsync(string folder, string accent)
	{
		string path = VaultMeta.NormalisePath(folder);
		if (path == "/")
		{
			return;
		}
		string a = CleanAccent(accent);
		if (a == null)
		{
			return;
		}
		byte[] mk = Mk;
		VaultDir dir = (from d in Index.Dirs
			where d.Path == path
			orderby d.MessageId descending
			select d).FirstOrDefault();
		if ((object)dir == null)
		{
			long id = (await _channel.SendTextAsync(ChatId, DirText(mk, path, a))).Item1;
			Publish((VaultIndex i) =>
			{
				IReadOnlyList<VaultDir> dirs = i.Dirs;
				int num = 0;
				VaultDir[] array = new VaultDir[1 + dirs.Count];
				foreach (VaultDir item in dirs)
				{
					array[num] = item;
					num++;
				}
				array[num] = new VaultDir(path, id, a);
				return i with
				{
					Dirs = new _003C_003Ez__ReadOnlyArray<VaultDir>(array)
				};
			});
			return;
		}
		await _channel.EditTextAsync(ChatId, dir.MessageId, DirText(mk, path, a));
		Publish((VaultIndex i) => i with
		{
			Dirs = i.Dirs.Select((VaultDir d) => (d.MessageId != dir.MessageId) ? d : d with
			{
				Accent = a
			}).ToList()
		});
	}

	public async Task UpdateFileMetaAsync(VaultFile file, string? newName = null, string? newFolder = null)
	{
		byte[] fk = FileKey(file.Id) ?? throw new VaultException("The vault is locked.");
		string text = newName?.Trim();
		VaultMeta vaultMeta2 = file.Meta with
		{
			Name = ((text != null && text.Length > 0) ? text : file.Meta.Name),
			Path = ((newFolder == null) ? file.Meta.Path : VaultMeta.NormalisePath(newFolder))
		};
		if (Encoding.UTF8.GetByteCount(vaultMeta2.Path) > 240)
		{
			throw new VaultException("That folder path is too long.");
		}
		(FileCaption Caption, VaultMeta Meta) caption = VaultCrypto.BuildFileCaption(file.Id, Mk, fk, vaultMeta2, _random);
		await _channel.EditCaptionAsync(ChatId, file.MessageId, caption.Caption.Format());
		VaultFile updated = file with
		{
			Meta = caption.Meta
		};
		Publish((VaultIndex i) => i with
		{
			Files = i.Files.Select((VaultFile f) => (!(f.Id == file.Id)) ? f : updated).ToList()
		});
	}

	public async Task MoveFolderAsync(string folder, string newPath)
	{
		string from = VaultMeta.NormalisePath(folder);
		string to = VaultMeta.NormalisePath(newPath);
		if (from == "/" || from == to)
		{
			return;
		}
		if (VaultMeta.IsUnder(to, from))
		{
			throw new VaultException("A folder can't be moved into itself.");
		}
		foreach (VaultFile item in Index.Files.Where((VaultFile f) => VaultMeta.IsUnder(f.Folder, from)).ToList())
		{
			await UpdateFileMetaAsync(item, null, Rebase(item.Folder));
		}
		List<VaultDir> list = Index.Dirs.Where((VaultDir d) => VaultMeta.IsUnder(d.Path, from)).ToList();
		byte[] mk = Mk;
		foreach (VaultDir item2 in list)
		{
			await _channel.EditTextAsync(ChatId, item2.MessageId, DirText(mk, Rebase(item2.Path), item2.Accent));
		}
		Publish((VaultIndex i) => i with
		{
			Dirs = i.Dirs.Select((VaultDir d) => (!VaultMeta.IsUnder(d.Path, from)) ? d : d with
			{
				Path = Rebase(d.Path)
			}).ToList()
		});
		string Rebase(string p)
		{
			return to + p.Substring(from.Length);
		}
	}

	public async Task DeleteFolderAsync(string folder)
	{
		string f = VaultMeta.NormalisePath(folder);
		if (f == "/")
		{
			return;
		}
		await DeleteFilesAsync(Index.Files.Where((VaultFile x) => VaultMeta.IsUnder(x.Folder, f)).ToList());
		List<VaultDir> source = Index.Dirs.Where((VaultDir d) => VaultMeta.IsUnder(d.Path, f)).ToList();
		await _channel.DeleteAsync(ChatId, source.Select((VaultDir d) => d.MessageId));
		Publish((VaultIndex i) => i with
		{
			Dirs = i.Dirs.Where((VaultDir d) => !VaultMeta.IsUnder(d.Path, f)).ToList()
		});
	}

	public async Task DeleteFilesAsync(IReadOnlyCollection<VaultFile> files)
	{
		if (files.Count == 0)
		{
			return;
		}
		IEnumerable<long> messageIds = files.Select((VaultFile f) => f.MessageId).Concat(from f in files
			where f.ThumbMessageId.HasValue
			select f.ThumbMessageId.Value);
		await _channel.DeleteAsync(ChatId, messageIds);
		HashSet<string> gone = files.Select((VaultFile f) => f.Id).ToHashSet(StringComparer.Ordinal);
		lock (_fileKeys)
		{
			foreach (string item in gone)
			{
				if (_fileKeys.Remove(item, out byte[] value))
				{
					CryptographicOperations.ZeroMemory(value);
				}
			}
		}
		Publish((VaultIndex i) => i with
		{
			Files = i.Files.Where((VaultFile f) => !gone.Contains(f.Id)).ToList()
		});
	}
}