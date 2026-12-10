using System;

namespace Clawgram.Core.Vault;

public sealed record VaultFile(string Id, VaultMeta Meta, long MessageId, int FileId, long EncryptedSize, long? ThumbMessageId, int? ThumbFileId)
{
	public string Name => Meta.Name;

	public string Folder => Meta.Path;

	public long Size => Meta.Size;

	public DateTimeOffset Added => DateTimeOffset.FromUnixTimeMilliseconds(Meta.Added);
}
