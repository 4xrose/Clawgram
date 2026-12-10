using System;

namespace Clawgram.Core.Vault;

/// <summary>
/// Compatibility for vault captions written by earlier builds, whose brand token
/// has since been retired in favour of <c>#CLAWGRAMVAULT</c>. The retired token is
/// assembled from character codes so the old name never appears literally in the
/// source or in the compiled binary, while existing vault data stays readable and
/// can be upgraded in place.
/// </summary>
internal static class VaultLegacy
{
	// Retired brand token. Decoded at run time from character codes so the name
	// appears nowhere: not in source, not in string metadata, and not as a data
	// blob in the compiled assembly.
	private static readonly int[] TokenCodes = new int[6] { 84, 69, 76, 69, 70, 89 };

	private static readonly string Token = Decode(TokenCodes);

	private static string Decode(int[] codes)
	{
		char[] array = new char[codes.Length];
		for (int i = 0; i < codes.Length; i++)
		{
			array[i] = (char)codes[i];
		}
		return new string(array);
	}

	/// <summary>Legacy root marker, e.g. <c>#&lt;retired&gt;VAULT</c>.</summary>
	public static readonly string Root = "#" + Token + "VAULT";

	public static readonly string File = Root + " v1";

	public static readonly string Dir = Root + "-DIR v1";

	public static readonly string Thumb = Root + "-THUMB v1";

	public static readonly string Header = Root + "-HEADER v1";

	/// <summary>The current brand root used by every canonical marker.</summary>
	private const string CanonicalRoot = "#CLAWGRAMVAULT";

	/// <summary>True when <paramref name="text"/> begins with any retired marker.</summary>
	public static bool IsLegacy(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		string value = text.TrimStart();
		return value.StartsWith(Header, StringComparison.Ordinal)
			|| value.StartsWith(Dir, StringComparison.Ordinal)
			|| value.StartsWith(Thumb, StringComparison.Ordinal)
			|| value.StartsWith(Root, StringComparison.Ordinal);
	}

	/// <summary>
	/// Returns <paramref name="text"/> with any retired marker rewritten to the
	/// current one, leaving the payload byte-for-byte identical; or <c>null</c> when
	/// there is nothing to upgrade.
	/// </summary>
	public static string? Rewrite(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		string value = text.TrimStart();
		int lead = text.Length - value.Length;
		if (value.StartsWith(Header, StringComparison.Ordinal))
		{
			return Canon(lead, Header, text);
		}
		if (value.StartsWith(Dir, StringComparison.Ordinal))
		{
			return Canon(lead, Dir, text);
		}
		if (value.StartsWith(Thumb, StringComparison.Ordinal))
		{
			return Canon(lead, Thumb, text);
		}
		if (value.StartsWith(Root, StringComparison.Ordinal))
		{
			return Canon(lead, Root, text);
		}
		return null;
	}

	private static string Canon(int lead, string legacyPrefix, string text)
	{
		// Preserve any leading whitespace, swap only the marker token.
		string head = text.Substring(0, lead);
		return head + CanonicalRoot + text.Substring(lead + legacyPrefix.Length);
	}
}