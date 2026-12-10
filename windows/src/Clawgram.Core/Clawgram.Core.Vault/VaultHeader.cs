using System;
using System.Collections.Generic;
using System.Globalization;

namespace Clawgram.Core.Vault;

public sealed record VaultHeader(byte[] Salt, int Iter, byte[] Pw, byte[] RSalt, byte[] Rk, long Created)
{
	public const string Prefix = "#CLAWGRAMVAULT-HEADER v1";

	public string Format()
	{
		return $"{Prefix} salt:{B64Url.Encode(Salt)} iter:{Iter} pw:{B64Url.Encode(Pw)} rsalt:{B64Url.Encode(RSalt)} rk:{B64Url.Encode(Rk)} created:{Created}";
	}

	public static bool IsHeader(string? text)
	{
		string text2 = text?.TrimStart();
		if (text2 == null)
		{
			return false;
		}
		return text2.StartsWith(Prefix, StringComparison.Ordinal) || text2.StartsWith(VaultLegacy.Header, StringComparison.Ordinal);
	}

	private static int MarkerLength(string text)
	{
		if (text.StartsWith(Prefix, StringComparison.Ordinal))
		{
			return Prefix.Length;
		}
		if (text.StartsWith(VaultLegacy.Header, StringComparison.Ordinal))
		{
			return VaultLegacy.Header.Length;
		}
		return -1;
	}

	public static VaultHeader? Parse(string? text)
	{
		if (!IsHeader(text))
		{
			return null;
		}
		try
		{
			string text2 = text.Trim();
			int num = MarkerLength(text2);
			if (num < 0)
			{
				return null;
			}
			Dictionary<string, string> dictionary = VaultFields.Parse(text2.Substring(num));
			string value;
			long result;
			return new VaultHeader(B64Url.Decode(dictionary["salt"]), int.Parse(dictionary["iter"], CultureInfo.InvariantCulture), B64Url.Decode(dictionary["pw"]), B64Url.Decode(dictionary["rsalt"]), B64Url.Decode(dictionary["rk"]), (dictionary.TryGetValue("created", out value) && long.TryParse(value, out result)) ? result : 0);
		}
		catch (Exception ex) when ((ex is KeyNotFoundException || ex is FormatException || ex is OverflowException || ex is VaultCryptoException) ? true : false)
		{
			return null;
		}
	}

	public bool Equals(VaultHeader? other)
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
