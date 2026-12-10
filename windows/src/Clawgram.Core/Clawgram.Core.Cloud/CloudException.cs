using System;

namespace Clawgram.Core.Cloud;

public sealed class CloudException : Exception
{
	public CloudException(string message, Exception? inner = null)
		: base(message, inner)
	{
	}
}
