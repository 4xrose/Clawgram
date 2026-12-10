using System;

namespace Clawgram.Core.Sync;

public sealed record SyncStatus(bool Running, string? CurrentPair, int Pending, DateTimeOffset? LastScanAt, DateTimeOffset? NextScanAt, int Downloading = 0, int Downloaded = 0)
{
	public bool SyncingBack
	{
		get
		{
			if (Running)
			{
				return Downloading > 0;
			}
			return false;
		}
	}
}
