using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Clawgram.Core.Cloud;
using Clawgram.Core.Vault;
using Windows.Storage.Streams;

namespace Clawgram.ViewModels;

public sealed class VaultItem : Observable
{
	private ImageSource? _thumbnail;

	private double _progress;

	public string Name { get; }

	public string? FolderPath { get; }

	public VaultFile? File { get; }

	public bool IsFolder => (object)File == null;

	public string Accent { get; }

	public Visibility FolderVisibility
	{
		get
		{
			if ((object)File != null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Visibility FileIconVisibility
	{
		get
		{
			if ((object)File != null)
			{
				return GlyphVisibility;
			}
			return Visibility.Collapsed;
		}
	}

	public Brush TileBackground
	{
		get
		{
			if ((object)File != null)
			{
				return KindContainer;
			}
			return Brushes.Resource("ClawgramCardBrush");
		}
	}

	public FileKind Kind { get; }

	public string Glyph { get; }

	public Brush KindBrush { get; }

	public Brush KindContainer { get; }

	public string Detail { get; }

	public string SizeText
	{
		get
		{
			if ((object)File != null)
			{
				return TelegramCloud.FormatBytes(File.Size);
			}
			return "";
		}
	}

	public string DateText
	{
		get
		{
			if ((object)File != null)
			{
				return File.Added.LocalDateTime.ToString("d MMM yyyy, HH:mm");
			}
			return "";
		}
	}

	public string FolderText
	{
		get
		{
			if ((object)File != null)
			{
				if (!(File.Folder == "/"))
				{
					return File.Folder.TrimStart('/');
				}
				return "Vault";
			}
			return "";
		}
	}

	public bool WantsThumbnail
	{
		get
		{
			if ((File?.ThumbFileId).HasValue)
			{
				return (object)_thumbnail == null;
			}
			return false;
		}
	}

	public ImageSource? Thumbnail
	{
		get
		{
			return _thumbnail;
		}
		private set
		{
			Set(ref _thumbnail, value, "Thumbnail");
			Raise("GlyphVisibility");
			Raise("ThumbVisibility");
			Raise("FileIconVisibility");
		}
	}

	public Visibility GlyphVisibility
	{
		get
		{
			if ((object)_thumbnail != null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Visibility ThumbVisibility
	{
		get
		{
			if ((object)_thumbnail != null)
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public double Progress
	{
		get
		{
			return _progress;
		}
		set
		{
			Set(ref _progress, value, "Progress");
			Raise("ProgressVisibility");
		}
	}

	public Visibility ProgressVisibility
	{
		get
		{
			if (!(_progress > 0.0) || !(_progress < 1.0))
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	private VaultItem(string name, string? folderPath, VaultFile? file, int folderCount, string? accent = null)
	{
		Accent = accent ?? "PURPLE";
		Name = name;
		FolderPath = folderPath;
		File = file;
		Kind = (((object)file == null) ? FileKind.Other : FileKinds.Of(file.Name, file.Meta.Mime));
		Glyph = (((object)file == null) ? "\ue8b7" : FileKinds.GlyphOf(file.Name, Kind));
		if ((object)file != null)
		{
			(SolidColorBrush Fg, SolidColorBrush Bg) tuple = FileKinds.BrushesOf(Kind);
			Brush item = tuple.Fg;
			Brush item2 = tuple.Bg;
			KindBrush = item;
			KindContainer = item2;
		}
		else
		{
			SolidColorBrush solidColorBrush = (SolidColorBrush)Brushes.Resource("ClawgramAccentBrush");
			SolidColorBrush solidColorBrush2 = (SolidColorBrush)Brushes.Resource("ClawgramAccentContainerBrush");
			Brush item2 = solidColorBrush;
			Brush item = solidColorBrush2;
			KindBrush = item2;
			KindContainer = item;
		}
		Detail = (((object)file != null) ? (TelegramCloud.FormatBytes(file.Size) + "  •  " + FileKinds.Relative(file.Added)) : ((folderCount == 1) ? "1 file" : $"{folderCount} files"));
	}

	public static VaultItem ForFolder(string path, int fileCount, string? accent = null)
	{
		return new VaultItem((path == "/") ? "Vault" : path.Substring(path.LastIndexOf('/') + 1), path, null, fileCount, accent);
	}

	public static VaultItem ForFile(VaultFile file)
	{
		return new VaultItem(file.Name, null, file, 0);
	}

	public async Task ShowThumbnailAsync(byte[] jpeg)
	{
		_ = 1;
		try
		{
			BitmapImage image = new BitmapImage
			{
				DecodePixelWidth = 240
			};
			using InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
			await stream.WriteAsync(jpeg.AsBuffer());
			stream.Seek(0uL);
			await image.SetSourceAsync(stream);
			Thumbnail = image;
		}
		catch (Exception)
		{
		}
		finally
		{
			Array.Clear(jpeg);
		}
	}

	public void DropThumbnail()
	{
		Thumbnail = null;
	}

	public override string ToString()
	{
		return Name;
	}
}
