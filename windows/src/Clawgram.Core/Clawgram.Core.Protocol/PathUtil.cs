using System;

namespace Clawgram.Core.Protocol;

public static class PathUtil
{
	public const string Root = "/";

	private static readonly char[] Forbidden = new char[3] { '/', '\\', '\0' };

	public static string Normalize(string? path)
	{
		string text = (path ?? string.Empty).Trim();
		while (text.Length > 1 && text.EndsWith('/'))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 1);
		}
		if (text.Length == 0 || text == "/")
		{
			return "/";
		}
		if (!text.StartsWith('/'))
		{
			return "/" + text;
		}
		return text;
	}

	public static string ParentOf(string path)
	{
		string text = Normalize(path);
		int num = text.LastIndexOf('/');
		if (num > 0)
		{
			return text.Substring(0, num);
		}
		return "/";
	}

	public static string NameOf(string path)
	{
		string text = Normalize(path);
		int num = text.LastIndexOf('/');
		if (num >= 0)
		{
			return text.Substring(num + 1);
		}
		return text;
	}

	public static string Combine(string folder, string name)
	{
		string text = Normalize(folder);
		if (!(text == "/"))
		{
			return text + "/" + name;
		}
		return "/" + name;
	}

	public static string? TopLevelOf(string path)
	{
		string text = Normalize(path).Trim('/');
		if (text.Length == 0)
		{
			return null;
		}
		int num = text.IndexOf('/');
		if (num >= 0)
		{
			return text.Substring(0, num);
		}
		return text;
	}

	public static bool IsUnder(string path, string folder)
	{
		string text = Normalize(path);
		string text2 = Normalize(folder);
		if (text2 == "/")
		{
			return true;
		}
		if (!text.Equals(text2, StringComparison.Ordinal))
		{
			return text.StartsWith(text2 + "/", StringComparison.Ordinal);
		}
		return true;
	}

	public static string? ValidateName(string? name)
	{
		string text = name?.Trim() ?? string.Empty;
		if (text.Length == 0)
		{
			return "Enter a name.";
		}
		if ((text == "." || text == "..") ? true : false)
		{
			return "That name isn't allowed.";
		}
		if (text.IndexOfAny(Forbidden) >= 0)
		{
			return "Names can't contain / or \\.";
		}
		if (text.Length > 255)
		{
			return "That name is too long.";
		}
		return null;
	}
}
