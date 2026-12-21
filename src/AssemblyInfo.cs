using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyProduct("Xbox Bluetooth Reconnect")]
[assembly: AssemblyTitle("Xbox Bluetooth Reconnect")]
[assembly: AssemblyDescription("Bluetooth status and live gamepad input for Windows")]
[assembly: AssemblyVersion(Release.Version + ".0")]
[assembly: AssemblyFileVersion(Release.Version + ".0")]
[assembly: AssemblyInformationalVersion(Release.Version)]
[assembly: ComVisible(false)]

internal static class Release
{
    public const string Version = "1.2.0";
}
