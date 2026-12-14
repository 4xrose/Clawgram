using System;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Clawgram.Core.Cloud;
using Windows.Storage.Streams;

namespace Clawgram.ViewModels;

public sealed class FileItem : Observable
{
	private ImageSource? _thumbnail;

	private CloudFile _file;

	private double _fetch;

	private bool _thumbRequested;

	private bool _sharpThumb;

	public CloudFile File
	{
		get
		{
			return _file;
		}
		set
		{
			_file = value;
			Raise("StarVisibility");
			Raise("Name");
			Raise("StarGlyph");
			Raise("StarBrush");
			Raise("IsStarred");
		}
	}

	public bool ShowLocation { get; }

	public FileKind Kind { get; }

	public string Glyph { get; }

	public SolidColorBrush KindBrush { get; }

	public SolidColorBrush KindContainer { get; }

	public string Name => File.FileName;

	public string Extension
	{
		get
		{
			string text = Path.GetExtension(File.FileName).TrimStart('.').ToUpperInvariant();
			if (text != null)
			{
				int length = text.Length;
				if (length > 0 && length <= 5)
				{
					return text;
				}
			}
			return "";
		}
	}

	public string SizeText => TelegramCloud.FormatBytes(File.SizeBytes);

	public string DateText => FileKinds.Relative(File.Date);

	public string FullDate => File.Date.LocalDateTime.ToString("d MMMM yyyy, HH:mm");

	public string Location
	{
		get
		{
			if (!(File.Parent == "/"))
			{
				return File.Parent.TrimStart('/');
			}
			return "My Cloud";
		}
	}

	public string Detail
	{
		get
		{
			if (File.IsComplete)
			{
				if (!ShowLocation)
				{
					return SizeText + "  •  " + DateText;
				}
				return SizeText + "  •  " + Location;
			}
			return $"{SizeText}  •  Incomplete upload (part {SplitFiles.FirstMissingPart(File)} of {File.ExpectedParts} missing)";
		}
	}

	public bool IsStarred => File.IsStarred;

	public Visibility StarVisibility
	{
		get
		{
			if (!File.IsStarred)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public string StarGlyph
	{
		get
		{
			if (!File.IsStarred)
			{
				return "\ue734";
			}
			return "\ue735";
		}
	}

	public Brush StarBrush
	{
		get
		{
			if (!File.IsStarred)
			{
				return Brushes.Resource("ClawgramMutedBrush");
			}
			return Brushes.Resource("ClawgramGoldBrush");
		}
	}

	public bool IsMedia
	{
		get
		{
			FileKind kind = Kind;
			if ((uint)kind <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	public Visibility VideoBadgeVisibility
	{
		get
		{
			if (Kind != FileKind.Video)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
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

	public double Fetch
	{
		get
		{
			return _fetch;
		}
		set
		{
			Set(ref _fetch, value, "Fetch");
			Raise("FetchVisibility");
		}
	}

	public Visibility FetchVisibility
	{
		get
		{
			if (!(_fetch > 0.0) || !(_fetch < 1.0))
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public FileItem(CloudFile file, bool showLocation, bool lazyThumbnail = false)
	{
		_file = file;
		ShowLocation = showLocation;
		Kind = FileKinds.Of(file.FileName, file.MimeType);
		Glyph = FileKinds.GlyphOf(file.FileName, Kind);
		(KindBrush, KindContainer) = FileKinds.BrushesOf(Kind);
		if (!lazyThumbnail)
		{
			EnsureThumbnail();
		}
	}


	public void EnsureThumbnail()
	{
		if (_thumbRequested)
		{
			return;
		}
		_thumbRequested = true;
		string thumbnailPath = _file.ThumbnailPath;
		if (thumbnailPath != null && System.IO.File.Exists(thumbnailPath))
		{
			LoadThumbnailAsync(thumbnailPath);
			return;
		}
		int? thumbId = _file.ThumbnailFileId;
		if (thumbId.HasValue)
		{
			// The real thumbnail exists on Telegram but was never fetched for this
			// file - prefetching only covers the head of a listing.  Ask for the one
			// this tile needs; ThumbnailReady swaps it in when it lands.
			AppServices.Cloud.RequestThumbnail(thumbId.Value);
		}
		byte[] miniThumbnail = _file.MiniThumbnail;
		if (miniThumbnail != null && miniThumbnail.Length > 0)
		{
			LoadThumbnailAsync(miniThumbnail, blurry: true);
		}
		if (ThumbnailDeriver.Wants(_file, Kind))
		{
			DeriveThumbnailAsync(ThumbnailDeriver.ViewToken);
		}
	}

	private async Task DeriveThumbnailAsync(CancellationToken ct)
	{
		try
		{
			await DeriveCoreAsync(ct);
		}
		catch (Exception)
		{
			// Cancelled or failed mid-flight.  Clear the latch so the next time this
			// tile scrolls into view it tries again instead of staying blurry.
			if (!_sharpThumb)
			{
				_thumbRequested = false;
			}
		}
	}

	private async Task DeriveCoreAsync(CancellationToken ct)
	{
		string text = ThumbnailDeriver.Cached(_file);
		if (text == null)
		{
			text = await ThumbnailDeriver.GetAsync(_file, ct);
		}
		string text2 = text;
		if (text2 != null && !_sharpThumb)
		{
			await LoadThumbnailAsync(text2);
		}
		else if (text2 == null)
		{
			// Nothing was produced (usually cancelled because the page went away).
			// Clear the latch so a later pass can try again instead of staying blurry.
			_thumbRequested = false;
		}
	}

	public override string ToString()
	{
		return File.FileName;
	}

	public async Task LoadThumbnailAsync(string path)
	{
		_thumbRequested = true;
		try
		{
			await LoadThumbnailAsync(await System.IO.File.ReadAllBytesAsync(path), blurry: false);
		}
		catch (IOException)
		{
		}
	}

	private async Task LoadThumbnailAsync(byte[] bytes, bool blurry)
	{
		if (blurry && _sharpThumb)
		{
			return;
		}
		bool flag = ImageThumbs.LooksLikeHeif(bytes);
		byte[] array = default;
		if (flag)
		{
			array = await ThumbnailDeriver.ToJpegAsync(bytes);
			flag = array != null;
		}
		if (flag)
		{
			bytes = array;
		}
		if (!(await TryShowAsync(bytes, blurry)))
		{
			byte[] array2 = await ThumbnailDeriver.ToJpegAsync(bytes);
			if (array2 != null)
			{
				await TryShowAsync(array2, blurry);
			}
		}
	}

	private async Task<bool> TryShowAsync(byte[] bytes, bool blurry)
	{
		_ = 1;
		try
		{
			BitmapImage image = new BitmapImage
			{
				DecodePixelWidth = (blurry ? 40 : 240)
			};
			InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
			await stream.WriteAsync(bytes.AsBuffer());
			stream.Seek(0uL);
			await image.SetSourceAsync(stream);
			// Keep the stream open until the bitmap has decoded and rendered.
			image.ImageOpened += (sender, args) => stream.Dispose();
			image.ImageFailed += (sender, args) => stream.Dispose();
			if (!blurry)
			{
				_sharpThumb = true;
			}
			else if (_sharpThumb)
			{
				return true;
			}
			Thumbnail = image;
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
