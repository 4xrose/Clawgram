namespace Clawgram.Core.Td;

public sealed record SessionConfig(int ApiId, string ApiHash, string DatabaseDirectory, string FilesDirectory, string DatabaseEncryptionKeyBase64, string DeviceModel, string SystemVersion, string ApplicationVersion, string LanguageCode);
