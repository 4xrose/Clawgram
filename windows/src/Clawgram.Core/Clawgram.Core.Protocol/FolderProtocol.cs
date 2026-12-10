using System;
using System.Collections.Generic;
using System.Linq;

namespace Clawgram.Core.Protocol;

public static class FolderProtocol
{
	public const string FolderMarker = "#NEXAFOLDER";

	public const string TitlePrefix = "\ud83d\udcc1 ";

	public const string AccentTag = "accent:";

	public const string DefaultAccent = "MINT";

	public const int FreeMaxFolders = 2;

	private static readonly string[] AccentPalette = new string[3] { "MINT", "PURPLE", "PEACH" };

	public static readonly IReadOnlyList<string> ValidAccents = new _003C_003Ez__ReadOnlyArray<string>(new string[10] { "MINT", "PEACH", "PURPLE", "BLUE", "ROSE", "AMBER", "TEAL", "INDIGO", "FOREST", "SLATE" });

	public static readonly IReadOnlyList<string> FreeAccents = new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "MINT", "PEACH", "PURPLE" });

	private const long ChannelIdOffset = 1000000000000L;

	public static string FolderTitle(string name)
	{
		return "\ud83d\udcc1 " + name;
	}

	public static string TitleToName(string title)
	{
		if (!title.StartsWith("\ud83d\udcc1 ", StringComparison.Ordinal))
		{
			return title;
		}
		return title.Substring("\ud83d\udcc1 ".Length);
	}

	public static bool IsFolderTitle(string? title)
	{
		return title?.StartsWith("\ud83d\udcc1 ", StringComparison.Ordinal) ?? false;
	}

	public static string NewFolderDescription(string accent)
	{
		return "#NEXAFOLDER Clawgram folder accent:" + NormalizeAccent(accent);
	}

	public static string NormalizeAccent(string? accent)
	{
		string text = (accent ?? string.Empty).ToUpperInvariant();
		if (!ValidAccents.Contains(text))
		{
			return "MINT";
		}
		return text;
	}

	public static bool IsFreeAccent(string accent)
	{
		return FreeAccents.Contains(accent.ToUpperInvariant());
	}

	public static string AccentForChat(long chatId)
	{
		long num = RawChannelId(chatId);
		int num2 = AccentPalette.Length;
		long num3 = (num % num2 + num2) % num2;
		return AccentPalette[num3];
	}

	private static long RawChannelId(long chatId)
	{
		long num = ((chatId < 0) ? (-chatId) : chatId);
		if (num <= 1000000000000L)
		{
			return num;
		}
		return num - 1000000000000L;
	}

	public static (string Accent, bool FromDescription) ParseAccent(string? description)
	{
		string text = description ?? string.Empty;
		int num = text.IndexOf("accent:", StringComparison.Ordinal);
		if (num < 0)
		{
			return (Accent: "MINT", FromDescription: false);
		}
		string text2 = text.Substring(num + "accent:".Length);
		int i;
		for (i = 0; i < text2.Length && IsTokenChar(text2[i]); i++)
		{
		}
		string text3 = text2.Substring(0, i).ToUpperInvariant();
		if (!ValidAccents.Contains(text3))
		{
			return (Accent: "MINT", FromDescription: false);
		}
		return (Accent: text3, FromDescription: true);
	}

	public static string WithAccentTag(string? description, string accent)
	{
		string text = description ?? string.Empty;
		int num = text.IndexOf("accent:", StringComparison.Ordinal);
		if (num < 0)
		{
			return (text + " accent:" + accent).Trim();
		}
		string text2 = text.Substring(0, num);
		string text3 = text.Substring(num + "accent:".Length);
		int i;
		for (i = 0; i < text3.Length && IsTokenChar(text3[i]); i++)
		{
		}
		return (text2 + "accent:" + accent + text3.Substring(i)).Trim();
	}

	private static bool IsTokenChar(char c)
	{
		if (!char.IsLetterOrDigit(c))
		{
			return c == '_';
		}
		return true;
	}
}
