using System;
using System.Buffers.Binary;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Clawgram.Core.Vault;

public static class VaultCrypto
{
	public sealed record NewVault(VaultHeader Header, byte[] MasterKey, string RecoveryKey);

	public const string AadMk = "TFV1-MK";

	public const string AadFk = "TFV1-FK";

	public const string AadMeta = "TFV1-META";

	public const string AadDir = "TFV1-DIR";

	public const string AadDirColor = "TFV1-DIRC";

	public const int PwIterations = 310000;

	public const int RkIterations = 1000;

	public const int MinPwIterations = 100000;

	public const int KeyBytes = 32;

	public const int SaltBytes = 16;

	public const int NonceBytes = 12;

	public const int TagBytes = 16;

	public const int RecoveryBytes = 20;

	public const int MinPasswordLength = 6;

	public const string Crockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

	public static byte[] Pbkdf2(string secret, byte[] salt, int iterations)
	{
		return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, iterations, HashAlgorithmName.SHA256, 32);
	}

	public static byte[] GcmEncrypt(byte[] key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
	{
		byte[] array = new byte[plaintext.Length + 16];
		using AesGcm aesGcm = new AesGcm(key, 16);
		aesGcm.Encrypt(nonce, plaintext, array.AsSpan(0, plaintext.Length), array.AsSpan(plaintext.Length), aad);
		return array;
	}

	public static byte[] GcmDecrypt(byte[] key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> sealedBody, ReadOnlySpan<byte> aad)
	{
		if (sealedBody.Length < 16)
		{
			throw new VaultCryptoException("Ciphertext too short");
		}
		byte[] array = new byte[sealedBody.Length - 16];
		try
		{
			using AesGcm aesGcm = new AesGcm(key, 16);
			aesGcm.Decrypt(nonce, sealedBody.Slice(0, array.Length), sealedBody.Slice(array.Length), array, aad);
			return array;
		}
		catch (CryptographicException inner)
		{
			throw new VaultCryptoException("Authentication failed", inner);
		}
	}

	public static byte[] Seal(byte[] key, ReadOnlySpan<byte> plaintext, string aad, IVaultRandom random)
	{
		byte[] array = random.NextBytes(12);
		byte[] array2 = array;
		byte[] array3 = GcmEncrypt(key, array, plaintext, Encoding.UTF8.GetBytes(aad));
		int num = 0;
		byte[] array4 = new byte[array2.Length + array3.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array2);
		readOnlySpan.CopyTo(new Span<byte>(array4).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array3);
		readOnlySpan2.CopyTo(new Span<byte>(array4).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		return array4;
	}

	public static byte[] Open(byte[] key, byte[] sealedValue, string aad)
	{
		if (sealedValue.Length < 28)
		{
			throw new VaultCryptoException("Sealed value too short");
		}
		return GcmDecrypt(key, sealedValue.AsSpan(0, 12), sealedValue.AsSpan(12), Encoding.UTF8.GetBytes(aad));
	}

	public static string NormalisePassword(string password)
	{
		return password.Normalize(NormalizationForm.FormC);
	}

	public static bool IsValidPassword(string? password)
	{
		if (password != null)
		{
			return password.Length >= 6;
		}
		return false;
	}

	public static byte[] PasswordKek(string password, byte[] salt, int iterations)
	{
		return Pbkdf2(NormalisePassword(password), salt, iterations);
	}

	public static byte[] RecoveryKek(string recoveryKey, byte[] rsalt)
	{
		return Pbkdf2(NormaliseRecoveryKey(recoveryKey), rsalt, 1000);
	}

	public static string FormatRecoveryKey(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length * 8 % 5 != 0)
		{
			throw new ArgumentException("Length must be a multiple of 5 bytes.");
		}
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		int num2 = 0;
		ReadOnlySpan<byte> readOnlySpan = bytes;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			num = (num << 8) | b;
			num2 += 8;
			while (num2 >= 5)
			{
				num2 -= 5;
				stringBuilder.Append("0123456789ABCDEFGHJKMNPQRSTVWXYZ"[(num >> num2) & 0x1F]);
			}
			num &= (1 << num2) - 1;
		}
		string s = stringBuilder.ToString();
		return string.Join("-", from num3 in Enumerable.Range(0, (s.Length + 3) / 4)
			select s.Substring(num3 * 4, Math.Min(4, s.Length - num3 * 4)));
	}

	public static string NormaliseRecoveryKey(string input)
	{
		StringBuilder stringBuilder = new StringBuilder(input.Length);
		string text = input.ToUpperInvariant();
		foreach (char c in text)
		{
			if (c != '-' && c != ' ')
			{
				StringBuilder stringBuilder2 = stringBuilder;
				char value;
				switch (c)
				{
				case 'O':
					value = '0';
					break;
				case 'I':
				case 'L':
					value = '1';
					break;
				default:
					value = c;
					break;
				}
				stringBuilder2.Append(value);
			}
		}
		return stringBuilder.ToString();
	}

	public static bool IsPlausibleRecoveryKey(string input)
	{
		string text = NormaliseRecoveryKey(input.Replace("\t", "").Replace("\r", "").Replace("\n", ""));
		if (text.Length == 32)
		{
			return text.All((char c) => "0123456789ABCDEFGHJKMNPQRSTVWXYZ".Contains(c));
		}
		return false;
	}

	public static string NewRecoveryKey(IVaultRandom random)
	{
		return FormatRecoveryKey(random.NextBytes(20));
	}

	public static NewVault CreateVault(string password, IVaultRandom random, long nowMs)
	{
		byte[] array = random.NextBytes(32);
		byte[] salt = random.NextBytes(16);
		byte[] array2 = random.NextBytes(16);
		string recoveryKey = NewRecoveryKey(random);
		byte[] pw = Seal(PasswordKek(password, salt, 310000), array, "TFV1-MK", random);
		byte[] rk = Seal(RecoveryKek(recoveryKey, array2), array, "TFV1-MK", random);
		return new NewVault(new VaultHeader(salt, 310000, pw, array2, rk, nowMs), array, recoveryKey);
	}

	public static byte[] UnlockWithPassword(VaultHeader header, string password)
	{
		if (header.Iter < 100000)
		{
			throw new VaultCryptoException("Header iteration count too low");
		}
		return Open(PasswordKek(password, header.Salt, header.Iter), header.Pw, "TFV1-MK");
	}

	public static byte[] UnlockWithRecoveryKey(VaultHeader header, string recoveryKey)
	{
		return Open(RecoveryKek(recoveryKey, header.RSalt), header.Rk, "TFV1-MK");
	}

	public static VaultHeader RewrapPassword(VaultHeader header, byte[] mk, string newPassword, IVaultRandom random)
	{
		byte[] salt = random.NextBytes(16);
		byte[] pw = Seal(PasswordKek(newPassword, salt, 310000), mk, "TFV1-MK", random);
		return header with
		{
			Salt = salt,
			Iter = 310000,
			Pw = pw
		};
	}

	public static (VaultHeader Header, string RecoveryKey) RegenerateRecoveryKey(VaultHeader header, byte[] mk, IVaultRandom random)
	{
		byte[] array = random.NextBytes(16);
		string text = NewRecoveryKey(random);
		byte[] rk = Seal(RecoveryKek(text, array), mk, "TFV1-MK", random);
		return (Header: header with
		{
			RSalt = array,
			Rk = rk
		}, RecoveryKey: text);
	}

	public static byte[] NewFileKey(IVaultRandom random)
	{
		return random.NextBytes(32);
	}

	public static byte[] WrapFileKey(byte[] mk, byte[] fk, IVaultRandom random)
	{
		return Seal(mk, fk, "TFV1-FK", random);
	}

	public static byte[] UnwrapFileKey(byte[] mk, byte[] k)
	{
		return Open(mk, k, "TFV1-FK");
	}

	public static byte[] SealMeta(byte[] fk, VaultMeta meta, IVaultRandom random)
	{
		return Seal(fk, Encoding.UTF8.GetBytes(meta.ToJson()), "TFV1-META", random);
	}

	public static VaultMeta OpenMeta(byte[] fk, byte[] m)
	{
		return VaultMeta.FromJson(Encoding.UTF8.GetString(Open(fk, m, "TFV1-META")));
	}

	public static byte[] SealDir(byte[] mk, string path, IVaultRandom random)
	{
		return Seal(mk, Encoding.UTF8.GetBytes(path), "TFV1-DIR", random);
	}

	public static string OpenDir(byte[] mk, byte[] d)
	{
		return Encoding.UTF8.GetString(Open(mk, d, "TFV1-DIR"));
	}

	public static byte[] SealDirColor(byte[] mk, string accent, IVaultRandom random)
	{
		return Seal(mk, Encoding.UTF8.GetBytes(accent), "TFV1-DIRC", random);
	}

	public static string OpenDirColor(byte[] mk, byte[] c)
	{
		return Encoding.UTF8.GetString(Open(mk, c, "TFV1-DIRC"));
	}

	public static (FileCaption Caption, VaultMeta Meta) BuildFileCaption(string id, byte[] mk, byte[] fk, VaultMeta meta, IVaultRandom random, byte[]? k = null)
	{
		VaultMeta vaultMeta = meta.Fitted();
		return (Caption: new FileCaption(id, k ?? WrapFileKey(mk, fk, random), SealMeta(fk, vaultMeta, random)), Meta: vaultMeta);
	}

	internal static void WriteUInt32(Span<byte> dest, uint value)
	{
		BinaryPrimitives.WriteUInt32BigEndian(dest, value);
	}
}
