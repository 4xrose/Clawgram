using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Cloud;

public sealed record CloudFile(NexaFileMetadata Metadata, string VirtualPath, long ChatId, long MessageId, int FileId, string? RemoteUniqueId, long SizeBytes, string FileName, string? MimeType, DateTimeOffset Date, string? LocalPath, int? ThumbnailFileId, string? ThumbnailPath, byte[]? MiniThumbnail, IReadOnlyList<CloudFile>? Parts = null, int ExpectedParts = 0)
{
	public string Parent => PathUtil.ParentOf(VirtualPath);

	public bool IsStarred => Metadata.IsStarred;

	public bool IsSplit
	{
		get
		{
			IReadOnlyList<CloudFile> parts = Parts;
			if (parts != null)
			{
				return parts.Count > 0;
			}
			return false;
		}
	}

	public bool IsComplete
	{
		get
		{
			if (IsSplit)
			{
				if (Parts.Count == ExpectedParts)
				{
					return Parts.Select((CloudFile p, int i) => p.Metadata.PartIndex == i + 1).All((bool ok) => ok);
				}
				return false;
			}
			return true;
		}
	}

	public IReadOnlyList<CloudFile> Messages
	{
		get
		{
			if (!IsSplit)
			{
				return new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(this);
			}
			return Parts;
		}
	}
}
