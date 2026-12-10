using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.UI.Xaml.Media;

namespace Clawgram.ViewModels;

public static class FileKinds
{
	private static readonly HashSet<string> Images = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic", ".heif", ".bmp", ".tif", ".tiff",
		".svg", ".avif", ".ico", ".raw", ".cr2", ".nef", ".dng"
	};

	private static readonly HashSet<string> Videos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".mp4", ".mov", ".mkv", ".avi", ".webm", ".m4v", ".3gp", ".wmv", ".flv", ".mpg",
		".mpeg", ".ts"
	};

	private static readonly HashSet<string> Audio = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".mp3", ".wav", ".flac", ".m4a", ".ogg", ".opus", ".aac", ".wma", ".aiff", ".mid",
		".midi"
	};

	private static readonly HashSet<string> Archives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".iso", ".cab" };

	private static readonly HashSet<string> Apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".exe", ".msi", ".msix", ".msixbundle", ".appx", ".apk", ".aab", ".dmg", ".pkg", ".deb",
		".rpm", ".bat", ".cmd", ".ps1"
	};

	private static readonly HashSet<string> Documents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".xls", ".xlsx", ".ods",
		".csv", ".ppt", ".pptx", ".odp", ".epub", ".json", ".xml", ".html", ".htm", ".log",
		".ini", ".yaml", ".yml", ".cs", ".kt", ".java", ".js", ".ts", ".py", ".c",
		".cpp", ".h", ".sql", ".pages", ".key", ".numbers"
	};

	public static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".txt", ".md", ".log", ".csv", ".json", ".xml", ".ini", ".yaml", ".yml", ".cs",
		".kt", ".java", ".js", ".ts", ".py", ".c", ".cpp", ".h", ".sql", ".html",
		".htm", ".css", ".srt", ".bat", ".ps1", ".sh", ".gradle", ".toml", ".properties"
	};

	private static readonly Dictionary<(FileKind, bool), (SolidColorBrush Fg, SolidColorBrush Bg)> Cache = new Dictionary<(FileKind, bool), (SolidColorBrush, SolidColorBrush)>();

	public static FileKind Of(string name, string? mime)
	{
		string extension = Path.GetExtension(name);
		if (mime == null)
		{
			mime = "";
		}
		if (Images.Contains(extension) || mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
		{
			return FileKind.Image;
		}
		if (Videos.Contains(extension) || mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
		{
			return FileKind.Video;
		}
		if (Audio.Contains(extension) || mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
		{
			return FileKind.Audio;
		}
		if (Archives.Contains(extension))
		{
			return FileKind.Archive;
		}
		if (Apps.Contains(extension))
		{
			return FileKind.App;
		}
		if (Documents.Contains(extension) || mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || mime == "application/pdf")
		{
			return FileKind.Document;
		}
		return FileKind.Other;
	}

	public static string ColorOf(FileKind kind)
	{
		return kind switch
		{
			FileKind.Image => "#6CCB98", 
			FileKind.Video => "#A08CFF", 
			FileKind.Audio => "#FF9C5C", 
			FileKind.Document => "#7FA6FF", 
			FileKind.Archive => "#E0BC62", 
			FileKind.App => "#5ED0C6", 
			_ => "#A9A7A2", 
		};
	}

	public static (SolidColorBrush Fg, SolidColorBrush Bg) BrushesOf(FileKind kind)
	{
		if (Cache.TryGetValue((kind, Theme.IsDark), out (SolidColorBrush, SolidColorBrush) value))
		{
			return value;
		}
		string text = Theme.Accent(ColorOf(kind));
		value = (Brushes.Solid("#FF" + text), Brushes.Solid("#" + Theme.ContainerAlpha + text));
		Cache[(kind, Theme.IsDark)] = value;
		return value;
	}

	public static string GlyphOf(string name, FileKind kind)
	{
		switch (Path.GetExtension(name).ToLowerInvariant())
		{
		case ".pdf":
			return "\uea90";
		case ".ods":
		case ".xls":
		case ".csv":
		case ".xlsx":
			return "\ue80a";
		case ".odp":
		case ".ppt":
		case ".pptx":
			return "\ue8fd";
		case ".odt":
		case ".doc":
		case ".rtf":
		case ".docx":
			return "\ue8a5";
		case ".cpp":
		case ".xml":
		case ".sql":
		case ".java":
		case ".json":
		case ".html":
		case ".kt":
		case ".py":
		case ".ts":
		case ".cs":
		case ".js":
		case ".c":
		case ".h":
			return "\ue943";
		default:
			return kind switch
			{
				FileKind.Image => "\ueb9f", 
				FileKind.Video => "\ue714", 
				FileKind.Audio => "\ue8d6", 
				FileKind.Archive => "\uf012", 
				FileKind.App => "\uecaa", 
				FileKind.Document => "\ue8a5", 
				_ => "\ue7c3", 
			};
		}
	}

	public static string Label(FileKind kind)
	{
		return kind switch
		{
			FileKind.Image => "Photos", 
			FileKind.Video => "Videos", 
			FileKind.Audio => "Audio", 
			FileKind.Document => "Documents", 
			FileKind.Archive => "Archives", 
			FileKind.App => "Apps", 
			_ => "Other", 
		};
	}

	public static string Relative(DateTimeOffset when)
	{
		DateTimeOffset dateTimeOffset = when.ToLocalTime();
		TimeSpan timeSpan = DateTimeOffset.Now - dateTimeOffset;
		if (timeSpan < TimeSpan.FromMinutes(1L))
		{
			return "Just now";
		}
		if (timeSpan < TimeSpan.FromHours(1))
		{
			return $"{(int)timeSpan.TotalMinutes} min ago";
		}
		if (timeSpan < TimeSpan.FromHours(2))
		{
			return "1 hour ago";
		}
		if (dateTimeOffset.Date == DateTime.Today)
		{
			return $"{(int)timeSpan.TotalHours} hours ago";
		}
		if (dateTimeOffset.Date == DateTime.Today.AddDays(-1.0))
		{
			return "Yesterday";
		}
		if (timeSpan < TimeSpan.FromDays(7))
		{
			return $"{(int)timeSpan.TotalDays} days ago";
		}
		if (dateTimeOffset.Year != DateTime.Now.Year)
		{
			return dateTimeOffset.ToString("d MMM yyyy");
		}
		return dateTimeOffset.ToString("d MMM");
	}
}
