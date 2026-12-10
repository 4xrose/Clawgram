using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;
using Clawgram.Core.Td;
using WinRT;
using Windows.System;

namespace Clawgram.Pages;

public sealed partial class SignInPage : Page
{
	private bool _qrRequested;

	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	
	public SignInPage()
	{
		InitializeComponent();
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Apply(AppServices.Session.State);
		};
	}

	public void Apply(AuthState state)
	{
		Busy.Visibility = Visibility.Collapsed;
		SetEnabled(enabled: true);
		PhoneStep.Visibility = Visibility.Collapsed;
		QrStep.Visibility = Visibility.Collapsed;
		CodeStep.Visibility = Visibility.Collapsed;
		PasswordStep.Visibility = Visibility.Collapsed;
		OtherStep.Visibility = Visibility.Collapsed;
		switch (state.Step)
		{
		case AuthStep.WaitPhone:
			_qrRequested = false;
			PhoneStep.Visibility = Visibility.Visible;
			PhoneBox.Focus(FocusState.Programmatic);
			break;
		case AuthStep.WaitQrConfirmation:
		{
			QrStep.Visibility = Visibility.Visible;
			string qrLink = state.QrLink;
			if (qrLink != null && qrLink.Length > 0)
			{
				QrImage.Source = RenderQr(qrLink);
			}
			break;
		}
		case AuthStep.WaitCode:
		{
			CodeStep.Visibility = Visibility.Visible;
			TextBlock codeHint = CodeHint;
			string? obj = state.CodeKind ?? "from Telegram";
			string codeDeliveredTo = state.CodeDeliveredTo;
			codeHint.Text = "We sent a code " + obj + ((codeDeliveredTo != null && codeDeliveredTo.Length > 0) ? (" for +" + codeDeliveredTo.TrimStart('+') + ".") : ".");
			CodeBox.Text = "";
			CodeBox.Focus(FocusState.Programmatic);
			break;
		}
		case AuthStep.WaitPassword:
			PasswordStep.Visibility = Visibility.Visible;
			PasswordHint.Text = (string.IsNullOrEmpty(state.PasswordHint) ? "" : ("Hint: " + state.PasswordHint));
			PasswordHint.Visibility = (string.IsNullOrEmpty(state.PasswordHint) ? Visibility.Collapsed : Visibility.Visible);
			PasswordBox.Password = "";
			PasswordBox.Focus(FocusState.Programmatic);
			break;
		case AuthStep.WaitEmail:
			OtherStep.Visibility = Visibility.Visible;
			OtherText.Text = "Telegram wants to confirm a login email for this account. Set it up in the official Telegram app, then sign in here again.";
			break;
		case AuthStep.WaitRegistration:
			OtherStep.Visibility = Visibility.Visible;
			OtherText.Text = "This number has no Telegram account yet. Create one in the official Telegram app first, then sign in here.";
			break;
		}
	}

	private static BitmapImage RenderQr(string link)
	{
		using QRCodeGenerator qRCodeGenerator = new QRCodeGenerator();
		using QRCodeData data = qRCodeGenerator.CreateQrCode(link, QRCodeGenerator.ECCLevel.M);
		byte[] graphic = new PngByteQRCode(data).GetGraphic(10);
		BitmapImage bitmapImage = new BitmapImage();
		using MemoryStream stream = new MemoryStream(graphic);
		bitmapImage.SetSource(stream.AsRandomAccessStream());
		return bitmapImage;
	}

	private async Task RunAsync(Func<Task> action)
	{
		Error.IsOpen = false;
		Busy.Visibility = Visibility.Visible;
		SetEnabled(enabled: false);
		try
		{
			await action();
			AuthStep step = AppServices.Session.State.Step;
			if ((step != AuthStep.Starting && (uint)(step - 8) > 1u) || 1 == 0)
			{
				Apply(AppServices.Session.State);
			}
		}
		catch (TdException ex)
		{
			Error.Message = ex.Friendly;
			Error.IsOpen = true;
			Busy.Visibility = Visibility.Collapsed;
			SetEnabled(enabled: true);
		}
	}

	private void SetEnabled(bool enabled)
	{
		PhoneButton.IsEnabled = enabled;
		CodeButton.IsEnabled = enabled;
		PasswordButton.IsEnabled = enabled;
	}

	private void OnSubmitPhone(object sender, RoutedEventArgs e)
	{
		string phone = new string(PhoneBox.Text.Where((char c) => char.IsDigit(c) || c == '+').ToArray());
		if (phone.Count(char.IsDigit) < 7)
		{
			Error.Message = "Enter your full phone number, including the country code.";
			Error.IsOpen = true;
		}
		else
		{
			RunAsync(() => AppServices.Session.SubmitPhoneAsync(phone));
		}
	}

	private void OnSubmitCode(object sender, RoutedEventArgs e)
	{
		string code = new string(CodeBox.Text.Where(char.IsLetterOrDigit).ToArray());
		if (code.Length != 0)
		{
			RunAsync(() => AppServices.Session.SubmitCodeAsync(code));
		}
	}

	private void OnSubmitPassword(object sender, RoutedEventArgs e)
	{
		if (PasswordBox.Password.Length != 0)
		{
			RunAsync(() => AppServices.Session.SubmitPasswordAsync(PasswordBox.Password));
		}
	}

	private void OnResend(object sender, RoutedEventArgs e)
	{
		RunAsync(AppServices.Session.ResendCodeAsync);
	}

	private void OnUseQr(object sender, RoutedEventArgs e)
	{
		if (_qrRequested && AppServices.Session.State.Step == AuthStep.WaitQrConfirmation)
		{
			Apply(AppServices.Session.State);
			return;
		}
		_qrRequested = true;
		RunAsync(AppServices.Session.RequestQrAsync);
	}

	private void OnUsePhone(object sender, RoutedEventArgs e)
	{
		OnChangeNumber(sender, e);
	}

	private void OnChangeNumber(object sender, RoutedEventArgs e)
	{
		if (AppServices.Session.State.Step == AuthStep.WaitPhone)
		{
			Apply(AppServices.Session.State);
		}
		else
		{
			RunAsync(AppServices.Session.LogOutAsync);
		}
	}

	private void OnPhoneKeyDown(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			OnSubmitPhone(sender, e);
		}
	}

	private void OnCodeKeyDown(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			OnSubmitCode(sender, e);
		}
	}

	private void OnPasswordKeyDown(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			OnSubmitPassword(sender, e);
		}
	}

	
	
	}
