namespace Clawgram.Core.Cloud;

/// <summary>Field used to order a cloud file listing.</summary>
public enum CloudSortField
{
	/// <summary>Sort by last-modified date (default).</summary>
	Date,

	/// <summary>Sort by file name.</summary>
	Name,

	/// <summary>Sort by file size.</summary>
	Size
}
