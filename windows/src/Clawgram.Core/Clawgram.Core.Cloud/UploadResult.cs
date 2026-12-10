namespace Clawgram.Core.Cloud;

public sealed record UploadResult(UploadOutcome Outcome, string VirtualPath, long MessageId, long StoredBytes = -1L, string? CloudId = null);
