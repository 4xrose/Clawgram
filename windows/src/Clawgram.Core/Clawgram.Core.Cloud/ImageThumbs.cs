using System;
using System.Collections.Generic;
using System.IO;
using ImageMagick;

namespace Clawgram.Core.Cloud;

public static class ImageThumbs
{
	public const int ThumbnailSide = 320;

	public const int MaxUploadThumbnailBytes = 194560;

	public const long MaxUploadThumbnailSourceBytes = 52428800L;

	private static readonly HashSet<string> UploadThumbExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".bmp", ".gif" };

	private static readonly HashSet<string> DecodableExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".bmp", ".gif", ".tif", ".tiff",
		".avif", ".ico"
	};

	public static bool IsHeif(string fileName)
	{
		string extension = Path.GetExtension(fileName);
		if (!extension.Equals(".heic", StringComparison.OrdinalIgnoreCase))
		{
			return extension.Equals(".heif", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool CanDecode(string fileName)
	{
		return DecodableExtensions.Contains(Path.GetExtension(fileName));
	}

	public static bool LooksLikeHeif(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length >= 12 && bytes[4] == 102 && bytes[5] == 116 && bytes[6] == 121)
		{
			return bytes[7] == 112;
		}
		return false;
	}

	private static MagickReadSettings FirstFrame()
	{
		return new MagickReadSettings
		{
			FrameIndex = 0u,
			FrameCount = 1u
		};
	}

	public static (int Width, int Height) WriteJpeg(string sourcePath, string destinationPath, int maxSide, int quality)
	{
		using MagickImage image = new MagickImage(sourcePath, FirstFrame());
		return Encode(image, destinationPath, maxSide, quality);
	}

	public static byte[]? ToJpegBytes(byte[] source, int maxSide = 320, int quality = 80)
	{
		try
		{
			using MagickImage magickImage = new MagickImage(source, FirstFrame());
			Prepare(magickImage, maxSide);
			magickImage.Quality = (uint)quality;
			return magickImage.ToByteArray(MagickFormat.Jpeg);
		}
		catch (MagickException)
		{
			return null;
		}
	}

	public static (int Width, int Height)? TryWriteUploadThumbnail(string sourcePath, string destinationPath)
	{
		try
		{
			if (!UploadThumbExtensions.Contains(Path.GetExtension(sourcePath)))
			{
				return null;
			}
			FileInfo fileInfo = new FileInfo(sourcePath);
			if (!fileInfo.Exists || fileInfo.Length == 0L || fileInfo.Length > 52428800)
			{
				return null;
			}
			using MagickImage magickImage = new MagickImage(sourcePath, FirstFrame());
			Prepare(magickImage, 320);
			uint[] array = new uint[4] { 80u, 70u, 55u, 40u };
			foreach (uint quality in array)
			{
				magickImage.Quality = quality;
				byte[] array2 = magickImage.ToByteArray(MagickFormat.Jpeg);
				if (array2.Length <= 194560)
				{
					Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
					File.WriteAllBytes(destinationPath, array2);
					return ((int)magickImage.Width, (int)magickImage.Height);
				}
			}
			return null;
		}
		catch (Exception ex) when ((ex is MagickException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
	}

	private static (int, int) Encode(MagickImage image, string destinationPath, int maxSide, int quality)
	{
		Prepare(image, maxSide);
		image.Quality = (uint)quality;
		string directoryName = Path.GetDirectoryName(destinationPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string text = destinationPath + ".tmp";
		image.Write(text, MagickFormat.Jpeg);
		File.Move(text, destinationPath, overwrite: true);
		return ((int)image.Width, (int)image.Height);
	}

	private static void Prepare(MagickImage image, int maxSide)
	{
		image.AutoOrient();
		if (image.Width > maxSide || image.Height > maxSide)
		{
			image.Thumbnail((uint)maxSide, (uint)maxSide);
		}
		image.Strip();
	}
}
