namespace Clawgram.Pages;

public sealed record BrowserArgs(BrowserMode Mode, string? Path = null, string? Query = null);
