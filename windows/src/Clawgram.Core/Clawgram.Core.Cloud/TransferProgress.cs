using System;

namespace Clawgram.Core.Cloud;

public sealed record TransferProgress(long Transferred, long Total)
{
	public double Fraction
	{
		get
		{
			if (Total > 0)
			{
				return Math.Clamp((double)Transferred / (double)Total, 0.0, 1.0);
			}
			return 0.0;
		}
	}
}
