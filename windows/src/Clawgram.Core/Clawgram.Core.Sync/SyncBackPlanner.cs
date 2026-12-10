using System;
using System.IO;
using System.Linq;
using Clawgram.Core.Protocol;

namespace Clawgram.Core.Sync;

public static class SyncBackPlanner
{
	private static readonly char[] InvalidNameChars;

	public static SyncBackDecision Decide(SyncPair pair, CloudItem item, Func<CloudItem, bool> isOwnUpload, Func<string, long?>? sizeOf = null)
	{
		if (sizeOf == null)
		{
			sizeOf = SizeOnDisk;
		}
		if (pair.HandledCloudIds.Contains(item.Id))
		{
			return new SyncBackDecision(SyncBackAction.SkipHandled);
		}
		string text = LocalDirectoryFor(pair, item.Folder);
		if (text == null)
		{
			return new SyncBackDecision(SyncBackAction.SkipOutside);
		}
		string text2 = SafeName(item.Name);
		string text3 = Path.Combine(text, text2);
		if (isOwnUpload(item) || WasUploadedByPair(pair, text3, item.Size))
		{
			return new SyncBackDecision(SyncBackAction.SkipOwnUpload);
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text2);
		string extension = Path.GetExtension(text2);
		for (int i = 0; i < 100; i++)
		{
			string text4 = ((i == 0) ? text3 : Path.Combine(text, (i == 1) ? (fileNameWithoutExtension + " (cloud)" + extension) : $"{fileNameWithoutExtension} (cloud {i}){extension}"));
			long? num = sizeOf(text4);
			if (!num.HasValue)
			{
				return new SyncBackDecision(SyncBackAction.Download, text4);
			}
			if (num == item.Size)
			{
				return new SyncBackDecision(SyncBackAction.SkipSameSize);
			}
		}
		return new SyncBackDecision(SyncBackAction.SkipSameSize);
	}

	public static string? LocalDirectoryFor(SyncPair pair, string cloudFolder)
	{
		string text = PathUtil.Normalize(pair.CloudPath);
		string text2 = PathUtil.Normalize(cloudFolder);
		if (text2.Equals(text, StringComparison.OrdinalIgnoreCase))
		{
			return pair.LocalPath;
		}
		if (!pair.IncludeSubfolders)
		{
			return null;
		}
		string text3;
		if (text == "/")
		{
			text3 = text2.Trim('/');
		}
		else
		{
			if (!text2.StartsWith(text + "/", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			text3 = text2.Substring(text.Length + 1);
		}
		string text4 = pair.LocalPath;
		string[] array = text3.Split('/', StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text5 = SafeName(array[i]);
			if ((text5 == "." || text5 == "..") ? true : false)
			{
				return null;
			}
			text4 = Path.Combine(text4, text5);
		}
		return text4;
	}

	public static string SafeName(string name)
	{
		string text = new string((from c in name.Trim()
			select (Array.IndexOf(InvalidNameChars, c) < 0 && c >= ' ') ? c : '_').ToArray()).TrimEnd(new char[2] { '.', ' ' });
		if (text.Length != 0)
		{
			return text;
		}
		return "file";
	}

	private static bool WasUploadedByPair(SyncPair pair, string localPath, long size)
	{
		string value = $"{Path.GetRelativePath(pair.LocalPath, localPath)}|{size}|";
		foreach (string item in pair.Known)
		{
			if (item.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static long? SizeOnDisk(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			long? result;
			if (fileInfo.Exists)
			{
				result = fileInfo.Length;
			}
			else
			{
				result = (Directory.Exists(path) ? new long?(-1L) : ((long?)null));
			}
			return result;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return -1L;
		}
	}

	static SyncBackPlanner()
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		int num = 0;
		char[] array = new char[9 + invalidFileNameChars.Length];
		ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(invalidFileNameChars);
		readOnlySpan.CopyTo(new Span<char>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		array[num] = '<';
		num++;
		array[num] = '>';
		num++;
		array[num] = ':';
		num++;
		array[num] = '"';
		num++;
		array[num] = '/';
		num++;
		array[num] = '\\';
		num++;
		array[num] = '|';
		num++;
		array[num] = '?';
		num++;
		array[num] = '*';
		InvalidNameChars = array;
	}
}
