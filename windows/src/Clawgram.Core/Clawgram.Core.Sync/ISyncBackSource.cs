using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Clawgram.Core.Sync;

public interface ISyncBackSource
{
	Task<IReadOnlyList<CloudItem>> ListAsync(string cloudFolder, bool includeSubfolders, CancellationToken ct);

	Task DownloadToAsync(CloudItem item, string tempPath, CancellationToken ct);

	bool IsOwnUpload(CloudItem item);

	void Downloaded(CloudItem item, string localPath);
}
