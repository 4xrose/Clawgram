using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using WinRT;

namespace Clawgram;

public static class Program
{
	public static bool StartHidden { get; private set; }

	[STAThread]
	public static int Main(string[] args)
	{
		ComWrappersSupport.InitializeComWrappers();
		StartHidden = Startup.LaunchedAtStartup(args);
		AppInstance mainInstance = AppInstance.FindOrRegisterForKey("clawgram-main");
		if (!mainInstance.IsCurrent)
		{
			AppActivationArguments activation = AppInstance.GetCurrent().GetActivatedEventArgs();
			Task.Run(() => mainInstance.RedirectActivationToAsync(activation).AsTask()).Wait();
			return 0;
		}
		mainInstance.Activated += (object? _, AppActivationArguments _) =>
		{
			App.Current?.BringToFront();
		};
		Application.Start((ApplicationInitializationCallbackParams p) =>
		{
			SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
			new App();
		});
		return 0;
	}
}
