namespace Clawgram.Core.Sync;

public sealed record SyncBackDecision(SyncBackAction Action, string? TargetPath = null)
{
	public bool MarkHandled
	{
		get
		{
			SyncBackAction action = Action;
			if ((uint)(action - 2) <= 1u)
			{
				return true;
			}
			return false;
		}
	}
}
