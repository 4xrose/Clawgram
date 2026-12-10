using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Cloud;

public static class FolderCounts
{
	public static int TotalUnder(IEnumerable<CloudFile> files, string folder)
	{
		string f = PathUtil.Normalize(folder);
		return SplitFiles.Group(files.ToList()).DistinctBy((CloudFile x) => x.Metadata.Id).Count((CloudFile x) => PathUtil.IsUnder(x.Parent, f));
	}

	public static Dictionary<string, int> ByChild(IEnumerable<CloudFile> files, string folder)
	{
		string text = PathUtil.Normalize(folder);
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (CloudFile item in SplitFiles.Group(files.ToList()).DistinctBy((CloudFile x) => x.Metadata.Id))
		{
			string parent = item.Parent;
			if (!parent.Equals(text, StringComparison.Ordinal) && PathUtil.IsUnder(parent, text))
			{
				string text2 = ((text == "/") ? parent.Trim('/') : parent.Substring(text.Length + 1)).Split('/')[0];
				if (text2.Length > 0)
				{
					dictionary[text2] = dictionary.GetValueOrDefault(text2) + 1;
				}
			}
		}
		return dictionary;
	}
}
