namespace Clawgram.Core.Vault;

public enum VaultState
{
	Unknown,
	Checking,
	NotConnected,
	NeedsSetup,
	Locked,
	Unlocked,
	Error
}
