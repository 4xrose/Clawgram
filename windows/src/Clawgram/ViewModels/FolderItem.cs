using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.Core.Sync;

namespace Clawgram.ViewModels;

public sealed class FolderItem : Observable
{
	private int? _count;

	public CloudFolderEntry Entry { get; }

	public string Name => Entry.Name;

	public string Accent => Entry.Accent;

	public bool IsGroup
	{
		get
		{
			CloudFolder cloudFolder = Entry.Group;
			if ((object)cloudFolder != null)
			{
				return !cloudFolder.Saved;
			}
			return false;
		}
	}

	public bool IsSynced => AppServices.Sync?.Pairs.Any((SyncPair p) => !p.Paused && PathUtil.Normalize(p.CloudPath).Equals(Entry.Path, StringComparison.OrdinalIgnoreCase)) ?? false;

	public Visibility SyncedVisibility
	{
		get
		{
			if (!IsSynced)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public int? Count
	{
		get
		{
			return _count;
		}
		set
		{
			Set(ref _count, value, "Count");
			Raise("Detail");
		}
	}

	public string Detail
	{
		get
		{
			int? count = _count;
			return count switch
			{
				null => "Folder", 
				0 => "Empty", 
				1 => "1 file", 
				_ => $"{count:N0} files", 
			};
		}
	}

	public FolderItem(CloudFolderEntry entry)
	{
		Entry = entry;
		int? count;
		if (entry.FileCount < 0)
		{
			CloudFolder cloudFolder = entry.Group;
			count = (((object)cloudFolder != null && !cloudFolder.Saved) ? AppServices.Cloud.CachedFileCount(cloudFolder.ChatId) : ((int?)null));
		}
		else
		{
			count = entry.FileCount;
		}
		_count = count;
	}

	public override string ToString()
	{
		return Name;
	}
}
