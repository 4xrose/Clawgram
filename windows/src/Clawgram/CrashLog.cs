using System;
using System.IO;

namespace Clawgram;

public static class CrashLog
{
	public static string FilePath => Path.Combine(AppServices.DataDirectory, "crash.log");

	public static void Write(string where, Exception? e)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(FilePath);
			if (fileInfo.Exists && fileInfo.Length > 524288)
			{
				fileInfo.Delete();
			}
			File.AppendAllText(FilePath, $"[{DateTimeOffset.Now:O}] {where}: {e}\r\n\r\n");
		}
		catch
		{
		}
	}
}
