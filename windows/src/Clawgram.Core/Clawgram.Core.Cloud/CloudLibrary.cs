using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Cloud;

/// <summary>
/// Framework-agnostic helpers over <see cref="CloudFile"/> lists: filtering by
/// name/caption, ordering, and splitting a listing into folders and files.
/// Extracted from the WinUI layer so it can be unit-tested without a UI.
/// </summary>
public static class CloudLibrary
{
	/// <summary>Default sort applied when nothing else is configured.</summary>
	public const CloudSortField DefaultSort = CloudSortField.Date;

	public static bool Matches(CloudFile file, string? query)
	{
		ArgumentNullException.ThrowIfNull(file);
		if (string.IsNullOrWhiteSpace(query))
		{
			return true;
		}
		string text = query.Trim();
		if (file.FileName.Contains(text, StringComparison.CurrentCultureIgnoreCase))
		{
			return true;
		}
		return file.Metadata.UserCaption?.Contains(text, StringComparison.CurrentCultureIgnoreCase) ?? false;
	}

	/// <summary>Filters files whose name or user caption contains <paramref name="query"/>.</summary>
	public static IEnumerable<CloudFile> Filter(IEnumerable<CloudFile> files, string? query)
	{
		ArgumentNullException.ThrowIfNull(files);
		if (string.IsNullOrWhiteSpace(query))
		{
			return files;
		}
		string text = query.Trim();
		return files.Where((CloudFile f) => Matches(f, text));
	}

	/// <summary>Orders files by <paramref name="field"/>/<paramref name="descending"/>.</summary>
	public static IOrderedEnumerable<CloudFile> Sort(IEnumerable<CloudFile> files, CloudSortField field, bool descending)
	{
		ArgumentNullException.ThrowIfNull(files);
		return field switch
		{
			CloudSortField.Name => descending
				? files.OrderByDescending(KeyName, StringComparer.CurrentCultureIgnoreCase)
				: files.OrderBy(KeyName, StringComparer.CurrentCultureIgnoreCase),
			CloudSortField.Size => descending
				? files.OrderByDescending((CloudFile f) => f.SizeBytes)
				: files.OrderBy((CloudFile f) => f.SizeBytes),
			_ => descending
				? files.OrderByDescending((CloudFile f) => f.Date)
				: files.OrderBy((CloudFile f) => f.Date),
		};
	}

	/// <summary>Logical name of a file, falling back to the path leaf.</summary>
	public static string KeyName(CloudFile file)
	{
		ArgumentNullException.ThrowIfNull(file);
		if (!string.IsNullOrEmpty(file.FileName))
		{
			return file.FileName;
		}
		return PathUtil.NameOf(file.VirtualPath);
	}
}
