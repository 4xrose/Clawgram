using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Clawgram.Core.Protocol;

public sealed record NexaFileMetadata(string Id, string VirtualPath, string? ChecksumPrefix, long UploadedAt, int Version = 1, string? UserCaption = null, long? StarredAt = null, string? GroupId = null, int? PartIndex = null, int? PartCount = null, long? TotalSize = null, string? GroupChecksum = null)
{
	public bool IsStarred => StarredAt.HasValue;

	public bool IsPart
	{
		get
		{
			if (GroupId != null && PartIndex.HasValue)
			{
				return PartCount.HasValue;
			}
			return false;
		}
	}

	public string Name => PathUtil.NameOf(VirtualPath);

	public string Parent => PathUtil.ParentOf(VirtualPath);

	public const string Tag = "#NEXAFILE";

	public const int CurrentVersion = 1;

	public const int MaxCaptionLength = 1024;

	private const int SeparatorLength = 2;

	private static readonly Regex TagLine = new Regex("#NEXAFILE\\s+v(\\d+)\\s+(.*)", RegexOptions.CultureInvariant);

	private static readonly Regex Base64UrlSafe = new Regex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant);

	private static readonly Regex GroupIdPattern = new Regex("^[A-Za-z0-9_-]{4,64}$", RegexOptions.CultureInvariant);

	public static string PartSuffix(int index)
	{
		return "." + index.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0');
	}

	public string ToCaption()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("#NEXAFILE");
		stringBuilder.Append(" v").Append(Version);
		stringBuilder.Append(" id:").Append(Id);
		stringBuilder.Append(" p:").Append(EncodePath(VirtualPath));
		if (ChecksumPrefix != null)
		{
			stringBuilder.Append(" s:").Append(ChecksumPrefix);
		}
		stringBuilder.Append(" t:").Append(UploadedAt);
		if (StarredAt.HasValue)
		{
			stringBuilder.Append(" star:").Append(StarredAt.Value);
		}
		if (GroupId != null && PartIndex.HasValue && PartCount.HasValue)
		{
			stringBuilder.Append(" g:").Append(GroupId);
			stringBuilder.Append(" pi:").Append(PartIndex.Value);
			stringBuilder.Append(" pn:").Append(PartCount.Value);
			if (TotalSize.HasValue)
			{
				stringBuilder.Append(" ts:").Append(TotalSize.Value);
			}
			if (GroupChecksum != null)
			{
				stringBuilder.Append(" gs:").Append(GroupChecksum);
			}
		}
		if (!string.IsNullOrWhiteSpace(UserCaption))
		{
			return $"{UserCaption}\n\n{stringBuilder}";
		}
		return stringBuilder.ToString();
	}

	public string ToCaptionWithinLimit()
	{
		string text = ToCaption();
		if (text.Length <= 1024)
		{
			return text;
		}
		if (string.IsNullOrWhiteSpace(UserCaption))
		{
			return text;
		}
		string userCaption = UserCaption;
		string text2 = (this with
		{
			UserCaption = null
		}).ToCaption();
		int num = 1024 - text2.Length - 2;
		if (num <= 1)
		{
			return text2;
		}
		return Take(userCaption, num - 1) + "…\n\n" + text2;
	}

	public static string EncodePath(string path)
	{
		return Convert.ToBase64String(Encoding.UTF8.GetBytes(path)).TrimEnd('=').Replace('+', '-')
			.Replace('/', '_');
	}

	public static string? DecodePath(string? encoded)
	{
		if (string.IsNullOrEmpty(encoded) || !Base64UrlSafe.IsMatch(encoded))
		{
			return null;
		}
		string text = encoded.Replace('-', '+').Replace('_', '/');
		switch (text.Length % 4)
		{
		case 1:
			return null;
		case 2:
			text += "==";
			break;
		case 3:
			text += "=";
			break;
		}
		byte[] array;
		try
		{
			array = Convert.FromBase64String(text);
		}
		catch (FormatException)
		{
			return null;
		}
		if (array.Length == 0)
		{
			return null;
		}
		string text2 = Encoding.UTF8.GetString(array);
		if (!text2.Contains('\ufffd'))
		{
			return text2;
		}
		return null;
	}

	public static NexaFileMetadata? Parse(string? caption)
	{
		if (string.IsNullOrWhiteSpace(caption) || !caption.Contains("#NEXAFILE", StringComparison.Ordinal))
		{
			return null;
		}
		string[] array = caption.Split(new string[3] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
		int num = Array.FindLastIndex(array, (string l) => l.Contains("#NEXAFILE", StringComparison.Ordinal));
		if (num < 0)
		{
			return null;
		}
		Match match = TagLine.Match(array[num]);
		if (!match.Success)
		{
			return null;
		}
		if (!int.TryParse(match.Groups[1].Value, out var result))
		{
			return null;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] array2 = match.Groups[2].Value.Split(' ');
		foreach (string text in array2)
		{
			int num3 = text.IndexOf(':');
			if (num3 >= 0)
			{
				string text2 = text.Substring(0, num3);
				string text3 = text.Substring(num3 + 1);
				if (text2.Length != 0 && text3.Length != 0)
				{
					dictionary[text2] = text3;
				}
			}
		}
		if (!dictionary.TryGetValue("id", out var value))
		{
			return null;
		}
		if (!dictionary.TryGetValue("p", out var value2))
		{
			return null;
		}
		string text4 = DecodePath(value2);
		if (text4 == null)
		{
			return null;
		}
		string text5 = string.Join("\n", array.Take(num)).Trim();
		long? starredAt = null;
		if (dictionary.TryGetValue("star", out var value3) && long.TryParse(value3, out var result2) && result2 > 0)
		{
			starredAt = result2;
		}
		NexaFileMetadata nexaFileMetadata = new NexaFileMetadata(value, text4, dictionary.GetValueOrDefault("s"), (dictionary.TryGetValue("t", out var value4) && long.TryParse(value4, out var result3)) ? result3 : 0, result, (text5.Length == 0) ? null : text5, starredAt, (dictionary.TryGetValue("g", out var value5) && GroupIdPattern.IsMatch(value5)) ? value5 : null, (dictionary.TryGetValue("pi", out var value6) && int.TryParse(value6, out var result4) && result4 >= 1) ? new int?(result4) : ((int?)null), (dictionary.TryGetValue("pn", out var value7) && int.TryParse(value7, out var result5) && result5 >= 1) ? new int?(result5) : ((int?)null), (dictionary.TryGetValue("ts", out var value8) && long.TryParse(value8, out var result6) && result6 > 0) ? new long?(result6) : ((long?)null), dictionary.GetValueOrDefault("gs"));
		if (nexaFileMetadata.GroupId != null && (!nexaFileMetadata.PartIndex.HasValue || !nexaFileMetadata.PartCount.HasValue || nexaFileMetadata.PartIndex > nexaFileMetadata.PartCount))
		{
			nexaFileMetadata = nexaFileMetadata with
			{
				GroupId = null,
				PartIndex = null,
				PartCount = null,
				TotalSize = null,
				GroupChecksum = null
			};
		}
		return nexaFileMetadata;
	}

	public static string BuildCaption(string id, string virtualPath, string? checksumPrefix, long uploadedAt, string? userCaption = null)
	{
		string text = new NexaFileMetadata(id, virtualPath, checksumPrefix, uploadedAt).ToCaption();
		if (string.IsNullOrWhiteSpace(userCaption))
		{
			return text;
		}
		int num = 1024 - text.Length - 2;
		if (num <= 0)
		{
			return text;
		}
		return ((userCaption.Length > num) ? (Take(userCaption, num - 1) + "…") : userCaption) + "\n\n" + text;
	}

	private static string Take(string s, int n)
	{
		if (n < s.Length)
		{
			return s.Substring(0, Math.Max(0, n));
		}
		return s;
	}
}