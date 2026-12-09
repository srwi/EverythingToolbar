using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using Windows.Win32;

namespace EverythingToolbar.Platform.Search
{
    public sealed class WindowsSettingsCatalog : IWindowsSettingsCatalog
    {
        private sealed record Page(string Id, string Name, string Resource, string Keywords = "", int MinimumBuild = 0);

        private static readonly Page[] Pages =
        [
            new("about", "About this PC", "SettingsPageAbout", "system information pc specs"),
            new("activation", "Activation", "SettingsPageActivate", "product key license"),
            new("appsfeatures", "Installed apps", "SettingsPageInstalledApps", "apps and features uninstall programs"),
            new("apps-volume", "Volume mixer", "SystemSettings_Audio_Advanced_AppVolumeAndDevicePreferences", "app volume audio"),
            new("backup", "Backup", "SettingsPageAccountsSync"),
            new("bluetooth", "Bluetooth and devices", "SettingsPageDevices", "pair headphones controller"),
            new("camera", "Cameras", "SettingsPageDevicesCameras", "webcam", MinimumBuild: 22000),
            new("clipboard", "Clipboard", "SettingsPageClipboard", "clipboard history"),
            new("dateandtime", "Date and time", "SettingsPageTimeRegionDateTime", "clock time zone"),
            new("defaultapps", "Default apps", "SettingsPageAppsDefaults", "default browser file associations"),
            new("devices-touchpad", "Touchpad", "SettingsPageDevicesTouchpad", "trackpad gestures"),
            new("display", "Display", "SettingsPagePCSystemDisplay", "resolution brightness scaling refresh rate monitor"),
            new("display-advancedgraphics", "Graphics", "SettingsPageGpuPreferenceView", "gpu graphics performance"),
            new("easeofaccess-colorfilter", "Color filters", "SettingsPageEaseOfAccessColorFilter", "accessibility color blindness"),
            new("easeofaccess-display", "Text size", "SettingsPageEaseOfAccessTextSize", "accessibility font size"),
            new("easeofaccess-highcontrast", "Contrast themes", "SettingsPageEaseOfAccessHighContrast", "accessibility high contrast"),
            new("easeofaccess-keyboard", "Keyboard accessibility", "SettingsPageEaseOfAccessKeyboard", "sticky keys filter keys"),
            new("easeofaccess-magnifier", "Magnifier", "SettingsPageEaseOfAccessMagnifier", "accessibility zoom"),
            new("easeofaccess-mousepointer", "Mouse pointer", "SettingsPageEaseOfAccessMousePointer", "accessibility cursor size"),
            new("easeofaccess-narrator", "Narrator", "SettingsPageEaseOfAccessNarrator", "screen reader accessibility"),
            new("emailandaccounts", "Email and accounts", "SettingsPageAccountsEmailApp"),
            new("fonts", "Fonts", "SettingsPageFonts", "typefaces"),
            new("gaming-gamemode", "Game Mode", "SettingsPageGameMode", "gaming"),
            new("lockscreen", "Lock screen", "SettingsPageLockScreen", "personalization spotlight"),
            new("mousetouchpad", "Mouse", "SettingsPagePCSystemDeviceSettings", "pointer speed scroll"),
            new("network-advancedsettings", "Advanced network settings", "SettingsPageNetworkManageAdapterOptions", "network adapters", 22000),
            new("network-airplanemode", "Airplane mode", "SettingsPageNetworkAirplaneMode", "flight mode"),
            new("network-ethernet", "Ethernet", "SettingsPageNetworkEthernet", "wired network"),
            new("network-mobilehotspot", "Mobile hotspot", "SettingsPageNetworkMobileHotspot", "internet sharing"),
            new("network-proxy", "Proxy", "SettingsPageNetworkProxy", "internet connection"),
            new("network-status", "Network and internet", "SettingsPageGroupNetwork", "connection status"),
            new("network-vpn", "VPN", "SettingsPageNetworkVPN", "virtual private network"),
            new("network-wifi", "Wi-Fi", "SettingsPageNetworkWiFi", "wifi wireless network"),
            new("nightlight", "Night light", "SystemSettings_Display_BlueLightSettings", "blue light display"),
            new("notifications", "Notifications", "SettingsPageAppsNotifications", "do not disturb"),
            new("optionalfeatures", "Optional features", "SettingsPageOptionalFeatures", "windows features"),
            new("personalization-background", "Desktop background", "SettingsPageBackground", "wallpaper"),
            new("personalization-colors", "Colors", "SettingsPageColors", "dark mode light mode accent"),
            new("personalization-start", "Start menu", "SettingsPageStart", "start pins personalization"),
            new("powersleep", "Power and sleep", "SettingsPagePowerAndBattery", "battery energy screen timeout"),
            new("printers", "Printers and scanners", "SettingsPageDevicesPrinters", "print queue"),
            new("privacy-location", "Location privacy", "SettingsPagePrivacyLocation", "location permissions"),
            new("privacy-microphone", "Microphone privacy", "SettingsPagePrivacyMicrophone", "microphone permissions"),
            new("privacy-webcam", "Camera privacy", "SettingsPagePrivacyWebcam", "webcam permissions"),
            new("recovery", "Recovery", "SettingsPageRestoreRestore", "reset pc restart advanced startup"),
            new("regionlanguage", "Language and region", "SettingsPageTimeRegionLanguage", "display language keyboard"),
            new("remotedesktop", "Remote Desktop", "SettingsPageRemoteDesktop", "rdp"),
            new("signinoptions", "Sign-in options", "SettingsPageSignInOptions", "windows hello pin password fingerprint"),
            new("sound", "Sound", "SettingsPageAudio", "audio speakers microphone volume"),
            new("startupapps", "Startup apps", "SettingsPageStartup", "autorun boot programs"),
            new("storagesense", "Storage", "SettingsPageStorageSenseStorageOverview", "disk space cleanup storage sense"),
            new("taskbar", "Taskbar", "SettingsPageTaskbar", "taskbar icons alignment autohide"),
            new("themes", "Themes", "SettingsPageThemes", "personalization desktop icons"),
            new("troubleshoot", "Troubleshoot", "SettingsPageTroubleshoot", "troubleshooters"),
            new("typing", "Typing", "SettingsPageTimeRegionKeyboard", "keyboard text suggestions autocorrect"),
            new("windowsdefender", "Windows Security", "SettingsPageGroupSecurity", "defender antivirus firewall"),
            new("windowsupdate", "Windows Update", "SettingsPageRestoreMusUpdate", "check for updates"),
            new("windowsupdate-history", "Update history", "SystemSettings_MusUpdate_UpdateHistory", "windows installed updates"),
            new("yourinfo", "Your info", "SettingsPageAccountsPicture", "account profile picture")
        ];

        private readonly Lazy<Task<IReadOnlyList<WindowsSettingsPage>>> _pages = new(() =>
            Task.Run<IReadOnlyList<WindowsSettingsPage>>(() => Pages
                .Where(page => Environment.OSVersion.Version.Build >= page.MinimumBuild)
                .Select(CreatePage)
                .ToArray()));

        public Task<IReadOnlyList<WindowsSettingsPage>> GetPagesAsync() => _pages.Value;

        private static WindowsSettingsPage CreatePage(Page page)
        {
            var name = ReadResource(page.Resource, "Description") ?? page.Name;
            var keywords = ReadResource(page.Resource, "HighKeywords");
            return new WindowsSettingsPage(name, "ms-settings:" + page.Id, $"{page.Name} {page.Keywords} {keywords}");
        }

        private static unsafe string? ReadResource(string resource, string property)
        {
            var source = $"@{{windows?ms-resource://Windows.UI.SettingsAppThreshold/SearchResources/{resource}/{property}}}";
            const int bufferLength = 2048;
            var buffer = stackalloc char[bufferLength];
            fixed (char* sourcePointer = source)
            {
                if (PInvoke.SHLoadIndirectString(sourcePointer, buffer, bufferLength, null).Failed)
                    return null;
            }

            var value = new string(buffer).Trim();
            return value.Length > 0 && value[0] != '@' ? value : null;
        }
    }
}
