using System.Collections.Generic;

namespace Clawgram.Core.Protocol;

public static class AccentColors
{
	public sealed record Swatch(string Dot, string Front, string Back);

	public static readonly IReadOnlyDictionary<string, Swatch> All = new Dictionary<string, Swatch>
	{
		["MINT"] = new Swatch("#5B8CFF", "#8AADFF", "#3F6FE8"),
		["PEACH"] = new Swatch("#FF9F5A", "#FFC08F", "#E47F35"),
		["PURPLE"] = new Swatch("#9B7BFF", "#BEA8FF", "#7A58E8"),
		["BLUE"] = new Swatch("#42A5F5", "#86C8FA", "#1E88E5"),
		["ROSE"] = new Swatch("#FF6B8B", "#FF9DB2", "#E84C70"),
		["AMBER"] = new Swatch("#F5B83D", "#FAD47F", "#DA9A1E"),
		["TEAL"] = new Swatch("#2EC4B6", "#7CDCD2", "#1BA396"),
		["INDIGO"] = new Swatch("#5C6BC0", "#8E99D8", "#3F4FA8"),
		["FOREST"] = new Swatch("#43A867", "#82CB9A", "#2E8A4F"),
		["SLATE"] = new Swatch("#78808C", "#A6ADB6", "#5B6370")
	};

	public static Swatch For(string? accent)
	{
		if (!All.TryGetValue(FolderProtocol.NormalizeAccent(accent), out Swatch value))
		{
			return All["MINT"];
		}
		return value;
	}

	public static string DisplayName(string accent)
	{
		if (accent == "MINT")
		{
			return "Clawgram blue";
		}
		return char.ToUpperInvariant(accent[0]) + accent.Substring(1).ToLowerInvariant();
	}
}
