using Laundry.Mobile.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Laundry.Mobile;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());

		// App lock: remember when the app went to the background and ask for the PIN when it comes back.
		window.Stopped += (_, _) => AppLockService.OnBackgrounded();
		window.Resumed += async (_, _) =>
		{
			var session = IPlatformApplication.Current?.Services.GetService<SessionService>();
			if (session is not null) await AppLockService.OnResumedAsync(session);
		};
		return window;
	}
}
