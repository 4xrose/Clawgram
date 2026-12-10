namespace Clawgram.Core.Vault;

public interface IVaultRandom
{
	byte[] NextBytes(int count);
}
