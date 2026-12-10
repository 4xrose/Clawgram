namespace Clawgram.Core.Sync;

public enum SyncBackAction
{
	Download,
	SkipHandled,
	SkipOwnUpload,
	SkipSameSize,
	SkipOutside
}
