using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Shapes;
using Clawgram.Controls;
using Clawgram.Core.Cloud;
using Clawgram.Core.Protocol;
using Clawgram.ViewModels;
using Windows.System;

namespace Clawgram;

public static class Dialogs
{
	public const string WebSettingsUrl = "https://github.com/4xrose/Clawgram";

	private static bool _readOnlyOpen;

	private static ContentDialog Base(XamlRoot root, string title, string? primary, string? close = "Cancel")
	{
		return new ContentDialog
		{
			XamlRoot = root,
			Title = title,
			PrimaryButtonText = (primary ?? ""),
			CloseButtonText = (close ?? ""),
			DefaultButton = ((primary != null) ? ContentDialogButton.Primary : ContentDialogButton.Close),
			RequestedTheme = Theme.Element,
			CornerRadius = new CornerRadius(24.0),
			PrimaryButtonStyle = (Style)Application.Current.Resources["AccentButtonStyle"]
		};
	}

	private static TextBlock Text(string text)
	{
		return new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 440.0,
			Foreground = Brushes.Resource("ClawgramInk2Brush"),
			LineHeight = 20.0
		};
	}

	public static async Task<string?> PromptAsync(XamlRoot root, string title, string label, string initial = "", string primary = "Save", Func<string, string?>? validate = null)
	{
		TextBox box = new TextBox
		{
			Header = label,
			Text = initial,
			MinWidth = 360.0
		};
		TextBlock error = new TextBlock
		{
			Foreground = Brushes.Resource("ClawgramRedBrush"),
			FontSize = 12.0,
			Visibility = Visibility.Collapsed
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0
		};
		stackPanel.Children.Add(box);
		stackPanel.Children.Add(error);
		ContentDialog dialog = Base(root, title, primary);
		dialog.Content = stackPanel;
		box.Loaded += (object _, RoutedEventArgs _) =>
		{
			box.Focus(FocusState.Programmatic);
			int num = initial.LastIndexOf('.');
			box.Select(0, (num > 0) ? num : initial.Length);
		};
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Validate();
		};
		Validate();
		return (await dialog.ShowAsync() == ContentDialogResult.Primary) ? box.Text.Trim() : null;
		void Validate()
		{
			string text = ((box.Text.Trim().Length == 0) ? "" : validate?.Invoke(box.Text));
			error.Text = text ?? "";
			error.Visibility = (string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible);
			dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0 && text == null;
		}
	}

	public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string message, string primary, bool destructive = false)
	{
		ContentDialog contentDialog = Base(root, title, primary);
		contentDialog.Content = Text(message);
		if (destructive)
		{
			MakeDestructive(contentDialog);
		}
		return await contentDialog.ShowAsync() == ContentDialogResult.Primary;
	}

	public static async Task<bool> YesNoAsync(XamlRoot root, string title, string message)
	{
		ContentDialog contentDialog = Base(root, title, "Yes", "No");
		contentDialog.Content = Text(message);
		return await contentDialog.ShowAsync() == ContentDialogResult.Primary;
	}

	private static void MakeDestructive(ContentDialog dialog)
	{
		dialog.DefaultButton = ContentDialogButton.Close;
		dialog.PrimaryButtonStyle = new Style(typeof(Button))
		{
			BasedOn = (Style)Application.Current.Resources["DefaultButtonStyle"],
			Setters = 
			{
				(SetterBase)new Setter(Control.BackgroundProperty, Brushes.Solid("#E5483B")),
				(SetterBase)new Setter(Control.ForegroundProperty, Brushes.Solid("#FFFFFF"))
			}
		};
	}

	public static async Task AlertAsync(XamlRoot root, string title, string message)
	{
		ContentDialog contentDialog = Base(root, title, null, "OK");
		contentDialog.Content = Text(message);
		await contentDialog.ShowAsync();
	}

	public static async Task ContentAsync(XamlRoot root, string title, UIElement content)
	{
		ContentDialog contentDialog = Base(root, title, null, "Close");
		contentDialog.Content = content;
		await contentDialog.ShowAsync();
	}

	public static Task<bool> ShowProAsync(XamlRoot root, ProReason? reason)
	{
		// Clawgram is free for everyone - nothing sits behind a paywall any more,
		// so this is a no-op that always reports "allowed". Kept public so every
		// existing call site stays valid.
		_ = root;
		_ = reason;
		return Task.FromResult(true);
	}

	private static async Task<bool> ShowProDialogAsync(XamlRoot root, ProReason? reason)
	{
		(string, string) tuple = reason switch
		{
			ProReason.FolderLimit => ("Folder limit reached", $"Free accounts can keep {2} cloud folders. Clawgram Pro makes them unlimited."), 
			ProReason.FolderSync => ("Automatic backup is Pro", "Clawgram Pro keeps your chosen PC folders backed up to your Telegram cloud, automatically."), 
			ProReason.Colours => ("More colours with Pro", "Free accounts get three folder colours. Clawgram Pro unlocks every colour on every device."), 
			ProReason.Glass => ("Silver Glass is Pro", "Keep the Silver Glass interface - frosted panels on a silver backdrop, in light and dark - with Clawgram Pro."), 
			ProReason.SyncBack => ("Sync back is Pro", "Clawgram Pro brings files added to a cloud folder - from your phone or the web - down to the paired folder on this PC."), 
			ProReason.FreeUpSpace => ("Free up space is Pro", "Clawgram Pro can move files to the Recycle Bin once they are safely backed up, so your PC keeps its space."), 
			ProReason.UploadedBadge => ("Uploaded badges are Pro", "Clawgram Pro marks every file on this PC that is already safe in your Telegram cloud."), 
			ProReason.VaultFolders => ("Vault folders are Pro", "Your Private Vault stays free. With Clawgram Pro you can also organise it into encrypted folders, in every colour. Folder names and colours are encrypted too."), 
			_ => ("Clawgram Pro", "More folders, more colours, and automatic backup - on every device you sign in to."), 
		};
		string item = tuple.Item1;
		string item2 = tuple.Item2;
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 16.0,
			MaxWidth = 440.0
		};
		stackPanel.Children.Add(Text(item2));
		StackPanel stackPanel2 = new StackPanel
		{
			Spacing = 10.0,
			Padding = new Thickness(16.0),
			CornerRadius = new CornerRadius(18.0),
			Background = Brushes.Resource("ClawgramSunkenBrush")
		};
		(string, string, string)[] array = new (string, string, string)[4]
		{
			("\ue895", "Automatic folder backup", "Keep PC folders synced to the cloud"),
			("\ue8b7", "Unlimited cloud folders", $"Free includes {2}"),
			("\ue790", "Every folder colour", "Free includes 3"),
			("\ue8f1", "Works everywhere", "Android, web, Mac and Windows")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string, string) tuple2 = array[i];
			string item3 = tuple2.Item1;
			string item4 = tuple2.Item2;
			string item5 = tuple2.Item3;
			Grid grid = new Grid
			{
				ColumnSpacing = 12.0
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			Border item6 = new Border
			{
				Width = 34.0,
				Height = 34.0,
				CornerRadius = new CornerRadius(17.0),
				Background = Brushes.Resource("ClawgramAccentContainerBrush"),
				Child = new FontIcon
				{
					Glyph = item3,
					FontSize = 15.0,
					Foreground = Brushes.Resource("ClawgramOnAccentContainerBrush")
				}
			};
			StackPanel stackPanel3 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel3.Children.Add(new TextBlock
			{
				Text = item4,
				FontWeight = FontWeights.SemiBold
			});
			stackPanel3.Children.Add(new TextBlock
			{
				Text = item5,
				FontSize = 12.0,
				Foreground = Brushes.Resource("ClawgramMutedBrush")
			});
			Grid.SetColumn(stackPanel3, 1);
			grid.Children.Add(item6);
			grid.Children.Add(stackPanel3);
			stackPanel2.Children.Add(grid);
		}
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "Have a code?",
			FontWeight = FontWeights.SemiBold
		});
		TextBox code = new TextBox
		{
			PlaceholderText = "XXXX-XXXX-XXXX",
			CharacterCasing = CharacterCasing.Upper
		};
		stackPanel.Children.Add(code);
		TextBlock status = new TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Visibility = Visibility.Collapsed
		};
		stackPanel.Children.Add(status);
		HyperlinkButton item7 = new HyperlinkButton
		{
			Content = "Get Clawgram Pro at clawgram.app",
			NavigateUri = new Uri("https://clawgram.app/pro"),
			Padding = new Thickness(0.0)
		};
		stackPanel.Children.Add(item7);
		ContentDialog dialog = Base(root, item, "Redeem code", "Not now");
		dialog.Content = stackPanel;
		dialog.IsPrimaryButtonEnabled = false;
		code.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = code.Text.Trim().Length >= 6;
		};
		bool granted = false;
		dialog.PrimaryButtonClick += async (ContentDialog d, ContentDialogButtonClickEventArgs args) =>
		{
			ContentDialogButtonClickDeferral deferral = args.GetDeferral();
			args.Cancel = true;
			dialog.IsPrimaryButtonEnabled = false;
			try
			{
				await AppServices.EnsureAccountAsync();
				Entitlement entitlement = await AppServices.RedeemAsync(code.Text.Trim());
				granted = entitlement.IsActive;
				status.Foreground = Brushes.Resource("ClawgramGreenBrush");
				TextBlock textBlock = status;
				string message = entitlement.Message;
				textBlock.Text = ((message != null && message.Length > 0) ? message : "Code applied - Clawgram Pro is active.");
				dialog.PrimaryButtonText = "";
				dialog.CloseButtonText = "Done";
			}
			catch (Exception ex)
			{
				status.Foreground = Brushes.Resource("ClawgramRedBrush");
				status.Text = ((ex is CloudException) ? ex.Message : Transfers.Friendly(ex));
				dialog.IsPrimaryButtonEnabled = true;
			}
			status.Visibility = Visibility.Visible;
			deferral.Complete();
		};
		await dialog.ShowAsync();
		return granted || AppServices.IsPro;
	}

	public static async Task<bool> ShowReadOnlyAsync(XamlRoot root, string title, string lead)
	{
		if (_readOnlyOpen)
		{
			return false;
		}
		_readOnlyOpen = true;
		try
		{
			StackPanel stackPanel = new StackPanel
			{
				Spacing = 14.0,
				MaxWidth = 440.0
			};
			stackPanel.Children.Add(Text(lead));
			StackPanel stackPanel2 = new StackPanel
			{
				Spacing = 10.0,
				Padding = new Thickness(16.0),
				CornerRadius = new CornerRadius(18.0),
				Background = Brushes.Resource("ClawgramSunkenBrush")
			};
			(string, string)[] array = new (string, string)[3]
			{
				("\ue73e", "Free: browse, open, preview and download"),
				("\ue898", "Pro: upload, drag and drop, and auto sync"),
				("\ue8b7", "Pro: create, rename, move and delete")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				StackPanel stackPanel3 = new StackPanel
				{
					Orientation = Orientation.Horizontal,
					Spacing = 10.0
				};
				stackPanel3.Children.Add(new FontIcon
				{
					Glyph = item,
					FontSize = 14.0,
					Foreground = Brushes.Resource("ClawgramAccentBrush")
				});
				stackPanel3.Children.Add(new TextBlock
				{
					Text = item2,
					TextWrapping = TextWrapping.Wrap
				});
				stackPanel2.Children.Add(stackPanel3);
			}
			stackPanel.Children.Add(stackPanel2);
			stackPanel.Children.Add(new TextBlock
			{
				Text = "Get or redeem Clawgram Pro in Settings on clawgram.app, then come back - it unlocks here automatically.",
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0,
				Foreground = Brushes.Resource("ClawgramMutedBrush")
			});
			ContentDialog contentDialog = Base(root, title, "Open Settings on the web", "Not now");
			contentDialog.SecondaryButtonText = "I have a code";
			contentDialog.Content = stackPanel;
			switch (await contentDialog.ShowAsync())
			{
			case ContentDialogResult.Primary:
				await Launcher.LaunchUriAsync(new Uri("https://github.com/4xrose/Clawgram"));
				FileActions.Toast("Opened clawgram.app - Pro unlocks here once it's active", "\ue774");
				return false;
			case ContentDialogResult.Secondary:
				_readOnlyOpen = false;
				return await ShowProAsync(root, null);
			default:
				return false;
			}
		}
		finally
		{
			_readOnlyOpen = false;
		}
	}

	public static async Task<(string Name, string Accent)?> NewFolderAsync(XamlRoot root, bool topLevel, bool isPro, string title = "New folder", string? initialAccent = null)
	{
		TextBox box = new TextBox
		{
			Header = "Folder name",
			PlaceholderText = "e.g. Photos",
			MinWidth = 380.0
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 18.0
		};
		stackPanel.Children.Add(box);
		Func<string> accent = null;
		if (topLevel)
		{
			var (item, func) = AccentPicker(initialAccent ?? "MINT", isPro);
			stackPanel.Children.Add(item);
			accent = func;
		}
		ContentDialog dialog = Base(root, title, "Create");
		dialog.Content = stackPanel;
		dialog.IsPrimaryButtonEnabled = false;
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0 && !box.Text.Contains('/');
		};
		box.Loaded += (object _, RoutedEventArgs _) =>
		{
			box.Focus(FocusState.Programmatic);
		};
		if (await dialog.ShowAsync() != ContentDialogResult.Primary)
		{
			return null;
		}
		return (box.Text.Trim(), accent?.Invoke() ?? initialAccent ?? "MINT");
	}

	public static async Task<(string Name, string Accent)?> EditFolderAsync(XamlRoot root, string name, string accent, bool isPro)
	{
		TextBox box = new TextBox
		{
			Header = "Folder name",
			Text = name,
			MinWidth = 380.0
		};
		(FrameworkElement, Func<string>) tuple = AccentPicker(accent, isPro);
		FrameworkElement item = tuple.Item1;
		Func<string> get = tuple.Item2;
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 18.0
		};
		stackPanel.Children.Add(box);
		stackPanel.Children.Add(item);
		ContentDialog dialog = Base(root, "Edit folder", "Save");
		dialog.Content = stackPanel;
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0 && !box.Text.Contains('/');
		};
		if (await dialog.ShowAsync() != ContentDialogResult.Primary)
		{
			return null;
		}
		return (box.Text.Trim(), get());
	}

	public static async Task<bool> ConfirmDeleteFolderAsync(XamlRoot root, string name, int? fileCount, bool savedMessages = false)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 14.0
		};
		string text;
		switch (fileCount)
		{
		case null:
			text = "Everything in it";
			break;
		case 0:
			text = "The folder is empty. It";
			break;
		case 1:
			text = "Its 1 file (including sub-folders)";
			break;
		default:
			text = $"Its {fileCount:N0} files (including sub-folders)";
			break;
		}
		string text2 = text;
		stackPanel.Children.Add(Text(text2 + " will be deleted from your Telegram cloud on every device. This can't be undone."));
		if (savedMessages)
		{
			stackPanel.Children.Add(Text("This folder lives in your Saved Messages. Only its files are removed; Saved Messages and everything else in it stay."));
		}
		CheckBox checkBox = new CheckBox
		{
			Content = "I understand these files will be deleted"
		};
		if (fileCount != 0)
		{
			stackPanel.Children.Add(checkBox);
		}
		ContentDialog dialog = Base(root, "Delete “" + name + "”?", "Delete folder");
		dialog.Content = stackPanel;
		MakeDestructive(dialog);
		dialog.IsPrimaryButtonEnabled = fileCount == 0;
		checkBox.Checked += (object _, RoutedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = true;
		};
		checkBox.Unchecked += (object _, RoutedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = false;
		};
		return await dialog.ShowAsync() == ContentDialogResult.Primary;
	}

	private static (FrameworkElement View, Func<string> Selected) AccentPicker(string current, bool isPro)
	{
		string selected = FolderProtocol.NormalizeAccent(current);
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 10.0
		};
		FolderArt preview = new FolderArt
		{
			Width = 46.0,
			Height = 38.0,
			Accent = selected
		};
		Grid grid = new Grid();
		grid.Children.Add(new TextBlock
		{
			Text = "Colour",
			VerticalAlignment = VerticalAlignment.Center
		});
		preview.HorizontalAlignment = HorizontalAlignment.Right;
		grid.Children.Add(preview);
		stackPanel.Children.Add(grid);
		VariableSizedWrapGrid variableSizedWrapGrid = new VariableSizedWrapGrid
		{
			Orientation = Orientation.Horizontal,
			MaximumRowsOrColumns = 5,
			ItemWidth = 76.0,
			ItemHeight = 74.0
		};
		List<(ToggleButton Button, string Accent)> buttons = new List<(ToggleButton, string)>();
		foreach (string validAccent in FolderProtocol.ValidAccents)
		{
			bool flag = !isPro && !FolderProtocol.IsFreeAccent(validAccent);
			AccentColors.Swatch swatch = AccentColors.For(validAccent);
			StackPanel stackPanel2 = new StackPanel
			{
				Spacing = 5.0,
				HorizontalAlignment = HorizontalAlignment.Center
			};
			Grid grid2 = new Grid
			{
				Width = 28.0,
				Height = 28.0,
				HorizontalAlignment = HorizontalAlignment.Center
			};
			grid2.Children.Add(new Ellipse
			{
				Fill = Brushes.Solid(swatch.Dot)
			});
			if (flag)
			{
				grid2.Children.Add(new FontIcon
				{
					Glyph = "\ue72e",
					FontSize = 12.0,
					Foreground = Brushes.Solid("#FFFFFF")
				});
			}
			stackPanel2.Children.Add(grid2);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = AccentColors.DisplayName(validAccent),
				FontSize = 11.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			ToggleButton toggleButton = new ToggleButton
			{
				Content = stackPanel2,
				Width = 70.0,
				Height = 66.0,
				Padding = new Thickness(2.0),
				IsChecked = (validAccent == selected),
				IsEnabled = !flag,
				CornerRadius = new CornerRadius(14.0)
			};
			ToolTipService.SetToolTip(toggleButton, flag ? (AccentColors.DisplayName(validAccent) + " - Pro") : AccentColors.DisplayName(validAccent));
			buttons.Add((toggleButton, validAccent));
			variableSizedWrapGrid.Children.Add(toggleButton);
		}
		foreach (var item2 in buttons)
		{
			var (button, accent) = item2;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				selected = accent;
				preview.Accent = accent;
				foreach (var item3 in buttons)
				{
					ToggleButton item = item3.Button;
					item.IsChecked = (object)item == button;
				}
			};
		}
		stackPanel.Children.Add(variableSizedWrapGrid);
		if (!isPro)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = "More colours with Clawgram Pro.",
				FontSize = 12.0,
				Foreground = Brushes.Resource("ClawgramMutedBrush")
			});
		}
		return (View: stackPanel, Selected: () => selected);
	}

	public static async Task<string?> ChooseFolderAsync(XamlRoot root, IReadOnlyList<string> folders, string title, string primary = "Move here")
	{
		AutoSuggestBox search = new AutoSuggestBox
		{
			PlaceholderText = "Filter folders",
			QueryIcon = new SymbolIcon(Symbol.Find)
		};
		ListView list = new ListView
		{
			SelectionMode = ListViewSelectionMode.Single,
			MaxHeight = 360.0,
			MinWidth = 380.0
		};
		Fill("");
		search.TextChanged += (AutoSuggestBox _, AutoSuggestBoxTextChangedEventArgs _) =>
		{
			Fill(search.Text.Trim());
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 10.0
		};
		stackPanel.Children.Add(search);
		stackPanel.Children.Add(list);
		ContentDialog dialog = Base(root, title, primary);
		dialog.Content = stackPanel;
		dialog.IsPrimaryButtonEnabled = false;
		list.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = list.SelectedItem != null;
		};
		if (await dialog.ShowAsync() != ContentDialogResult.Primary)
		{
			return null;
		}
		return (list.SelectedItem as FrameworkElement)?.Tag as string;
		void Fill(string q)
		{
			list.Items.Clear();
			foreach (string item in folders.Where((string f) => q.Length == 0 || f.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
			{
				StackPanel stackPanel2 = new StackPanel
				{
					Orientation = Orientation.Horizontal,
					Spacing = 12.0,
					Tag = item,
					Padding = new Thickness(0.0, 4.0, 0.0, 4.0)
				};
				if (item == "/")
				{
					stackPanel2.Children.Add(new FontIcon
					{
						Glyph = "\ue753",
						FontSize = 18.0,
						Foreground = Brushes.Resource("ClawgramAccentBrush")
					});
				}
				else
				{
					stackPanel2.Children.Add(new FolderArt
					{
						Width = 22.0,
						Height = 18.0,
						Accent = "MINT",
						VerticalAlignment = VerticalAlignment.Center
					});
				}
				stackPanel2.Children.Add(new TextBlock
				{
					Text = ((item == "/") ? "My Cloud" : item.TrimStart('/')),
					VerticalAlignment = VerticalAlignment.Center
				});
				list.Items.Add(stackPanel2);
			}
		}
	}
}
