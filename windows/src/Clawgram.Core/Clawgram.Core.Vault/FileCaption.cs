using System;
using System.Collections.Generic;

namespace Clawgram.Core.Vault;

public sealed record FileCaption(string Id, byte[] K, byte[] M)
{
	public const string Prefix = "#CLAWGRAMVAULT v1";

	public const int MaxCaptionChars = 1024;

	public string Format()
	{
		return $"{Prefix} id:{Id} k:{B64Url.Encode(K)} m:{B64Url.Encode(M)}";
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
		if (text.StartsWith(VaultLegacy.File + " ", StringComparison.Ordinal))
		{
			return VaultLegacy.File.Length;
		}
		return -1;
	}

	public static FileCaption? Parse(string? text)
	{
		string text2 = text?.Trim();
		int num = MarkerLength(text2);
		if (num < 0)
		{
			return null;
		}
		try
		{
			Dictionary<string, string> dictionary = VaultFields.Parse(text2.Substring(num));
			return new FileCaption(dictionary["id"], B64Url.Decode(dictionary["k"]), B64Url.Decode(dictionary["m"]));
		}
		catch (Exception ex) when ((ex is KeyNotFoundException || ex is VaultCryptoException) ? true : false)
		{
			return null;
		}
	}

	public bool Equals(FileCaption? other)
	{
		if ((object)other != null)
		{
			return Format() == other.Format();
		}
		return false;
	}

	public override int GetHashCode()
	{
		return Format().GetHashCode(StringComparison.Ordinal);
	}
}
