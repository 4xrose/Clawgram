using System.Security.Cryptography;

namespace Clawgram.Core.Vault;

public sealed class SecureVaultRandom : IVaultRandom
{
	public static readonly SecureVaultRandom Instance = new SecureVaultRandom();

	public byte[] NextBytes(int count)
	{
		return RandomNumberGenerator.GetBytes(count);
	}
}
