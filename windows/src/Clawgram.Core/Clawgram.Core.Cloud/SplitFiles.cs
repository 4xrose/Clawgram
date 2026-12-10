using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Cloud;

public static class SplitFiles
{
	public const long MiB = 1048576L;

	public const long Headroom = 8388608L;

	public const long SpaceMargin = 67108864L;

	public const int MaxParts = 999;

	public const int GroupIdLength = 20;

	public static long PartSize(long maxBytes)
	{
		return Math.Max(1048576L, (maxBytes - 8388608) / 1048576 * 1048576);
	}

	public static int PartCount(long total, long partSize)
	{
		return (int)((total + partSize - 1) / partSize);
	}

	public static long SizeOfPart(int index, long total, long partSize)
	{
		return Math.Min(partSize, total - (index - 1) * partSize);
	}

	public static string NewGroupId()
	{
		return Guid.NewGuid().ToString("N").Substring(0, 20);
	}

	public static string LogicalPath(string partPath, int partIndex)
	{
		string text = NexaFileMetadata.PartSuffix(partIndex);
		if (!partPath.EndsWith(text, StringComparison.Ordinal))
		{
			return partPath;
		}
		int length = text.Length;
		return partPath.Substring(0, partPath.Length - length);
	}

	public static List<CloudFile> Group(IReadOnlyList<CloudFile> files)
	{
		if (!files.Any(IsLoosePart))
		{
			return (files as List<CloudFile>) ?? files.ToList();
		}
		List<CloudFile> list = new List<CloudFile>();
		Dictionary<string, List<CloudFile>> dictionary = new Dictionary<string, List<CloudFile>>(StringComparer.Ordinal);
		foreach (CloudFile file in files)
		{
			if (!IsLoosePart(file))
			{
				list.Add(file);
				continue;
			}
			string groupId = file.Metadata.GroupId;
			if (!dictionary.TryGetValue(groupId, out var value))
			{
				value = (dictionary[groupId] = new List<CloudFile>());
			}
			value.Add(file);
		}
		foreach (var (id, source) in dictionary)
		{
			List<CloudFile> list4 = (from m in source
				orderby m.Metadata.PartIndex, m.MessageId descending
				select m).DistinctBy((CloudFile m) => m.Metadata.PartIndex).ToList();
			CloudFile cloudFile = list4[0];
			int value2 = cloudFile.Metadata.PartIndex.Value;
			string virtualPath = LogicalPath(cloudFile.Metadata.VirtualPath, value2);
			string text2 = LogicalPath(cloudFile.VirtualPath, value2);
			string fileName = PathUtil.NameOf(text2);
			long sizeBytes = list4.Select((CloudFile m) => m.Metadata.TotalSize).FirstOrDefault((long? t) => t.HasValue && t.GetValueOrDefault() > 0) ?? list4.Sum((CloudFile m) => m.SizeBytes);
			list.Add(cloudFile with
			{
				Metadata = cloudFile.Metadata with
				{
					Id = id,
					VirtualPath = virtualPath,
					ChecksumPrefix = list4.Select((CloudFile m) => m.Metadata.GroupChecksum).FirstOrDefault((string c) => c != null),
					StarredAt = list4.Select((CloudFile m) => m.Metadata.StarredAt).FirstOrDefault((long? s) => s.HasValue),
					UserCaption = list4.Select((CloudFile m) => m.Metadata.UserCaption).FirstOrDefault((string c) => c != null)
				},
				VirtualPath = text2,
				SizeBytes = sizeBytes,
				FileName = fileName,
				MimeType = null,
				Date = list4.Max((CloudFile m) => m.Date),
				LocalPath = null,
				RemoteUniqueId = null,
				ThumbnailFileId = null,
				ThumbnailPath = null,
				MiniThumbnail = null,
				Parts = list4,
				ExpectedParts = cloudFile.Metadata.PartCount.Value
			});
		}
		return list.OrderByDescending((CloudFile f) => f.MessageId).ToList();
	}

	private static bool IsLoosePart(CloudFile f)
	{
		if (!f.IsSplit)
		{
			return f.Metadata.IsPart;
		}
		return false;
	}

	public static int FirstMissingPart(CloudFile file)
	{
		if (!file.IsSplit)
		{
			return 0;
		}
		HashSet<int> hashSet = file.Parts.Select((CloudFile p) => p.Metadata.PartIndex.GetValueOrDefault()).ToHashSet();
		for (int num = 1; num <= file.ExpectedParts; num++)
		{
			if (!hashSet.Contains(num))
			{
				return num;
			}
		}
		return 0;
	}
}
