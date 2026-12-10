using System;
using System.Collections.Generic;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Cloud;

public static class SavedFolders
{
	public const string CreatedNotice = "Telegram wouldn't create a new group right now, so this folder was created in your Saved Messages. It works the same.";

	public static List<(string Name, string? Accent)> Build(IEnumerable<string> savedFilePaths, IEnumerable<NexaDirMarker> savedMarkers, IEnumerable<string> groupNames)
	{
		HashSet<string> groups = new HashSet<string>(groupNames, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (NexaDirMarker savedMarker in savedMarkers)
		{
			string[] array = savedMarker.VirtualPath.Trim('/').Split('/');
			if (array.Length != 0 && array[0].Length != 0)
			{
				string key = array[0];
				if (array.Length == 1)
				{
					dictionary[key] = savedMarker.Accent ?? dictionary.GetValueOrDefault(key);
				}
				else
				{
					dictionary.TryAdd(key, null);
				}
			}
		}
		foreach (string savedFilePath in savedFilePaths)
		{
			string[] array2 = PathUtil.Normalize(savedFilePath).Trim('/').Split('/');
			if (array2.Length >= 2 && array2[0].Length > 0)
			{
				dictionary.TryAdd(array2[0], null);
			}
		}
		return (from kv in dictionary
			where !groups.Contains(kv.Key)
			select (Key: kv.Key, Value: kv.Value)).OrderBy(((string Key, string Value) x) => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public static bool IsStrictlyUnder(string path, string name)
	{
		return PathUtil.Normalize(path).StartsWith("/" + name + "/", StringComparison.Ordinal);
	}

	public static bool IsAtOrUnder(string path, string name)
	{
		string text = PathUtil.Normalize(path);
		if (!text.Equals("/" + name, StringComparison.Ordinal))
		{
			return IsStrictlyUnder(text, name);
		}
		return true;
	}

	public static string Rebase(string path, string oldName, string newName)
	{
		string text = PathUtil.Normalize(path);
		string text2 = "/" + oldName;
		if (!text.Equals(text2, StringComparison.Ordinal))
		{
			if (!text.StartsWith(text2 + "/", StringComparison.Ordinal))
			{
				return text;
			}
			return "/" + newName + text.Substring(text2.Length);
		}
		return "/" + newName;
	}

	public static bool IsGroupCreationRefused(string? message)
	{
		if (string.IsNullOrEmpty(message))
		{
			return false;
		}
		if (!message.Contains("FLOOD_WAIT", StringComparison.Ordinal) && !message.StartsWith("Too Many Requests", StringComparison.Ordinal) && !message.Contains("CHANNELS_TOO_MUCH", StringComparison.Ordinal) && !message.Contains("CHANNELS_ADMIN_LOCATED_TOO_MUCH", StringComparison.Ordinal) && !message.Contains("USER_RESTRICTED", StringComparison.Ordinal))
		{
			return message.Contains("PEER_FLOOD", StringComparison.Ordinal);
		}
		return true;
	}
}
