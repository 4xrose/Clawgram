namespace Clawgram.Core.Vault;

public sealed record VaultRawMessage(long MessageId, long Date, bool IsPinned, string Text, VaultRawDocument? Document);
