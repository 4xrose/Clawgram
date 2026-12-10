namespace Clawgram.Core.Cloud;

public sealed record CloudFolder(long ChatId, string Name, string Title, string Accent, bool AccentFromDescription, bool Saved = false)
{
	public string Path => "/" + Name;
}
