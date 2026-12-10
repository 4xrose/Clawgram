using System.Text.Json;

namespace Clawgram.Core.Td;

public sealed record TdFile(int Id, long Size, long ExpectedSize, string LocalPath, bool IsDownloadingCompleted, long DownloadedSize, bool IsUploadingCompleted, long UploadedSize, string? RemoteUniqueId)
{
	public long TotalSize
	{
		get
		{
			if (Size <= 0)
			{
				return ExpectedSize;
			}
			return Size;
		}
	}

	public static TdFile From(JsonElement f)
	{
		JsonElement? jsonElement = f.Obj("local");
		JsonElement? jsonElement2 = f.Obj("remote");
		int id = f.Int("id");
		long size = f.Long("size");
		long expectedSize = f.Long("expected_size");
		string localPath = jsonElement?.Str("path") ?? "";
		bool isDownloadingCompleted = jsonElement?.Bool("is_downloading_completed") ?? false;
		long downloadedSize = jsonElement?.Long("downloaded_size") ?? 0;
		bool isUploadingCompleted = jsonElement2?.Bool("is_uploading_completed") ?? false;
		long uploadedSize = jsonElement2?.Long("uploaded_size") ?? 0;
		string text = jsonElement2?.Str("unique_id");
		return new TdFile(id, size, expectedSize, localPath, isDownloadingCompleted, downloadedSize, isUploadingCompleted, uploadedSize, (text != null && text.Length > 0) ? text : null);
	}
}
