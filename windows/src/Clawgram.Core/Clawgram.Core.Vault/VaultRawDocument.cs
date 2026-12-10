namespace Clawgram.Core.Vault;

public sealed record VaultRawDocument(int FileId, long Size, string FileName, string? LocalPath);
