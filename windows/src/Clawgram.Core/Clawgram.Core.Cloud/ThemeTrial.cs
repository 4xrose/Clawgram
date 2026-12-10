using System;

namespace Clawgram.Core.Cloud;

public static class ThemeTrial
{
	public static readonly TimeSpan Duration = TimeSpan.FromMinutes(10L);

	public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(15L);

	private static long DurationMs => (long)Duration.TotalMilliseconds;

	private static long SkewMs => (long)MaxFutureSkew.TotalMilliseconds;

	public static ThemeTrialState StateOf(long? startedAt, long now)
	{
		if (startedAt.HasValue)
		{
			long valueOrDefault = startedAt.GetValueOrDefault();
			if (valueOrDefault - now > SkewMs)
			{
				return ThemeTrialState.Expired;
			}
			if (now - valueOrDefault >= DurationMs)
			{
				return ThemeTrialState.Expired;
			}
			return ThemeTrialState.Active;
		}
		return ThemeTrialState.Available;
	}

	public static TimeSpan Remaining(long? startedAt, long now)
	{
		if (StateOf(startedAt, now) != ThemeTrialState.Active)
		{
			return TimeSpan.Zero;
		}
		return TimeSpan.FromMilliseconds(Math.Clamp(startedAt.Value + DurationMs - now, 0L, DurationMs));
	}

	public static string Format(TimeSpan remaining)
	{
		if (remaining < TimeSpan.Zero)
		{
			remaining = TimeSpan.Zero;
		}
		long num = (long)Math.Ceiling(remaining.TotalSeconds);
		return $"{num / 60}:{num % 60:00}";
	}

	public static bool GlassAllowed(bool pro, ThemeTrialState state)
	{
		if (!pro)
		{
			return state == ThemeTrialState.Active;
		}
		return true;
	}

	public static long? MirrorLocal(ThemeTrialStatus status, long localNow)
	{
		long? startedAt = status.StartedAt;
		if (startedAt.HasValue)
		{
			long valueOrDefault = startedAt.GetValueOrDefault();
			long val = valueOrDefault - (status.ServerNow - localNow);
			if (status.Expired)
			{
				return Math.Min(val, localNow - DurationMs);
			}
			long num = Math.Clamp(status.RemainingMs, 0L, DurationMs);
			return localNow - (DurationMs - num);
		}
		return null;
	}

	public static long? Merge(long? local, long? mirroredServer)
	{
		return mirroredServer ?? local;
	}
}
