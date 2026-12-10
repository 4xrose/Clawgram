using System;

namespace Clawgram.Core.Vault;

public static class DirMessage
{
	public const string Prefix = "#CLAWGRAMVAULT-DIR v1";

	public static string Format(byte[] d, byte[]? c = null)
	{
		if (c != null)
		{
			return $"{Prefix} d:{B64Url.Encode(d)} c:{B64Url.Encode(c)}";
		}
		return Prefix + " d:" + B64Url.Encode(d);
	}

	/// <summary>Length of the matching marker (current or retired) plus the space, or -1.</summary>
	private static int MarkerLength(string? text)
	{
		if (text == null)
		{
			return -1;
		}
		if (text.StartsWith(Prefix + " ", StringComparison.Ordinal))
		{
			return Prefix.Length;
		}
		if (text.StartsWith(VaultLegacy.Dir + " ", StringComparison.Ordinal))
		{
			return VaultLegacy.Dir.Length;
		}
		return -1;
	}

	public static byte[]? ParseColor(string? text)
	{
		string text2 = text?.Trim();
		int num = MarkerLength(text2);
		if (num < 0)
		{
			return null;
		}
		try
		{
			string value;
			return VaultFields.Parse(text2.Substring(num)).TryGetValue("c", out value) ? B64Url.Decode(value) : null;
		}
		catch (VaultCryptoException)
		{
			return null;
		}
	}

	public static byte[]? Parse(string? text)
	{
		string text2 = text?.Trim();
		int num = MarkerLength(text2);
		if (num < 0)
		{
			return null;
		}
		try
		{
			string value;
			return VaultFields.Parse(text2.Substring(num)).TryGetValue("d", out value) ? B64Url.Decode(value) : null;
		}
		catch (VaultCryptoException)
		{
			return null;
		}
	}
}
