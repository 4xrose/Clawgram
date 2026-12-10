namespace Clawgram.Core.Vault;

public sealed class VaultThrottleState
{
	public int FailedInRow { get; set; }

	public int LockoutLevel { get; set; }

	public long LockoutUntilMs { get; set; }

	public int FailuresSinceLastUnlock { get; set; }
}
