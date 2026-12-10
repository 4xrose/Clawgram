using System;
using System.ComponentModel;
using System.IO;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Clawgram.ViewModels;
using Windows.Foundation;

namespace Clawgram.Controls;

public static class Cards
{
	private static Style S(string key)
	{
		return (Style)Application.Current.Resources[key];
	}

	public static Button FolderCard(string name, string accent, string detail, double width, Action onClick, Action<FrameworkElement, Point>? onContext = null, bool synced = false)
	{
		FolderArt item = new FolderArt
		{
			Width = 50.0,
			Height = 41.0,
			Accent = accent,
			HorizontalAlignment = HorizontalAlignment.Left
		};
		Grid grid = new Grid();
		grid.Children.Add(item);
		if (synced)
		{
			Border border = new Border
			{
				Width = 24.0,
				Height = 24.0,
				CornerRadius = new CornerRadius(12.0),
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Top,
				Background = Brushes.Resource("ClawgramPressedBrush"),
				Child = new FontIcon
				{
					Glyph = "\ue895",
					FontSize = 11.0,
					Foreground = Brushes.Resource("ClawgramGreenBrush")
				}
			};
			ToolTipService.SetToolTip(border, "Auto sync is on");
			grid.Children.Add(border);
		}
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(new TextBlock
		{
			Text = name,
			Style = S("TitleText"),
			Margin = new Thickness(0.0, 26.0, 0.0, 2.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = detail,
			Style = S("CaptionText")
		});
		Button button = new Button
		{
			Style = S("CardButton"),
			Width = width,
			Content = stackPanel,
			Padding = new Thickness(18.0)
		};
		ToolTipService.SetToolTip(button, name);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		if (onContext != null)
		{
			button.RightTapped += (object s, RightTappedRoutedEventArgs e) =>
			{
				e.Handled = true;
				onContext(button, e.GetPosition(button));
			};
		}
		return button;
	}

	public static Button NewFolderCard(double width, Action onClick)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 12.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(20.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Background = Brushes.Resource("ClawgramPressedBrush"),
			Child = new FontIcon
			{
				Glyph = "\ue710",
				FontSize = 16.0
			}
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "New folder",
			Style = S("TitleText"),
			HorizontalAlignment = HorizontalAlignment.Center
		});
		Button button = new Button();
		button.Style = S("CardButton");
		button.Width = width;
		button.Content = stackPanel;
		button.Background = new SolidColorBrush(Colors.Transparent);
		button.BorderBrush = Brushes.Resource("ClawgramLineBrush");
		button.BorderThickness = new Thickness(1.5);
		button.VerticalAlignment = VerticalAlignment.Stretch;
		button.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		return button;
	}

	public static Button ListRow(string glyph, string iconColor, string title, string subtitle, Action onClick)
	{
		string text = Theme.Accent(iconColor);
		Grid grid = new Grid
		{
			ColumnSpacing = 14.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(12.0),
			Background = new LinearGradientBrush
			{
				StartPoint = new Point(0f, 0f),
				EndPoint = new Point(1f, 1f),
				GradientStops = 
				{
					new GradientStop
					{
						Color = Brushes.Solid("#D9" + text).Color,
						Offset = 0.0
					},
					new GradientStop
					{
						Color = Brushes.Solid("#FF" + text).Color,
						Offset = 1.0
					}
				}
			},
			Child = new FontIcon
			{
				Glyph = glyph,
				FontSize = 18.0,
				Foreground = Brushes.Solid("#FFFFFFFF")
			}
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Spacing = 1.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			Style = S("TitleText")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = subtitle,
			Style = S("CaptionText")
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		FontIcon fontIcon = new FontIcon
		{
			Glyph = "\ue76c",
			FontSize = 12.0,
			Foreground = Brushes.Resource("ClawgramMutedBrush")
		};
		Grid.SetColumn(fontIcon, 2);
		grid.Children.Add(fontIcon);
		Button button = new Button();
		button.Style = S("RowButton");
		button.Content = grid;
		button.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		return button;
	}

	public static Button FileRow(FileItem item, Action onClick, Action<FrameworkElement, Point>? onContext = null)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 14.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Grid grid2 = new Grid
		{
			Width = 42.0,
			Height = 42.0,
			CornerRadius = new CornerRadius(12.0),
			Background = item.KindContainer
		};
		FontIcon glyph = new FontIcon
		{
			Glyph = item.Glyph,
			FontSize = 17.0,
			Foreground = item.KindBrush
		};
		Image image = new Image
		{
			Stretch = Stretch.UniformToFill,
			Source = item.Thumbnail
		};
		grid2.Children.Add(glyph);
		grid2.Children.Add(image);
		glyph.Visibility = item.GlyphVisibility;
		item.PropertyChanged += (object? _, PropertyChangedEventArgs e) =>
		{
			if (!(e.PropertyName != "Thumbnail"))
			{
				image.Source = item.Thumbnail;
				glyph.Visibility = item.GlyphVisibility;
			}
		};
		grid.Children.Add(grid2);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Spacing = 1.0
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = item.Name,
			Style = S("TitleText"),
			FontWeight = FontWeights.Medium,
			MaxWidth = 420.0
		});
		if (item.IsStarred)
		{
			stackPanel2.Children.Add(new FontIcon
			{
				Glyph = "\ue735",
				FontSize = 11.0,
				Foreground = Brushes.Resource("ClawgramGoldBrush")
			});
		}
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(new TextBlock
		{
			Text = item.Location + "  •  " + item.DateText,
			Style = S("CaptionText")
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		TextBlock textBlock = new TextBlock
		{
			Text = item.SizeText,
			Style = S("CaptionText"),
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(textBlock, 2);
		grid.Children.Add(textBlock);
		Button button = new Button
		{
			Style = S("RowButton"),
			Content = grid,
			Padding = new Thickness(10.0, 8.0, 14.0, 8.0)
		};
		ToolTipService.SetToolTip(button, item.Name);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		if (onContext != null)
		{
			button.RightTapped += (object s, RightTappedRoutedEventArgs e) =>
			{
				e.Handled = true;
				onContext(button, e.GetPosition(button));
			};
		}
		return button;
	}

	public static ImageSource? Photo(string? path)
	{
		if (path == null || !File.Exists(path))
		{
			return null;
		}
		return new BitmapImage(new Uri(path));
	}
}
