using System;

namespace Clawgram.Core.Vault;

public static class ThumbCaption
{
	public const string Prefix = "#CLAWGRAMVAULT-THUMB v1";

	public static string Format(string id)
	{
		return Prefix + " of:" + id;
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
		if (text.StartsWith(VaultLegacy.Thumb + " ", StringComparison.Ordinal))
		{
			return VaultLegacy.Thumb.Length;
		}
		return -1;
	}

	public static string? Parse(string? text)
	{
		string text2 = text?.Trim();
		int num = MarkerLength(text2);
		if (num < 0)
		{
			return null;
		}
		if (!VaultFields.Parse(text2.Substring(num)).TryGetValue("of", out string value) || value.Length <= 0)
		{
			return null;
		}
		return value;
	}
}
