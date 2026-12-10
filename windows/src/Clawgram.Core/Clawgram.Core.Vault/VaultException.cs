using System;

namespace Clawgram.Core.Vault;

public sealed class VaultException : Exception
{
	public VaultException(string message, Exception? inner = null)
		: base(message, inner)
	{
	}
}
