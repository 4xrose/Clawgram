using System;

namespace Clawgram.Core.Sync;

public static class FreeUpSpacePolicy
{
	public static bool ShouldRecycle(bool enabled, bool isPro, bool verified, long sizeBefore, DateTime mtimeBeforeUtc, long storedBytes, long? sizeNow, DateTime? mtimeNowUtc)
	{
		if (!enabled || !isPro || !verified)
		{
			return false;
		}
		if (sizeBefore <= 0 || storedBytes != sizeBefore)
		{
			return false;
		}
		if (sizeNow == sizeBefore)
		{
			return mtimeNowUtc == mtimeBeforeUtc;
		}
		return false;
	}
}
