using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Clawgram.Core.Vault;
using Clawgram.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace Clawgram.Pages;

public static class VaultDialogs
{
	private static ContentDialog Base(XamlRoot root, string title, string primary)
	{
		return new ContentDialog
		{
			XamlRoot = root,
			Title = title,
			PrimaryButtonText = primary,
			CloseButtonText = "Cancel",
			DefaultButton = ContentDialogButton.Primary,
			RequestedTheme = Theme.Element,
			CornerRadius = new CornerRadius(24.0),
			PrimaryButtonStyle = (Style)Application.Current.Resources["AccentButtonStyle"]
		};
	}

	private static TextBlock Error()
	{
		return new TextBlock
		{
			Foreground = Brushes.Resource("ClawgramRedBrush"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Visibility = Visibility.Collapsed
		};
	}

	private static void Show(TextBlock error, string? text)
	{
		error.Text = text ?? "";
		error.Visibility = ((text == null) ? Visibility.Collapsed : Visibility.Visible);
	}

	public static async Task<byte[]?> AskRecoveryKeyAsync(XamlRoot root, VaultService vault)
	{
		TextBox box = new TextBox
		{
			Header = "Recovery key",
			PlaceholderText = "XXXX-XXXX-XXXX-…",
			MinWidth = 380.0,
			FontFamily = new FontFamily("Consolas")
		};
		TextBlock error = Error();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 10.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 420.0,
			Text = "Enter the recovery key you saved when you set up the vault. Spaces, dashes and upper/lower case don't matter."
		});
		stackPanel.Children.Add(box);
		stackPanel.Children.Add(error);
		ContentDialog contentDialog = Base(root, "Reset your vault PIN", "Continue");
		contentDialog.Content = stackPanel;
		byte[] mk = null;
		contentDialog.PrimaryButtonClick += async (ContentDialog d, ContentDialogButtonClickEventArgs args) =>
		{
			ContentDialogButtonClickDeferral deferral = args.GetDeferral();
			try
			{
				Show(error, "Checking…");
				mk = await vault.TryRecoveryKeyAsync(box.Text);
				if (mk == null)
				{
					Show(error, "That recovery key doesn't match this vault.");
					args.Cancel = true;
				}
			}
			finally
			{
				deferral.Complete();
			}
		};
		return (await contentDialog.ShowAsync() == ContentDialogResult.Primary) ? mk : null;
	}

	public static async Task<string?> AskNewPinAsync(XamlRoot root, string title, string? lead = null)
	{
		PasswordBox a = new PasswordBox
		{
			Header = "New PIN (6+ digits) or password",
			MinWidth = 360.0
		};
		PasswordBox b = new PasswordBox
		{
			Header = "Type it again"
		};
		TextBlock error = Error();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 10.0
		};
		if (lead != null)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = lead,
				TextWrapping = TextWrapping.Wrap,
				MaxWidth = 420.0
			});
		}
		stackPanel.Children.Add(a);
		stackPanel.Children.Add(b);
		stackPanel.Children.Add(error);
		ContentDialog dialog = Base(root, title, "Save");
		dialog.Content = stackPanel;
		a.PasswordChanged += (object _, RoutedEventArgs _) =>
		{
			Validate();
		};
		b.PasswordChanged += (object _, RoutedEventArgs _) =>
		{
			Validate();
		};
		Validate();
		return (await dialog.ShowAsync() == ContentDialogResult.Primary) ? a.Password : null;
		void Validate()
		{
			string text = null;
			if (a.Password.Length > 0 && !VaultCrypto.IsValidPassword(a.Password))
			{
				text = "Use at least 6 digits or characters.";
			}
			else if (b.Password.Length > 0 && a.Password != b.Password)
			{
				text = "The two entries don't match.";
			}
			Show(error, text);
			dialog.IsPrimaryButtonEnabled = text == null && a.Password.Length > 0 && a.Password == b.Password;
		}
	}

	public static async Task<bool> ConfirmCurrentPinAsync(XamlRoot root, VaultService vault, string title)
	{
		PasswordBox box = new PasswordBox
		{
			Header = "Current PIN or password",
			MinWidth = 360.0
		};
		TextBlock error = Error();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 10.0
		};
		stackPanel.Children.Add(box);
		stackPanel.Children.Add(error);
		ContentDialog contentDialog = Base(root, title, "Continue");
		contentDialog.Content = stackPanel;
		bool ok = false;
		contentDialog.PrimaryButtonClick += async (ContentDialog d, ContentDialogButtonClickEventArgs args) =>
		{
			ContentDialogButtonClickDeferral deferral = args.GetDeferral();
			try
			{
				VaultThrottleState state = VaultHost.LoadThrottle();
				TimeSpan timeSpan = VaultThrottle.Remaining(state, VaultHost.NowMs);
				if (timeSpan > TimeSpan.Zero)
				{
					Show(error, $"Too many wrong attempts. Try again in {Math.Ceiling(timeSpan.TotalMinutes)} min.");
					args.Cancel = true;
				}
				else
				{
					Show(error, "Checking…");
					ok = await vault.VerifyPasswordAsync(box.Password);
					if (ok)
					{
						VaultThrottle.RegisterSuccess(state);
						VaultHost.SaveThrottle(state);
					}
					else
					{
						VaultThrottle.RegisterFailure(state, VaultHost.NowMs);
						VaultHost.SaveThrottle(state);
						Show(error, "That PIN isn't right.");
						box.Password = "";
						args.Cancel = true;
					}
				}
			}
			finally
			{
				deferral.Complete();
			}
		};
		return (await contentDialog.ShowAsync() == ContentDialogResult.Primary) & ok;
	}

	public static async Task ShowRecoveryKeyAsync(XamlRoot root, string key)
	{
		TextBlock item = new TextBlock
		{
			Text = key,
			FontFamily = new FontFamily("Consolas"),
			FontSize = 18.0,
			IsTextSelectionEnabled = true,
			TextWrapping = TextWrapping.Wrap
		};
		Button button = new Button
		{
			Content = "Copy",
			Style = (Style)Application.Current.Resources["CardPillButton"]
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			DataPackage dataPackage = new DataPackage();
			dataPackage.SetText(key);
			Clipboard.SetContent(dataPackage);
			FileActions.Toast("Recovery key copied", "\ue8c8");
		};
		CheckBox checkBox = new CheckBox
		{
			Content = "I saved my new recovery key somewhere safe"
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 12.0,
			MaxWidth = 440.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			Text = "Your old recovery key no longer works. Save this one - it can't be shown again."
		});
		stackPanel.Children.Add(item);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(checkBox);
		ContentDialog dialog = new ContentDialog
		{
			XamlRoot = root,
			Title = "New recovery key",
			Content = stackPanel,
			PrimaryButtonText = "Done",
			IsPrimaryButtonEnabled = false,
			RequestedTheme = Theme.Element,
			CornerRadius = new CornerRadius(24.0)
		};
		checkBox.Checked += (object _, RoutedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = true;
		};
		checkBox.Unchecked += (object _, RoutedEventArgs _) =>
		{
			dialog.IsPrimaryButtonEnabled = false;
		};
		await dialog.ShowAsync();
	}

	public static async Task<string?> ChooseFolderAsync(XamlRoot root, IReadOnlyList<string> folders, string title)
	{
		ListView list = new ListView
		{
			SelectionMode = ListViewSelectionMode.Single,
			MaxHeight = 360.0,
			MinWidth = 380.0
		};
		foreach (string folder in folders)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 12.0,
				Tag = folder,
				Padding = new Thickness(0.0, 4.0, 0.0, 4.0)
			};
			stackPanel.Children.Add(new FontIcon
			{
				Glyph = ((folder == "/") ? "\ue72e" : "\ue8b7"),
				FontSize = 16.0,
				Foreground = Brushes.Resource("ClawgramAccentBrush")
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = ((folder == "/") ? "Vault" : folder.TrimStart('/')),
				VerticalAlignment = VerticalAlignment.Center
			});
			list.Items.Add(stackPanel);
		}
		ContentDialog dialog = Base(root, title, "Move here");
		dialog.Content = list;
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
	}
}
