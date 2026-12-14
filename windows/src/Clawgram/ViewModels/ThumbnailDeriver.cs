using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clawgram.Core.Cloud;

namespace Clawgram.ViewModels;

public static class ThumbnailDeriver
{
	private const long MaxDownloadBytes = 26214400L;

	private const long MaxLocalBytes = 157286400L;

	private const int Quality = 75;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(2, 2);

	private static readonly ConcurrentDictionary<string, Task<string?>> InFlight = new ConcurrentDictionary<string, Task<string>>();

	private static readonly ConcurrentDictionary<string, byte> Failed = new ConcurrentDictionary<string, byte>();

	private static string? _dir;

	private static CancellationTokenSource _view = new CancellationTokenSource();

	public static CancellationToken ViewToken => _view.Token;

	public static string CacheDirectory
	{
		get
		{
			if (_dir != null)
			{
				return _dir;
			}
			string text = Path.Combine(AppServices.DataDirectory, "thumbs");
			Directory.CreateDirectory(text);
			_dir = text;
			return text;
		}
	}

	public static void CancelPending()
	{
		Interlocked.Exchange(ref _view, new CancellationTokenSource()).Cancel();
	}

	public static bool Wants(CloudFile file, FileKind kind)
	{
		if (file.IsSplit)
		{
			return false;
		}
		if (kind != FileKind.Image || file.ThumbnailPath != null || file.ThumbnailFileId.HasValue)
		{
			return false;
		}
		if (!ImageThumbs.CanDecode(file.FileName))
		{
			return false;
		}
		// A minithumbnail is far too small for a 148px tile and this message has no
		// separate thumbnail file, so deriving from the file itself is the only way
		// to get a real image.  The size caps below still bound what we will pull.
		string localPath = file.LocalPath;
		if (localPath == null || !File.Exists(localPath))
		{
			long sizeBytes = file.SizeBytes;
			if (sizeBytes > 0)
			{
				return sizeBytes <= 26214400;
			}
			return false;
		}
		return file.SizeBytes <= 157286400;
	}

	public static string KeyOf(CloudFile file)
	{
		return new string(((!string.IsNullOrEmpty(file.RemoteUniqueId)) ? ("u_" + file.RemoteUniqueId) : $"m_{file.ChatId}_{file.MessageId}").Select((char c) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '_') ? true : false);
				flag = flag2;
			}
			return (!flag) ? '_' : c;
		}).ToArray());
	}

	public static string CachePathOf(CloudFile file)
	{
		return Path.Combine(CacheDirectory, KeyOf(file) + ".jpg");
	}

	public static string? Cached(CloudFile file)
	{
		try
		{
			string text = CachePathOf(file);
			return File.Exists(text) ? text : null;
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static Task<string?> GetAsync(CloudFile file, CancellationToken ct)
	{
		string text = Cached(file);
		if (text != null)
		{
			return Task.FromResult(text);
		}
		string key = KeyOf(file);
		if (Failed.ContainsKey(key))
		{
			return Task.FromResult<string>(null);
		}
		return InFlight.GetOrAdd(key, (string _) => DeriveAsync(file, key, ct)).WaitAsync(ct);
	}

	private static async Task<string?> DeriveAsync(CloudFile file, string key, CancellationToken ct)
	{
		_ = 2;
		try
		{
			await Slots.WaitAsync(ct);
			try
			{
				string text = Cached(file);
				if (text != null)
				{
					return text;
				}
				(string, bool) tuple = await AppServices.Cloud.DownloadForThumbnailAsync(file, ct);
				string source = tuple.Item1;
				bool wasLocal = tuple.Item2;
				string target = CachePathOf(file);
				try
				{
					await Task.Run(() => ImageThumbs.WriteJpeg(source, target, 320, 75), CancellationToken.None);
				}
				finally
				{
					if (!wasLocal)
					{
						AppServices.Cloud.ReleaseThumbnailSource(file);
					}
				}
				return File.Exists(target) ? target : null;
			}
			finally
			{
				Slots.Release();
			}
		}
		catch (Exception) when (ct.IsCancellationRequested)
		{
			return null;
		}
		catch (Exception)
		{
			Failed.TryAdd(key, 0);
			return null;
		}
		finally
		{
			InFlight.TryRemove(key, out Task<string> _);
		}
	}

	public static Task<byte[]?> ToJpegAsync(byte[] bytes)
	{
		return Task.Run(() =>
		{
			try
			{
				return ImageThumbs.ToJpegBytes(bytes);
			}
			catch (Exception)
			{
				return (byte[])null;
			}
		});
	}
}
