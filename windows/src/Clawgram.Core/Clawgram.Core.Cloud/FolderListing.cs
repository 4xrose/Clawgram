using System.Collections.Generic;

namespace Clawgram.Core.Cloud;

public sealed record FolderListing(string Path, IReadOnlyList<CloudFolderEntry> Folders, IReadOnlyList<CloudFile> Files, bool Truncated);
