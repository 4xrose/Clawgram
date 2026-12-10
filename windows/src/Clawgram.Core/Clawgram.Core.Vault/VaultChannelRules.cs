using System;

namespace Clawgram.Core.Vault;

public static class VaultChannelRules
{
	public const string AboutTag = "#CLAWGRAMVAULT";

	public const string ChannelTitle = "Clawgram Vault";

	public const string ChannelDescription = "#CLAWGRAMVAULT v1\nEnd-to-end encrypted Clawgram Private Vault. Do not post here or edit this text.";

	public static bool IsVaultAbout(string? about)
	{
		if (about == null)
		{
			return false;
		}
		return about.Contains(AboutTag, StringComparison.Ordinal) || about.Contains(VaultLegacy.Root, StringComparison.Ordinal);
	}

	public static bool IsVaultText(string? text)
	{
		string text2 = text?.TrimStart();
		if (text2 == null)
		{
			return false;
		}
		return text2.StartsWith(AboutTag, StringComparison.Ordinal) || text2.StartsWith(VaultLegacy.Root, StringComparison.Ordinal);
	}
}
