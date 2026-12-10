using System;

namespace Clawgram.Core.Vault;

public static class VaultThrottle
{
	public const int FreeAttempts = 5;

	private static readonly TimeSpan[] Delays = new TimeSpan[6]
	{
		TimeSpan.FromSeconds(30L),
		TimeSpan.FromMinutes(1L),
		TimeSpan.FromMinutes(5L),
		TimeSpan.FromMinutes(15L),
		TimeSpan.FromMinutes(30L),
		TimeSpan.FromHours(1)
	};

	public static TimeSpan DelayForLevel(int level)
	{
		return Delays[Math.Clamp(level, 0, Delays.Length - 1)];
	}

	public static TimeSpan Remaining(VaultThrottleState s, long nowMs)
	{
		if (s.LockoutUntilMs <= nowMs)
		{
			return TimeSpan.Zero;
		}
		return TimeSpan.FromMilliseconds(s.LockoutUntilMs - nowMs);
	}

	public static TimeSpan RegisterFailure(VaultThrottleState s, long nowMs)
	{
		s.FailedInRow++;
		s.FailuresSinceLastUnlock++;
		if (s.FailedInRow < 5)
		{
			return TimeSpan.Zero;
		}
		TimeSpan result = DelayForLevel(s.LockoutLevel);
		s.LockoutLevel++;
		s.LockoutUntilMs = nowMs + (long)result.TotalMilliseconds;
		return result;
	}

	public static int AttemptsBeforeDelay(VaultThrottleState s)
	{
		return Math.Max(0, 5 - s.FailedInRow);
	}

	public static int RegisterSuccess(VaultThrottleState s)
	{
		int failuresSinceLastUnlock = s.FailuresSinceLastUnlock;
		s.FailedInRow = 0;
		s.LockoutLevel = 0;
		s.LockoutUntilMs = 0L;
		s.FailuresSinceLastUnlock = 0;
		return failuresSinceLastUnlock;
	}
}
