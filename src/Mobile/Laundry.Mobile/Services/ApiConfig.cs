using System.Reflection;

namespace Laundry.Mobile.Services;

/// <summary>
/// Backend address. Release builds get the deployed server baked in (ApiBaseUrl build property);
/// debug builds default to the Android emulator / iOS simulator. Can be changed on the login screen.
/// </summary>
public sealed class ApiConfig
{
    private const string Key = "api_base_url";

    /// <summary>The server address chosen at build time, e.g. https://cleanwash-api.onrender.com.</summary>
    public static string? BuiltInUrl { get; } = typeof(ApiConfig).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "ApiBaseUrl")?.Value is { Length: > 0 } url ? url.TrimEnd('/') : null;

    public static string DefaultUrl => BuiltInUrl ?? (DeviceInfo.Platform == DevicePlatform.Android
        ? "http://10.0.2.2:5285"
        : "http://localhost:5285");

#if DEBUG
    public static bool CanChangeServer => true;
#else
    /// <summary>Release builds with a built-in server address never let anyone redirect the app elsewhere.</summary>
    public static bool CanChangeServer => BuiltInUrl is null;
#endif

    public string BaseUrl
    {
        get => CanChangeServer ? Preferences.Default.Get(Key, DefaultUrl) : DefaultUrl;
        set => Preferences.Default.Set(Key, string.IsNullOrWhiteSpace(value) ? DefaultUrl : value.Trim().TrimEnd('/'));
    }
}
