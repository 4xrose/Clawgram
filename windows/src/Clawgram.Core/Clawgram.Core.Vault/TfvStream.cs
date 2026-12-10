using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Clawgram.Core.Vault;

public static class TfvStream
{
	public const int HeaderBytes = 16;

	public const int DefaultChunk = 1048576;

	public const int MaxChunk = 16777216;

	private static readonly byte[] AadMore = new byte[1];

	private static readonly byte[] AadLast = new byte[1] { 1 };

	public static ReadOnlySpan<byte> Magic => "TFV1"u8;

	public static long EncryptedSize(long plainSize, int chunkSize = 1048576)
	{
		long num = ((plainSize == 0L) ? 1 : ((plainSize + chunkSize - 1) / chunkSize));
		return 16 + plainSize + 16 * num;
	}

	public static long PlainSize(long encryptedSize, int chunkSize = 1048576)
	{
		long num = encryptedSize - 16;
		long num2 = chunkSize + 16;
		long num3 = (num + num2 - 1) / num2;
		return num - num3 * 16;
	}

	private static byte[] Nonce(byte[] nonceBase, uint index)
	{
		byte[] array = new byte[12];
		nonceBase.CopyTo(array, 0);
		BinaryPrimitives.WriteUInt32BigEndian(array.AsSpan(8), index);
		return array;
	}

	public static async Task<long> EncryptAsync(byte[] fk, Stream input, Stream output, IVaultRandom? random = null, int chunkSize = 1048576, Action<long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		if (chunkSize <= 0 || chunkSize > 16777216)
		{
			throw new ArgumentOutOfRangeException("chunkSize");
		}
		byte[] nonceBase = (random ?? SecureVaultRandom.Instance).NextBytes(8);
		byte[] array = new byte[16];
		Magic.CopyTo(array);
		BinaryPrimitives.WriteUInt32BigEndian(array.AsSpan(4), (uint)chunkSize);
		nonceBase.CopyTo(array, 8);
		await output.WriteAsync(array, ct);
		using AesGcm gcm = new AesGcm(fk, 16);
		byte[] current = new byte[chunkSize];
		byte[] next = new byte[chunkSize];
		int curLen = await ReadFullyAsync(input, current, ct);
		byte[] outBuf = new byte[chunkSize + 16];
		uint index = 0u;
		long total = 0L;
		while (true)
		{
			ct.ThrowIfCancellationRequested();
			int num = ((curLen >= chunkSize) ? (await ReadFullyAsync(input, next, ct)) : 0);
			int nextLen = num;
			bool last = nextLen == 0;
			gcm.Encrypt(Nonce(nonceBase, index), current.AsSpan(0, curLen), outBuf.AsSpan(0, curLen), outBuf.AsSpan(curLen, 16), last ? AadLast : AadMore);
			await output.WriteAsync(outBuf.AsMemory(0, curLen + 16), ct);
			total += curLen;
			onProgress?.Invoke(total);
			if (last)
			{
				break;
			}
			byte[] array2 = next;
			next = current;
			current = array2;
			curLen = nextLen;
			if (index == uint.MaxValue)
			{
				throw new VaultCryptoException("Too many chunks");
			}
			index++;
		}
		await output.FlushAsync(ct);
		CryptographicOperations.ZeroMemory(current);
		CryptographicOperations.ZeroMemory(next);
		return total;
	}

	public static async Task<long> DecryptAsync(byte[] fk, Stream input, Stream output, Action<long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		byte[] header = new byte[16];
		if (await ReadFullyAsync(input, header, ct) != 16 || !((ReadOnlySpan<byte>)header.AsSpan(0, 4)).SequenceEqual(Magic))
		{
			throw new VaultCryptoException("Not a vault file");
		}
		uint num = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
		if (num == 0 || num > 16777216)
		{
			throw new VaultCryptoException("Bad chunk size");
		}
		byte[] nonceBase = header[8..16];
		int full = (int)(num + 16);
		using AesGcm gcm = new AesGcm(fk, 16);
		byte[] current = new byte[full];
		byte[] next = new byte[full];
		byte[] plain = new byte[num];
		int curLen = await ReadFullyAsync(input, current, ct);
		uint index = 0u;
		long total = 0L;
		try
		{
			while (true)
			{
				ct.ThrowIfCancellationRequested();
				if (curLen < 16)
				{
					throw new VaultCryptoException("Truncated vault file");
				}
				int num2 = ((curLen >= full) ? (await ReadFullyAsync(input, next, ct)) : 0);
				int nextLen = num2;
				bool last = nextLen == 0;
				int ptLen = curLen - 16;
				try
				{
					gcm.Decrypt(Nonce(nonceBase, index), current.AsSpan(0, ptLen), current.AsSpan(ptLen, 16), plain.AsSpan(0, ptLen), last ? AadLast : AadMore);
				}
				catch (CryptographicException inner)
				{
					throw new VaultCryptoException("Vault file is corrupted or was tampered with", inner);
				}
				await output.WriteAsync(plain.AsMemory(0, ptLen), ct);
				total += ptLen;
				onProgress?.Invoke(total);
				if (last)
				{
					break;
				}
				byte[] array = next;
				next = current;
				current = array;
				curLen = nextLen;
				if (index == uint.MaxValue)
				{
					throw new VaultCryptoException("Too many chunks");
				}
				index++;
			}
			await output.FlushAsync(ct);
			return total;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(plain);
		}
	}

	public static async Task<long> EncryptFileAsync(byte[] fk, string source, string destination, Action<long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		_ = 2;
		try
		{
			long result;
			await using (FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, useAsync: true))
			{
				long num;
				await using (FileStream dst = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
				{
					num = await EncryptAsync(fk, src, dst, null, 1048576, onProgress, ct);
				}
				result = num;
			}
			return result;
		}
		catch
		{
			TryDelete(destination);
			throw;
		}
	}

	public static async Task<long> DecryptFileAsync(byte[] fk, string source, string destination, Action<long>? onProgress = null, CancellationToken ct = default(CancellationToken))
	{
		_ = 2;
		try
		{
			long result;
			await using (FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
			{
				long num;
				await using (FileStream dst = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
				{
					num = await DecryptAsync(fk, src, dst, onProgress, ct);
				}
				result = num;
			}
			return result;
		}
		catch
		{
			TryDelete(destination);
			throw;
		}
	}

	public static byte[] EncryptBytes(byte[] fk, byte[] plain, IVaultRandom? random = null, int chunkSize = 1048576)
	{
		using MemoryStream memoryStream = new MemoryStream();
		EncryptAsync(fk, new MemoryStream(plain), memoryStream, random, chunkSize).GetAwaiter().GetResult();
		return memoryStream.ToArray();
	}

	public static byte[] DecryptBytes(byte[] fk, byte[] encrypted)
	{
		using MemoryStream memoryStream = new MemoryStream();
		DecryptAsync(fk, new MemoryStream(encrypted), memoryStream).GetAwaiter().GetResult();
		return memoryStream.ToArray();
	}

	private static async Task<int> ReadFullyAsync(Stream input, byte[] buffer, CancellationToken ct)
	{
		int read;
		int num;
		for (read = 0; read < buffer.Length; read += num)
		{
			num = await input.ReadAsync(buffer.AsMemory(read), ct);
			if (num <= 0)
			{
				break;
			}
		}
		return read;
	}

	private static void TryDelete(string path)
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
}
