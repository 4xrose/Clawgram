using System;

namespace Clawgram.Core.Vault;

public static class B64Url
{
	public static string Encode(ReadOnlySpan<byte> bytes)
	{
		return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-')
			.Replace('/', '_');
	}

	public static byte[] Decode(string text)
	{
		string text2 = text.Trim().TrimEnd('=').Replace('-', '+')
			.Replace('_', '/');
		switch (text2.Length % 4)
		{
		case 2:
			text2 += "==";
			break;
		case 3:
			text2 += "=";
			break;
		case 1:
			throw new VaultCryptoException("Bad base64");
		}
		try
		{
			return Convert.FromBase64String(text2);
		}
		catch (FormatException inner)
		{
			throw new VaultCryptoException("Bad base64", inner);
		}
	}
}
