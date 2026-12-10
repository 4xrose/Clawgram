using System;
using System.Collections.Generic;

namespace Clawgram.Core.Sync;

public sealed class SyncPair
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string LocalPath { get; set; } = "";

	public string CloudPath { get; set; } = "/";

	public bool IncludeSubfolders { get; set; } = true;

	public bool Paused { get; set; }

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

	public DateTimeOffset? LastRunAt { get; set; }

	public string? LastStatus { get; set; }

	public bool LastRunFailed { get; set; }

	public int UploadedTotal { get; set; }

	public HashSet<string> Known { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public bool SyncBack { get; set; }

	public HashSet<string> HandledCloudIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

	public int DownloadedTotal { get; set; }
}
