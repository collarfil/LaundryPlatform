using Android.App;
using Android.Runtime;

namespace Laundry.Mobile;

#if DEBUG || ALLOW_CLEARTEXT
// Debug builds talk plain HTTP to the local API (http://10.0.2.2:5285). Builds for testers/users must use HTTPS.
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
