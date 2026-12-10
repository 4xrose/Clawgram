namespace Clawgram.Core.Cloud;

public sealed record CloudFolderEntry(string Name, string Path, string Accent, CloudFolder? Group, int FileCount);
