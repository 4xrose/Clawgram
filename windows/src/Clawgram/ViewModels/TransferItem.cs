using System;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Clawgram.ViewModels;

public sealed class TransferItem : Observable
{
	private double _progress;

	private string _status = "Waiting";

	private bool _isActive = true;

	private bool _failed;

	private bool _skipped;

	public string Name { get; }

	public bool IsUpload { get; }

	public string? Folder { get; }

	public string? LocalPath { get; }

	public FileKind Kind { get; }

	public string Glyph { get; }

	public SolidColorBrush KindBrush { get; }

	public SolidColorBrush KindContainer { get; }

	public string DirectionGlyph
	{
		get
		{
			if (!IsUpload)
			{
				return "\ue896";
			}
			return "\ue898";
		}
	}

	public string FolderText
	{
		get
		{
			if (Folder != null)
			{
				if (!(Folder == "/"))
				{
					return Folder.TrimStart('/');
				}
				return "My Cloud";
			}
			return "";
		}
	}

	public CancellationTokenSource Cancel { get; private set; } = new CancellationTokenSource();

	public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;

	public double Progress
	{
		get
		{
			return _progress;
		}
		set
		{
			Set(ref _progress, value, "Progress");
		}
	}

	public string Status
	{
		get
		{
			return _status;
		}
		set
		{
			Set(ref _status, value, "Status");
		}
	}

	public bool IsActive
	{
		get
		{
			return _isActive;
		}
		set
		{
			Set(ref _isActive, value, "IsActive");
			Raise("CancelVisibility");
			Raise("ProgressVisibility");
			Raise("RetryVisibility");
			Raise("StateGlyphVisibility");
		}
	}

	public bool Failed
	{
		get
		{
			return _failed;
		}
		set
		{
			Set(ref _failed, value, "Failed");
			Raise("StatusBrush");
			Raise("RetryVisibility");
			Raise("StateGlyph");
			Raise("StateBrush");
		}
	}

	public bool Skipped
	{
		get
		{
			return _skipped;
		}
		set
		{
			Set(ref _skipped, value, "Skipped");
			Raise("StateGlyph");
		}
	}

	public Visibility CancelVisibility
	{
		get
		{
			if (!IsActive)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Visibility ProgressVisibility
	{
		get
		{
			if (!IsActive)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Visibility RetryVisibility
	{
		get
		{
			if (IsActive || !Failed || !IsUpload || LocalPath == null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Visibility StateGlyphVisibility
	{
		get
		{
			if (!IsActive)
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public string StateGlyph
	{
		get
		{
			if (!Failed)
			{
				if (!Skipped)
				{
					return "\ue73e";
				}
				return "\ue8fb";
			}
			return "\ue783";
		}
	}

	public Brush StateBrush
	{
		get
		{
			if (!Failed)
			{
				return Brushes.Resource("ClawgramGreenBrush");
			}
			return Brushes.Resource("ClawgramRedBrush");
		}
	}

	public Brush StatusBrush
	{
		get
		{
			if (!Failed)
			{
				return Brushes.Resource("ClawgramMutedBrush");
			}
			return Brushes.Resource("ClawgramRedBrush");
		}
	}

	public TransferItem(string name, bool upload, string? folder = null, string? localPath = null)
	{
		Name = name;
		IsUpload = upload;
		Folder = folder;
		LocalPath = localPath;
		Kind = FileKinds.Of(name, null);
		(SolidColorBrush, SolidColorBrush) tuple = FileKinds.BrushesOf(Kind);
		KindBrush = tuple.Item1;
		KindContainer = tuple.Item2;
		Glyph = FileKinds.GlyphOf(name, Kind);
	}

	public void ResetForRetry()
	{
		Cancel = new CancellationTokenSource();
		Failed = false;
		Skipped = false;
		Progress = 0.0;
		Status = "Waiting";
		IsActive = true;
	}
}
