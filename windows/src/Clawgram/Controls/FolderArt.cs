using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Clawgram.Core.Protocol;
using Clawgram.ViewModels;

namespace Clawgram.Controls;

public sealed class FolderArt : Grid
{
	public static readonly DependencyProperty AccentProperty = DependencyProperty.Register("Accent", typeof(string), typeof(FolderArt), new PropertyMetadata("MINT", (DependencyObject d, DependencyPropertyChangedEventArgs _) =>
	{
		((FolderArt)d).ApplyColors();
	}));

	private readonly Border _tab = new Border();

	private readonly Border _back = new Border();

	private readonly Border _front = new Border();

	private readonly Border _shine = new Border
	{
		Background = Brushes.Solid("#47FFFFFF")
	};

	public string Accent
	{
		get
		{
			return (string)GetValue(AccentProperty);
		}
		set
		{
			SetValue(AccentProperty, value);
		}
	}

	public FolderArt()
	{
		Width = 46.0;
		Height = 38.0;
		IsHitTestVisible = false;
		Border[] array = new Border[4] { _tab, _back, _front, _shine };
		foreach (Border border in array)
		{
			border.HorizontalAlignment = HorizontalAlignment.Left;
			border.VerticalAlignment = VerticalAlignment.Top;
			Children.Add(border);
		}
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Layout();
		};
		ApplyColors();
		Layout();
	}

	private void ApplyColors()
	{
		AccentColors.Swatch swatch = AccentColors.For(Accent);
		SolidColorBrush background = Brushes.Solid(swatch.Back);
		_tab.Background = background;
		_back.Background = background;
		_front.Background = Brushes.Solid(swatch.Dot);
	}

	private void Layout()
	{
		double num = (double.IsNaN(Width) ? ActualWidth : Width);
		double num2 = (double.IsNaN(Height) ? ActualHeight : Height);
		if (!(num <= 0.0) && !(num2 <= 0.0))
		{
			double uniformRadius = 0.16 * num;
			Place(_tab, 0.0, 0.0, 0.46 * num, 0.4 * num2, new CornerRadius(uniformRadius));
			Place(_back, 0.0, 0.14 * num2, num, 0.86 * num2, new CornerRadius(uniformRadius));
			Place(_front, 0.0, 0.3 * num2, num, 0.7 * num2, new CornerRadius(uniformRadius));
			Place(_shine, 0.12 * num, 0.4 * num2, 0.3 * num, Math.Max(2.0, 0.06 * num2), new CornerRadius(100.0));
		}
	}

	private static void Place(Border b, double x, double y, double w, double h, CornerRadius r)
	{
		b.Margin = new Thickness(x, y, 0.0, 0.0);
		b.Width = w;
		b.Height = h;
		b.CornerRadius = r;
	}
}
