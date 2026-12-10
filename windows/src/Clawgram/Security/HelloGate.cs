using System;
using System.Threading.Tasks;
using WinRT.Interop;
using Windows.Security.Credentials.UI;

namespace Clawgram.Security;

public static class HelloGate
{
	public static async Task<UserConsentVerifierAvailability> CheckAvailabilityAsync()
	{
		try
		{
			return await UserConsentVerifier.CheckAvailabilityAsync();
		}
		catch (Exception)
		{
			return UserConsentVerifierAvailability.DeviceNotPresent;
		}
	}

	public static string Explain(UserConsentVerifierAvailability availability)
	{
		return availability switch
		{
			UserConsentVerifierAvailability.Available => "Windows Hello is ready.", 
			UserConsentVerifierAvailability.NotConfiguredForUser => "Windows Hello isn't set up for your account. Add a PIN, fingerprint or face in Windows Settings › Accounts › Sign-in options, then try again.", 
			UserConsentVerifierAvailability.DisabledByPolicy => "Windows Hello is turned off by your organisation's policy on this PC.", 
			UserConsentVerifierAvailability.DeviceBusy => "Windows Hello is busy right now. Try again in a moment.", 
			_ => "Windows Hello isn't available on this PC. Set up a PIN, fingerprint or face in Windows Settings › Accounts › Sign-in options.", 
		};
	}

	public static async Task<bool> VerifyAsync(string message)
	{
		return (await VerifyWithResultAsync(message)).Item1;
	}

	public static async Task<(bool Verified, UserConsentVerificationResult? Result)> VerifyWithResultAsync(string message)
	{
		if (await CheckAvailabilityAsync() != UserConsentVerifierAvailability.Available)
		{
			return (Verified: false, Result: null);
		}
		try
		{
			MainWindow mainWindow = App.Current?.Window;
			UserConsentVerificationResult userConsentVerificationResult = (((object)mainWindow == null) ? (await UserConsentVerifier.RequestVerificationAsync(message)) : (await UserConsentVerifierInterop.RequestVerificationForWindowAsync(WindowNative.GetWindowHandle(mainWindow), message)));
			return (Verified: userConsentVerificationResult == UserConsentVerificationResult.Verified, Result: userConsentVerificationResult);
		}
		catch (Exception e)
		{
			CrashLog.Write("hello", e);
			return (Verified: false, Result: null);
		}
	}
}
