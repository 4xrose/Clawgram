using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Clawgram.Core.Cloud;

/// <summary>
/// A set of files that hold byte-identical content (same content checksum and
/// same size), ordered oldest first. Deleting every copy but the first would
/// reclaim <see cref="ReclaimableBytes"/>.
/// </summary>
public sealed record DuplicateGroup(string ChecksumPrefix, long SizeBytes, IReadOnlyList<CloudFile> Files)
{
	/// <summary>Number of stored copies in this group (always two or more).</summary>
	public int Copies => Files.Count;

	/// <summary>Bytes that would be freed by keeping a single copy.</summary>
	public long ReclaimableBytes => SizeBytes * (Copies - 1);

	/// <summary>Display name taken from the oldest copy.</summary>
	public string Name => Files.Count == 0 ? string.Empty : CloudLibrary.KeyName(Files[0]);
}

/// <summary>Result of a duplicate scan over a cloud listing.</summary>
public sealed record DuplicateReport(IReadOnlyList<DuplicateGroup> Groups)
{
	/// <summary>An empty report.</summary>
	public static DuplicateReport Empty { get; } = new(Array.Empty<DuplicateGroup>());

	/// <summary>True when nothing is stored twice.</summary>
	public bool IsEmpty => Groups.Count == 0;

	/// <summary>Number of distinct duplicate sets.</summary>
	public int GroupCount => Groups.Count;

	/// <summary>Number of files that are redundant copies (total files minus one per group).</summary>
	public int ExtraCopies => Groups.Sum((DuplicateGroup g) => g.Copies - 1);

	/// <summary>Total bytes that could be reclaimed.</summary>
	public long ReclaimableBytes => Groups.Sum((DuplicateGroup g) => g.ReclaimableBytes);

	/// <summary>Total files involved in duplicate sets.</summary>
	public int FileCount => Groups.Sum((DuplicateGroup g) => g.Copies);
}

/// <summary>
/// Finds files stored more than once. Two files are considered identical when
/// they carry the same content checksum prefix <em>and</em> the same byte size;
/// the size check keeps a (theoretical) checksum-prefix collision from being
/// reported as a duplicate.
/// </summary>
/// <remarks>
/// Only complete, non-zero-length logical files take part. Split uploads are
/// evaluated as a single logical file: their individual parts are skipped so a
/// 5-part upload is never reported as five duplicates of itself.
/// </remarks>
public static class DuplicateFinder
{
	/// <summary>Shortest checksum prefix accepted as a reliable content identity.</summary>
	public const int MinimumChecksumLength = 8;

	/// <summary>Scans <paramref name="files"/> and returns groups ordered by largest saving first.</summary>
	public static DuplicateReport Find(IEnumerable<CloudFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		Dictionary<string, List<CloudFile>> buckets = new(StringComparer.Ordinal);
		HashSet<long> seenMessages = new();

		foreach (CloudFile file in files)
		{
			if (!IsCandidate(file))
			{
				continue;
			}
			string key = KeyOf(file)!;
			if (!seenMessages.Add(file.MessageId))
			{
				continue;
			}
			if (!buckets.TryGetValue(key, out List<CloudFile>? bucket))
			{
				bucket = new List<CloudFile>();
				buckets.Add(key, bucket);
			}
			bucket.Add(file);
		}

		List<DuplicateGroup> groups = new();
		foreach (KeyValuePair<string, List<CloudFile>> pair in buckets)
		{
			if (pair.Value.Count < 2)
			{
				continue;
			}
			List<CloudFile> ordered = pair.Value
				.OrderBy((CloudFile f) => f.Date)
				.ThenBy((CloudFile f) => f.VirtualPath, StringComparer.OrdinalIgnoreCase)
				.ToList();
			groups.Add(new DuplicateGroup(ChecksumOf(ordered[0]), ordered[0].SizeBytes, ordered));
		}

		groups.Sort(CompareGroups);
		if (groups.Count == 0)
		{
			return DuplicateReport.Empty;
		}
		return new DuplicateReport(groups);
	}

	/// <summary>
	/// Identity key for a file's content, or <see langword="null"/> when the file
	/// cannot be compared (no checksum, too short, or unusable size).
	/// </summary>
	public static string? KeyOf(CloudFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		string? prefix = ChecksumOf(file);
		if (prefix == null)
		{
			return null;
		}
		return prefix + "|" + file.SizeBytes.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Normalised checksum prefix of a file, or <see langword="null"/> when absent/too short.</summary>
	public static string? ChecksumOf(CloudFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		string? prefix = file.Metadata.ChecksumPrefix;
		if (string.IsNullOrWhiteSpace(prefix))
		{
			return null;
		}

		prefix = prefix.Trim().ToUpperInvariant();
		if (prefix.Length < MinimumChecksumLength)
		{
			return null;
		}
		return prefix;
	}

	/// <summary>True when a file is a complete, non-empty, non-part file with a usable checksum.</summary>
	public static bool IsCandidate(CloudFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		if (file.Metadata.PartIndex.HasValue)
		{
			// Individual part of a split upload: the logical file represents it.
			return false;
		}
		if (!file.IsComplete)
		{
			return false;
		}
		if (file.SizeBytes <= 0)
		{
			return false;
		}
		return ChecksumOf(file) != null;
	}

	private static int CompareGroups(DuplicateGroup a, DuplicateGroup b)
	{
		int byBytes = b.ReclaimableBytes.CompareTo(a.ReclaimableBytes);
		if (byBytes != 0)
		{
			return byBytes;
		}
		return string.CompareOrdinal(a.ChecksumPrefix, b.ChecksumPrefix);
	}
}