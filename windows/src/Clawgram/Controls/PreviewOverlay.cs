using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Clawgram.Core.Cloud;
using Clawgram.ViewModels;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.DataTransfer;
using Windows.Data.Pdf;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;

namespace Clawgram.Controls;

public sealed class PreviewOverlay : Grid
{
	private readonly Grid _stage = new Grid();

	private readonly TextBlock _title = new TextBlock
	{
		FontWeight = FontWeights.SemiBold,
		FontSize = 15.0,
		TextTrimming = TextTrimming.CharacterEllipsis,
		Foreground = Brushes.Solid("#FFFFFF")
	};

	private readonly TextBlock _detail = new TextBlock
	{
		FontSize = 12.0,
		Foreground = Brushes.Solid("#B3FFFFFF")
	};

	private readonly TextBlock _counter = new TextBlock
	{
		FontSize = 12.0,
		Foreground = Brushes.Solid("#B3FFFFFF"),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly Button _prev;

	private readonly Button _next;

	private readonly Button _star;

	private IReadOnlyList<CloudFile> _files = Array.Empty<CloudFile>();

	private int _index;

	private int _version;

	private long _openedAtTicks;

	private MediaPlayerElement? _player;

	private readonly Button _copy;

	private Image? _photo;

	private string? _imagePath;

	private CloudFile Current => _files[_index];

	public PreviewOverlay()
	{
		Background = Brushes.Solid("#F2070708");
		IsTabStop = true;
		TabFocusNavigation = KeyboardNavigationMode.Cycle;
		RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid grid = new Grid
		{
			Padding = new Thickness(20.0, 14.0, 14.0, 14.0),
			ColumnSpacing = 8.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 2.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(_title);
		stackPanel.Children.Add(_detail);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		stackPanel2.Children.Add(_counter);
		_star = Tool("\ue734", "Star", async () =>
		{
			await ToggleStarAsync();
		});
		stackPanel2.Children.Add(_star);
		stackPanel2.Children.Add(Tool("\ue896", "Download", () =>
		{
			FileActions.DownloadAsync(new _003C_003Ez__ReadOnlySingleElementList<CloudFile>(Current));
		}));
		_copy = Tool("\ue8c8", "Copy image", CopyImage);
		stackPanel2.Children.Add(_copy);
		stackPanel2.Children.Add(Tool("\ue8a7", "Open in app", () =>
		{
			FileActions.OpenExternallyAsync(Current, null);
		}));
		stackPanel2.Children.Add(Tool("\ue7ac", "Open with…", () =>
		{
			FileActions.OpenExternallyAsync(Current, null, chooseApp: true);
		}));
		stackPanel2.Children.Add(Tool("\ue946", "Properties", () =>
		{
			FileActions.ShowPropertiesAsync(XamlRoot, Current);
		}));
		stackPanel2.Children.Add(Tool("\ue711", "Close (Esc)", Close));
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		Children.Add(grid);
		Grid.SetRow(_stage, 1);
		Children.Add(_stage);
		_prev = Nav("\ue76b", "Previous (Left)", () =>
		{
			Go(-1);
		});
		_prev.HorizontalAlignment = HorizontalAlignment.Left;
		_next = Nav("\ue76c", "Next (Right)", () =>
		{
			Go(1);
		});
		_next.HorizontalAlignment = HorizontalAlignment.Right;
		Grid.SetRow(_prev, 1);
		Grid.SetRow(_next, 1);
		Children.Add(_prev);
		Children.Add(_next);
		KeyDown += OnKeyDown;
		Tapped += OnBackdropTapped;
	}

	private static Button Tool(string glyph, string tip, Action click)
	{
		Button button = new Button
		{
			Style = (Style)Application.Current.Resources["IconGhostButton"],
			Width = 38.0,
			Height = 38.0,
			Foreground = Brushes.Solid("#FFFFFF"),
			Content = new FontIcon
			{
				Glyph = glyph,
				FontSize = 15.0
			}
		};
		ToolTipService.SetToolTip(button, tip);
		AutomationProperties.SetName(button, tip);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			click();
		};
		return button;
	}

	private static Button Nav(string glyph, string tip, Action click)
	{
		Button button = new Button
		{
			Style = (Style)Application.Current.Resources["IconGhostButton"],
			Width = 52.0,
			Height = 52.0,
			Margin = new Thickness(18.0, 0.0, 18.0, 0.0),
			Background = Brushes.Solid("#26FFFFFF"),
			Foreground = Brushes.Solid("#FFFFFF"),
			VerticalAlignment = VerticalAlignment.Center,
			Content = new FontIcon
			{
				Glyph = glyph,
				FontSize = 18.0
			}
		};
		ToolTipService.SetToolTip(button, tip);
		AutomationProperties.SetName(button, tip);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			click();
		};
		return button;
	}

	public void Show(IReadOnlyList<CloudFile> files, int index)
	{
		_openedAtTicks = Environment.TickCount64;
		_files = files;
		_index = Math.Clamp(index, 0, files.Count - 1);
		Visibility = Visibility.Visible;
		Focus(FocusState.Programmatic);
		LoadAsync();
	}

	public void Close()
	{
		_version++;
		StopPlayer();
		_stage.Children.Clear();
		Visibility = Visibility.Collapsed;
	}

	private void Go(int delta)
	{
		if (_files.Count != 0)
		{
			int num = _index + delta;
			if (num >= 0 && num < _files.Count)
			{
				_index = num;
				LoadAsync();
			}
		}
	}

	private void OnKeyDown(object sender, KeyRoutedEventArgs e)
	{
		switch (e.Key)
		{
		case VirtualKey.Escape:
			Close();
			e.Handled = true;
			break;
		case VirtualKey.Left:
			Go(-1);
			e.Handled = true;
			break;
		case VirtualKey.Right:
			Go(1);
			e.Handled = true;
			break;
		}
	}

	private void StopPlayer()
	{
		MediaPlayer mediaPlayer = _player?.MediaPlayer;
		if ((object)mediaPlayer != null)
		{
			mediaPlayer.Pause();
			_player.SetMediaPlayer(null);
			mediaPlayer.Dispose();
		}
		_player = null;
	}

	private void UpdateChrome()
	{
		CloudFile current = Current;
		_title.Text = current.FileName;
		_detail.Text = $"{TelegramCloud.FormatBytes(current.SizeBytes)}  •  {current.Date.LocalDateTime:d MMM yyyy, HH:mm}  •  {((current.Parent == "/") ? "My Cloud" : current.Parent.TrimStart('/'))}";
		_counter.Text = ((_files.Count > 1) ? $"{_index + 1} / {_files.Count}" : "");
		_prev.Visibility = ((_index <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_next.Visibility = ((_index >= _files.Count - 1) ? Visibility.Collapsed : Visibility.Visible);
		((FontIcon)_star.Content).Glyph = (current.IsStarred ? "\ue735" : "\ue734");
		((FontIcon)_star.Content).Foreground = (current.IsStarred ? Brushes.Resource("ClawgramGoldBrush") : Brushes.Solid("#FFFFFF"));
		_copy.Visibility = ((FileKinds.Of(current.FileName, current.MimeType) == FileKind.Image) ? Visibility.Visible : Visibility.Collapsed);
	}

	private async Task ToggleStarAsync()
	{
		CloudFile f = Current;
		bool star = !f.IsStarred;
		if (await FileActions.SetStarredAsync(f, star))
		{
			CloudFile value = f with
			{
				Metadata = f.Metadata with
				{
					StarredAt = (star ? new long?(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : ((long?)null))
				}
			};
			if (_files is List<CloudFile> list)
			{
				list[_index] = value;
			}
			else
			{
				List<CloudFile> list2 = _files.ToList();
				list2[_index] = value;
				_files = list2;
			}
			UpdateChrome();
		}
	}

	private async Task LoadAsync()
	{
		try
		{
			await LoadCoreAsync();
		}
		catch (Exception e)
		{
			Fail("This file couldn't be shown here.");
		}
	}


	private async Task LoadCoreAsync()
	{
		int version = ++_version;
		_photo = null;
		_imagePath = null;
		// Built fresh on every load.  These used to be constructor fields, so the
		// second preview onward handed the same ProgressBar/TextBlock to a second
		// parent: UIElementCollection.Add threw 0x800F1000, the fire-and-forget
		// LoadAsync swallowed it, and the viewer stayed blank with no message.
		ProgressBar progress = new ProgressBar
		{
			Maximum = 1.0,
			Width = 260.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		TextBlock status = new TextBlock
		{
			Foreground = Brushes.Solid("#B3FFFFFF"),
			HorizontalAlignment = HorizontalAlignment.Center,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 420.0
		};
		StopPlayer();
		UpdateChrome();
		CloudFile file = Current;
		FileKind kind = FileKinds.Of(file.FileName, file.MimeType);
		string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
		_stage.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 14.0,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		var (foreground, background) = FileKinds.BrushesOf(kind);
		stackPanel.Children.Add(new Border
		{
			Width = 96.0,
			Height = 96.0,
			CornerRadius = new CornerRadius(28.0),
			Background = background,
			HorizontalAlignment = HorizontalAlignment.Center,
			Child = new FontIcon
			{
				Glyph = FileKinds.GlyphOf(file.FileName, kind),
				FontSize = 40.0,
				Foreground = foreground
			}
		});
		progress.Value = 0.0;
		progress.IsIndeterminate = true;
		status.Text = "Loading from Telegram · " + TelegramCloud.FormatBytes(file.SizeBytes);
		stackPanel.Children.Add(progress);
		stackPanel.Children.Add(status);
		_stage.Children.Add(stackPanel);
		string text;
		try
		{
			text = await FileActions.EnsureLocalCopyAsync(file, (double p) =>
			{
				DispatcherQueue.TryEnqueue(() =>
				{
					if (version == _version)
					{
						progress.IsIndeterminate = false;
						progress.Value = p;
						status.Text = $"Loading from Telegram · {p:P0} of {TelegramCloud.FormatBytes(file.SizeBytes)}";
					}
				});
			});
		}
		catch (Exception e)
		{
			if (version == _version)
			{
				Fail(Transfers.Friendly(e));
			}
			return;
		}
		if (version != _version)
		{
			return;
		}
		if (text == null)
		{
			Fail("Couldn't load this file.");
			return;
		}
		try
		{
			bool flag = kind == FileKind.Image;
			if (flag)
			{
				string text2 = ext;
				bool flag2 = ((text2 == ".heic" || text2 == ".heif") ? true : false);
				flag = flag2;
			}
			UIElement item;
			if (flag)
			{
				status.Text = "Preparing photo…";
				string path = await PreviewJpegAsync(text);
				if (version != _version)
				{
					return;
				}
				_imagePath = path;
				item = await ImageView(path);
			}
			else
			{
				if (kind != FileKind.Image)
				{
					goto IL_0508;
				}
				switch (ext)
				{
				case ".raw":
				case ".cr2":
				case ".nef":
				case ".dng":
					goto IL_0508;
				}
				_imagePath = text;
				item = await ImageView(text);
			}
			goto IL_0650;
			IL_0650:
			if (version == _version)
			{
				_stage.Children.Clear();
				_stage.Children.Add(item);
				DispatcherQueue.TryEnqueue(() =>
				{
					if (_photo != null && _photo.ActualWidth <= 0.0 && _stage.ActualWidth > 0.0)
					{
						_photo.MaxWidth = _stage.ActualWidth - 48.0;
						_photo.MaxHeight = _stage.ActualHeight - 24.0;
					}
				});
			}
			return;
			IL_0508:
			if ((uint)(kind - 1) <= 1u)
			{
				item = MediaView(text, kind == FileKind.Audio, file);
			}
			else if (ext == ".pdf")
			{
				item = await PdfView(text, version);
			}
			else
			{
				if (!FileKinds.TextExtensions.Contains(ext))
				{
					Fail("This file type can't be previewed in the app yet.");
					return;
				}
				item = await TextView(text);
			}
			goto IL_0650;
		}
		catch (Exception e)
		{
			if (version == _version)
			{
				Fail("This file couldn't be shown here.");
			}
		}
	}

	private void Fail(string message, bool canOpen = true)
	{
		_stage.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 14.0,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel.Children.Add(new FontIcon
		{
			Glyph = "\ue783",
			FontSize = 34.0,
			Foreground = Brushes.Solid("#B3FFFFFF")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = message,
			Foreground = Brushes.Solid("#FFFFFF"),
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 420.0,
			TextAlignment = TextAlignment.Center
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		Button button = new Button
		{
			Style = (Style)Application.Current.Resources["CardPillButton"],
			Content = "Try again"
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			LoadAsync();
		};
		stackPanel2.Children.Add(button);
		if (canOpen)
		{
			Button button2 = new Button
			{
				Style = (Style)Application.Current.Resources["InkPillButton"],
				Content = "Open with…"
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				FileActions.OpenExternallyAsync(Current, null, chooseApp: true);
			};
			stackPanel2.Children.Add(button2);
		}
		stackPanel.Children.Add(stackPanel2);
		_stage.Children.Add(stackPanel);
	}

	// Clicking the dark area around the photo closes the viewer; taps on the
	// photo, its scrollbars or the toolbar are left alone.
	private void OnBackdropTapped(object sender, TappedRoutedEventArgs e)
	{
		// The double-tap that opens the viewer can still be in flight when the
		// overlay becomes visible, so its Tapped lands here. Closing on that
		// gesture made the photo vanish the instant it appeared.
		if (Environment.TickCount64 - _openedAtTicks < 700)
		{
			return;
		}
		if (!(e.OriginalSource is DependencyObject source) || IsInteractive(source) || !IsInOverlay(source))
		{
			return;
		}
		Close();
	}

	private bool IsInOverlay(DependencyObject? element)
	{
		while (element != null)
		{
			if (ReferenceEquals(element, this))
			{
				return true;
			}
			element = VisualTreeHelper.GetParent(element);
		}
		return false;
	}

	private static bool IsInteractive(DependencyObject? element)
	{
		while (element != null)
		{
			if (element is Button || element is Image || element is TextBlock || element is TextBox || element is Slider || element is MediaPlayerElement)
			{
				return true;
			}
			element = VisualTreeHelper.GetParent(element);
		}
		return false;
	}

	private async void CopyImage()
	{
		string? path = _imagePath;
		if (path == null || !File.Exists(path))
		{
			return;
		}
		try
		{
			DataPackage dataPackage = new DataPackage();
			dataPackage.RequestedOperation = DataPackageOperation.Copy;
			// as a file (Explorer, Word, ...) and as bitmap data (image editors)
			StorageFile file = await StorageFile.GetFileFromPathAsync(path);
			dataPackage.SetStorageItems(new List<IStorageItem> { file });
			byte[] bytes = await File.ReadAllBytesAsync(path);
			InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
			await stream.WriteAsync(bytes.AsBuffer());
			stream.Seek(0uL);
			dataPackage.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
			Clipboard.SetContent(dataPackage);
			Clipboard.Flush();
			FileActions.Toast("Image copied to clipboard", "\ue8c8");
		}
		catch (Exception)
		{
			FileActions.Toast("Couldn't copy that image", "\ue783");
		}
	}

	private static Task<string> PreviewJpegAsync(string source)
	{
		return Task.Run(() =>
		{
			string text = Path.Combine(Path.GetDirectoryName(source), Path.GetFileNameWithoutExtension(source) + ".preview.jpg");
			FileInfo fileInfo = new FileInfo(source);
			FileInfo fileInfo2 = new FileInfo(text);
			if (fileInfo2.Exists && fileInfo2.Length > 0 && fileInfo2.LastWriteTimeUtc >= fileInfo.LastWriteTimeUtc)
			{
				return text;
			}
			ImageThumbs.WriteJpeg(source, text, 2560, 90);
			return text;
		});
	}

	private async Task<UIElement> ImageView(string path)
	{
		BitmapImage bitmap = new BitmapImage();
		IRandomAccessStreamWithContentType? stream = null;
		bool setSourceDone;
		bool decodeSeen;
		bool released;
		void Release()
		{
			// Only let go once SetSourceAsync has returned: disposing the stream
			// underneath an in-flight decode left the viewer blank on some files.
			if (setSourceDone && !released)
			{
				released = true;
				stream?.Dispose();
			}
		}
		setSourceDone = false;
		decodeSeen = false;
		released = false;
		// Subscribe first: SetSourceAsync can finish the decode before it returns,
		// and an event raised after that point is never delivered to a late handler.
		bitmap.ImageOpened += (sender, args) =>
		{
			decodeSeen = true;
			Release();
		};
		bitmap.ImageFailed += (sender, args) =>
		{
			decodeSeen = true;
			Release();
		};
		stream = await (await StorageFile.GetFileFromPathAsync(path)).OpenReadAsync();
		try
		{
			await bitmap.SetSourceAsync(stream);
		}
		catch (Exception se)
		{
			setSourceDone = true;
			Release();
			throw;
		}
		setSourceDone = true;
		if (decodeSeen)
		{
			Release();
		}
		Image image = new Image
		{
			Source = bitmap,
			Stretch = Stretch.Uniform
		};
		ScrollViewer scroller = new ScrollViewer
		{
			ZoomMode = ZoomMode.Enabled,
			MinZoomFactor = 1f,
			MaxZoomFactor = 8f,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollMode = ScrollMode.Auto,
			VerticalScrollMode = ScrollMode.Auto,
			Padding = new Thickness(24.0, 0.0, 24.0, 24.0),
			Content = image
		};
		scroller.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			// SizeChanged can fire before the overlay has a real size, and a negative
			// MaxWidth/MaxHeight collapses the image to nothing (an empty viewer).
			double maxWidth = e.NewSize.Width - 48.0;
			double maxHeight = e.NewSize.Height - 24.0;
			if (maxWidth > 0.0 && maxHeight > 0.0)
			{
				image.MaxWidth = maxWidth;
				image.MaxHeight = maxHeight;
			}
		};
		image.DoubleTapped += (object _, DoubleTappedRoutedEventArgs e) =>
		{
			scroller.ChangeView(null, null, (scroller.ZoomFactor > 1.01f) ? 1f : 2.5f);
		};
		_photo = image;
		return scroller;
	}

	private UIElement MediaView(string path, bool audio, CloudFile file)
	{
		_player = new MediaPlayerElement
		{
			AreTransportControlsEnabled = true,
			AutoPlay = true,
			Stretch = Stretch.Uniform,
			Margin = new Thickness(24.0, 0.0, 24.0, 24.0),
			Source = MediaSource.CreateFromUri(new Uri(path))
		};
		_player.TransportControls.IsCompact = audio;
		_player.TransportControls.IsZoomButtonVisible = !audio;
		if (!audio)
		{
			return _player;
		}
		Grid grid = new Grid();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 16.0,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 120.0)
		};
		var (foreground, background) = FileKinds.BrushesOf(FileKind.Audio);
		stackPanel.Children.Add(new Border
		{
			Width = 200.0,
			Height = 200.0,
			CornerRadius = new CornerRadius(40.0),
			Background = background,
			HorizontalAlignment = HorizontalAlignment.Center,
			Child = new FontIcon
			{
				Glyph = "\ue8d6",
				FontSize = 72.0,
				Foreground = foreground
			}
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = Path.GetFileNameWithoutExtension(file.FileName),
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brushes.Solid("#FFFFFF"),
			HorizontalAlignment = HorizontalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 520.0
		});
		grid.Children.Add(stackPanel);
		_player.VerticalAlignment = VerticalAlignment.Bottom;
		_player.MaxWidth = 720.0;
		grid.Children.Add(_player);
		return grid;
	}

	private async Task<UIElement> PdfView(string path, int version)
	{
		PdfDocument doc = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(path));
		StackPanel pages = new StackPanel
		{
			Spacing = 16.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			Padding = new Thickness(0.0, 0.0, 0.0, 32.0)
		};
		ScrollViewer result = new ScrollViewer
		{
			Content = pages,
			ZoomMode = ZoomMode.Enabled,
			MaxZoomFactor = 4f,
			MinZoomFactor = 0.5f,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		int count = (int)Math.Min(doc.PageCount, 60u);
		Task.Run(async () =>
		{
			for (uint i = 0u; i < count; i++)
			{
				if (version != _version)
				{
					return;
				}
				using PdfPage page = doc.GetPage(i);
				InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
				await page.RenderToStreamAsync(stream, new PdfPageRenderOptions
				{
					DestinationWidth = 1400u
				});
				TaskCompletionSource done = new TaskCompletionSource();
				DispatcherQueue.TryEnqueue(async () =>
				{
					try
					{
						if (version == _version)
						{
							BitmapImage bmp = new BitmapImage();
							stream.Seek(0uL);
							await bmp.SetSourceAsync(stream);
							pages.Children.Add(new Border
							{
								CornerRadius = new CornerRadius(6.0),
								Background = Brushes.Solid("#FFFFFF"),
								Child = new Image
								{
									Source = bmp,
									Width = 860.0,
									Stretch = Stretch.Uniform
								}
							});
						}
					}
					finally
					{
						done.TrySetResult();
					}
				});
				await done.Task;
			}
			if (doc.PageCount > count)
			{
				DispatcherQueue.TryEnqueue(() =>
				{
					pages.Children.Add(new TextBlock
					{
						Text = $"Showing the first {count} of {doc.PageCount} pages - use Open in app for the rest.",
						Foreground = Brushes.Solid("#B3FFFFFF"),
						HorizontalAlignment = HorizontalAlignment.Center
					});
				});
			}
		});
		return result;
	}

	private static async Task<UIElement> TextView(string path)
	{
		string text = await Task.Run(() =>
		{
			using StreamReader streamReader = new StreamReader(path, detectEncodingFromByteOrderMarks: true);
			char[] array = new char[400000];
			int length = streamReader.ReadBlock(array, 0, 400000);
			return new string(array, 0, length) + (streamReader.EndOfStream ? "" : "\n\n… (preview truncated - open in app for the full file)");
		});
		TextBlock content = new TextBlock
		{
			Text = text,
			FontFamily = new FontFamily("Cascadia Mono, Consolas"),
			FontSize = 13.0,
			IsTextSelectionEnabled = true,
			TextWrapping = TextWrapping.Wrap,
			Foreground = Brushes.Solid("#E6FFFFFF")
		};
		return new Border
		{
			Margin = new Thickness(24.0, 0.0, 24.0, 24.0),
			CornerRadius = new CornerRadius(18.0),
			Background = Brushes.Resource("ClawgramCardBrush"),
			Child = new ScrollViewer
			{
				Content = content,
				Padding = new Thickness(24.0, 20.0, 24.0, 20.0)
			}
		};
	}
}
