using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Clawgram;

/// <summary>
/// The one-time warm welcome that tells people Clawgram is free for everyone -
/// every feature unlocked, no subscription, no codes, open source.
/// Shown once per install (<see cref="AppSettings.FreeAnnouncementSeen"/>).
/// </summary>
internal static class FreeWelcome
{
	private static bool _shownThisRun;

	/// <summary>Shows the announcement the first time the shell loads after an upgrade.</summary>
	public static async Task ShowOnceAsync(XamlRoot? root)
	{
		if (root == null || _shownThisRun || AppSettings.Current.FreeAnnouncementSeen)
		{
			return;
		}
		_shownThisRun = true;
		AppSettings.Current.FreeAnnouncementSeen = true;
		AppSettings.Current.Save();
		await ShowAsync(root);
	}

	public static async Task ShowAsync(XamlRoot root)
	{
		// ---- warm gradient card -------------------------------------------------
		LinearGradientBrush gradient = new LinearGradientBrush
		{
			StartPoint = new Point(0.0, 0.0),
			EndPoint = new Point(1.0, 1.0),
		};
		gradient.GradientStops.Add(new GradientStop { Offset = 0.00, Color = Color.FromArgb(255, 255, 176, 74) });
		gradient.GradientStops.Add(new GradientStop { Offset = 0.55, Color = Color.FromArgb(255, 255, 106, 92) });
		gradient.GradientStops.Add(new GradientStop { Offset = 1.00, Color = Color.FromArgb(255, 214, 61, 126) });

		Border card = new Border
		{
			Background = gradient,
			CornerRadius = new CornerRadius(22.0),
			BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(30.0, 26.0, 30.0, 24.0),
			MinWidth = 380.0,
			MaxWidth = 460.0,
			Opacity = 0.0,
		};

		// ---- the mark: soft glow, app logo, sparkles ----------------------------
		Ellipse glow = new Ellipse
		{
			Width = 172.0,
			Height = 172.0,
			Fill = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
			IsHitTestVisible = false,
			Opacity = 0.30,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		ScaleTransform glowScale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
		glow.RenderTransform = glowScale;
		glow.RenderTransformOrigin = new Point(0.5, 0.5);

		Image logo = new Image
		{
			Width = 104.0,
			Height = 104.0,
			Source = SafeLogo(),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};

		FontIcon fallback = new FontIcon
		{
			Glyph = "\uE734",
			FontSize = 62.0,
			Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Visibility = Visibility.Collapsed,
		};
		logo.ImageFailed += (object _, ExceptionRoutedEventArgs _) =>
		{
			logo.Visibility = Visibility.Collapsed;
			fallback.Visibility = Visibility.Visible;
		};

		FontIcon sparkle1 = Sparkle(19.0, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(10.0, 4.0, 0.0, 0.0));
		FontIcon sparkle2 = Sparkle(12.0, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0.0, 16.0, 14.0, 0.0));
		FontIcon sparkle3 = Sparkle(15.0, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0.0, 0.0, 6.0, 8.0));

		Grid iconLayer = new Grid { Height = 138.0 };
		iconLayer.Children.Add(glow);
		iconLayer.Children.Add(logo);
		iconLayer.Children.Add(fallback);
		iconLayer.Children.Add(sparkle1);
		iconLayer.Children.Add(sparkle2);
		iconLayer.Children.Add(sparkle3);

		// ---- copy ---------------------------------------------------------------
		TextBlock headline = new TextBlock
		{
			Text = "Clawgram is free now for everyone",
			FontSize = 25.0,
			FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
			Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)),
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0),
			Opacity = 0.0,
		};

		TextBlock sub = new TextBlock
		{
			Text = "Every feature is unlocked - automatic backup, unlimited folders, every colour and the Private Vault. No subscription, no codes, no catch.\n\nClawgram is open source, and it stays free forever.",
			FontSize = 13.5,
			Foreground = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)),
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			MaxWidth = 380.0,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Opacity = 0.0,
		};

		StackPanel layout = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
		layout.Children.Add(iconLayer);
		layout.Children.Add(headline);
		layout.Children.Add(sub);
		card.Child = layout;

		// ---- entrance + ambient motion -----------------------------------------
		ScaleTransform cardScale = new ScaleTransform { ScaleX = 0.94, ScaleY = 0.94 };
		card.RenderTransform = cardScale;
		card.RenderTransformOrigin = new Point(0.5, 0.5);

		ScaleTransform iconScale = new ScaleTransform { ScaleX = 0.5, ScaleY = 0.5 };
		iconLayer.RenderTransform = iconScale;
		iconLayer.RenderTransformOrigin = new Point(0.5, 0.5);

		TranslateTransform headShift = new TranslateTransform { Y = 16.0 };
		headline.RenderTransform = headShift;
		TranslateTransform subShift = new TranslateTransform { Y = 16.0 };
		sub.RenderTransform = subShift;

		Storyboard story = new Storyboard();

		AddEnter(story, card, "Opacity", 0.0, 1.0, 380.0, 0.0, null);
		AddEnter(story, cardScale, "ScaleX", 0.94, 1.0, 520.0, 0.0, Cubic());
		AddEnter(story, cardScale, "ScaleY", 0.94, 1.0, 520.0, 0.0, Cubic());

		AddEnter(story, iconScale, "ScaleX", 0.5, 1.0, 640.0, 90.0, Back());
		AddEnter(story, iconScale, "ScaleY", 0.5, 1.0, 640.0, 90.0, Back());

		AddEnter(story, headline, "Opacity", 0.0, 1.0, 420.0, 170.0, null);
		AddEnter(story, headShift, "Y", 16.0, 0.0, 470.0, 170.0, Cubic());

		AddEnter(story, sub, "Opacity", 0.0, 1.0, 430.0, 270.0, null);
		AddEnter(story, subShift, "Y", 16.0, 0.0, 470.0, 270.0, Cubic());

		AddPulse(story, glow, "Opacity", 0.28, 0.80, 1500.0, 0.0);
		AddPulse(story, glowScale, "ScaleX", 1.0, 1.16, 1500.0, 0.0);
		AddPulse(story, glowScale, "ScaleY", 1.0, 1.16, 1500.0, 0.0);
		AddPulse(story, sparkle1, "Opacity", 0.15, 0.95, 900.0, 0.0);
		AddPulse(story, sparkle2, "Opacity", 0.15, 0.95, 1150.0, 320.0);
		AddPulse(story, sparkle3, "Opacity", 0.15, 0.95, 1000.0, 640.0);

		card.Loaded += (object _, RoutedEventArgs _) => story.Begin();

		ContentDialog dialog = new ContentDialog
		{
			XamlRoot = root,
			Content = card,
			CloseButtonText = "Enjoy Clawgram",
			DefaultButton = ContentDialogButton.Close,
			RequestedTheme = ElementTheme.Dark,
		};

		try
		{
			await dialog.ShowAsync();
		}
		catch (Exception)
		{
			// Another dialog is already open, or the window is going away.
		}
	}

	private static ImageSource? SafeLogo()
	{
		try
		{
			return new BitmapImage(new Uri("ms-appx:///Assets/Square150x150Logo.png"));
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static FontIcon Sparkle(double size, HorizontalAlignment horizontal, VerticalAlignment vertical, Thickness margin)
	{
		return new FontIcon
		{
			Glyph = "\uE734",
			FontSize = size,
			Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 244, 214)),
			HorizontalAlignment = horizontal,
			VerticalAlignment = vertical,
			Margin = margin,
			Opacity = 0.0,
			IsHitTestVisible = false,
		};
	}

	private static CubicEase Cubic()
	{
		return new CubicEase { EasingMode = EasingMode.EaseOut };
	}

	private static BackEase Back()
	{
		return new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
	}

	private static void AddEnter(Storyboard story, DependencyObject target, string property, double from, double to, double milliseconds, double delayMilliseconds, EasingFunctionBase? easing)
	{
		DoubleAnimation animation = new DoubleAnimation
		{
			From = from,
			To = to,
			Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
			BeginTime = TimeSpan.FromMilliseconds(delayMilliseconds),
			EnableDependentAnimation = true,
		};
		if (easing != null)
		{
			animation.EasingFunction = easing;
		}
		Storyboard.SetTarget(animation, target);
		Storyboard.SetTargetProperty(animation, property);
		story.Children.Add(animation);
	}

	private static void AddPulse(Storyboard story, DependencyObject target, string property, double from, double to, double milliseconds, double delayMilliseconds)
	{
		DoubleAnimation animation = new DoubleAnimation
		{
			From = from,
			To = to,
			Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
			BeginTime = TimeSpan.FromMilliseconds(delayMilliseconds),
			AutoReverse = true,
			RepeatBehavior = RepeatBehavior.Forever,
			EnableDependentAnimation = true,
		};
		Storyboard.SetTarget(animation, target);
		Storyboard.SetTargetProperty(animation, property);
		story.Children.Add(animation);
	}
}
