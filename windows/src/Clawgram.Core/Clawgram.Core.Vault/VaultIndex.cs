using System;
using System.Collections.Generic;
using System.Linq;

namespace Clawgram.Core.Vault;

public sealed record VaultIndex(IReadOnlyList<VaultFile> Files, IReadOnlyList<VaultDir> Dirs, int Unreadable)
{
	public long TotalSize => Files.Sum((VaultFile f) => f.Size);

	public static readonly VaultIndex Empty = new VaultIndex(Array.Empty<VaultFile>(), Array.Empty<VaultDir>(), 0);

	public IReadOnlyList<string> AllFolders()
	{
		HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
		foreach (VaultDir dir in Dirs)
		{
			Add(dir.Path);
		}
		foreach (VaultFile file in Files)
		{
			Add(file.Folder);
		}
		return set.OrderBy((string x) => x, StringComparer.CurrentCultureIgnoreCase).ToList();
		void Add(string p)
		{
			p = VaultMeta.NormalisePath(p);
			while (p != "/" && set.Add(p))
			{
				p = VaultMeta.ParentOf(p);
			}
		}
	}

	public IReadOnlyList<string> SubfoldersOf(string folder)
	{
		string f = VaultMeta.NormalisePath(folder);
		return (from p in AllFolders()
			where p != f && VaultMeta.ParentOf(p) == f
			select p).ToList();
	}

	public IReadOnlyList<VaultFile> FilesIn(string folder)
	{
		string f = VaultMeta.NormalisePath(folder);
		return Files.Where((VaultFile x) => x.Folder == f).ToList();
	}

	public string? AccentOf(string folder)
	{
		string f = VaultMeta.NormalisePath(folder);
		return (from d in Dirs
			where d.Path == f && d.Accent != null
			orderby d.MessageId descending
			select d).FirstOrDefault()?.Accent;
	}
}
