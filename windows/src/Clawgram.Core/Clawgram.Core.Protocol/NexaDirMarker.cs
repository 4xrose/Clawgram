using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Clawgram.Core.Protocol;

public sealed record NexaDirMarker(string Id, string VirtualPath, long CreatedAt, string? Accent = null)
{
	public const string Tag = "#NEXADIR";

	private static readonly Regex TagLine = new Regex("#NEXADIR\\s+v(\\d+)\\s+(.*)", RegexOptions.CultureInvariant);

	private static readonly Regex AccentPattern = new Regex("^[A-Z]{2,16}$", RegexOptions.CultureInvariant);

	public string ToText()
	{
		string value = VirtualPath.Trim('/');
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("#NEXADIR").Append(" v1");
		stringBuilder.Append(" id:").Append(Id);
		stringBuilder.Append(" p:").Append(NexaFileMetadata.EncodePath(VirtualPath));
		stringBuilder.Append(" t:").Append(CreatedAt);
		if (Accent != null && AccentPattern.IsMatch(Accent))
		{
			stringBuilder.Append(" a:").Append(Accent);
		}
		return $"\ud83d\udcc1 {value} — Clawgram subfolder\n{stringBuilder}";
	}

	public static NexaDirMarker? Parse(string? text, bool allowTopLevel = false)
	{
		if (string.IsNullOrWhiteSpace(text) || !text.Contains("#NEXADIR", StringComparison.Ordinal))
		{
			return null;
		}
		string text2 = text.Split('\n').LastOrDefault((string l) => l.Contains("#NEXADIR", StringComparison.Ordinal));
		if (text2 == null)
		{
			return null;
		}
		Match match = TagLine.Match(text2);
		if (!match.Success)
		{
			return null;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] array = match.Groups[2].Value.Split(' ');
		foreach (string text3 in array)
		{
			int num2 = text3.IndexOf(':');
			if (num2 > 0 && num2 != text3.Length - 1)
			{
				dictionary[text3.Substring(0, num2)] = text3.Substring(num2 + 1);
			}
		}
		if (!dictionary.TryGetValue("id", out var value))
		{
			return null;
		}
		string text4 = (dictionary.TryGetValue("p", out var value2) ? NexaFileMetadata.DecodePath(value2) : null);
		if (text4 == null || !text4.StartsWith('/'))
		{
			return null;
		}
		string text5 = text4.Trim('/');
		if (text5.Length == 0)
		{
			return null;
		}
		if (text5.Split('/').Length < (allowTopLevel ? 1 : 2))
		{
			return null;
		}
		long createdAt = ((dictionary.TryGetValue("t", out var value3) && long.TryParse(value3, out var result)) ? result : 0);
		string accent = ((dictionary.TryGetValue("a", out var value4) && AccentPattern.IsMatch(value4)) ? value4 : null);
		return new NexaDirMarker(value, text4.TrimEnd('/'), createdAt, accent);
	}
}
