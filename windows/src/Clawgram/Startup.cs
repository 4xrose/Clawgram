using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel;

namespace Clawgram;

internal static class Startup
{
	private const string TaskId = "ClawgramStartup";

	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	public static bool IsPackaged
	{
		get
		{
			try
			{
				_ = Package.Current.Id;
				return true;
			}
			catch
			{
				return false;
			}
		}
	}

	public static async Task<bool> SetAsync(bool enabled)
	{
		if (IsPackaged)
		{
			try
			{
				StartupTask startupTask = await StartupTask.GetAsync("ClawgramStartup");
				if (!enabled)
				{
					startupTask.Disable();
					return true;
				}
				StartupTaskState startupTaskState = await startupTask.RequestEnableAsync();
				return (startupTaskState == StartupTaskState.Enabled || startupTaskState == StartupTaskState.EnabledByPolicy) ? true : false;
			}
			catch (Exception)
			{
				return false;
			}
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			if (enabled)
			{
				registryKey.SetValue("Clawgram", "\"" + Environment.ProcessPath + "\" --background");
			}
			else
			{
				registryKey.DeleteValue("Clawgram", throwOnMissingValue: false);
			}
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool LaunchedAtStartup(string[] args)
	{
		if (args.Any((string a) => a.Equals("--background", StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		try
		{
			return Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs().Kind == ExtendedActivationKind.StartupTask;
		}
		catch
		{
			return false;
		}
	}
}
