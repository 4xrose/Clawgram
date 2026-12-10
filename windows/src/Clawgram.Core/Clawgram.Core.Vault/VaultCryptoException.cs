using System;

namespace Clawgram.Core.Vault;

public sealed class VaultCryptoException : Exception
{
	public VaultCryptoException(string message, Exception? inner = null)
		: base(message, inner)
	{
	}
}
