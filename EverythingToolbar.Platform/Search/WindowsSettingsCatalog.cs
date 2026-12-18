using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using Windows.Win32;

namespace EverythingToolbar.Platform.Search
{
    public sealed class WindowsSettingsCatalog : ISettingsPages
    {
        private sealed record Page(
            string Id,
            string FallbackName,
            string Resource,
            string Icon,
            string Keywords = "",
            int MinimumBuild = 0
        );

        private static readonly Page[] Pages =
        [
            new("about", "About this PC", "SettingsPageAbout", "\uE946", "system information pc specs"),
            new("activation", "Activation", "SettingsPageActivate", "\uE8D7", "product key license"),
            new(
                "appsfeatures",
                "Installed apps",
                "SettingsPageInstalledApps",
                "\uE71D",
                "apps and features uninstall programs"
            ),
            new(
                "apps-volume",
                "Volume mixer",
                "SystemSettings_Audio_Advanced_AppVolumeAndDevicePreferences",
                "\uE9E9",
                "app volume audio"
            ),
            new("backup", "Backup", "SettingsPageAccountsSync", "\uE753"),
            new("bluetooth", "Bluetooth and devices", "SettingsPageDevices", "\uE702", "pair headphones controller"),
            new("camera", "Cameras", "SettingsPageDevicesCameras", "\uE722", "webcam", MinimumBuild: 22000),
            new("clipboard", "Clipboard", "SettingsPageClipboard", "\uE77F", "clipboard history"),
            new("dateandtime", "Date and time", "SettingsPageTimeRegionDateTime", "\uE823", "clock time zone"),
            new(
                "defaultapps",
                "Default apps",
                "SettingsPageAppsDefaults",
                "\uE71D",
                "default browser file associations"
            ),
            new("devices-touchpad", "Touchpad", "SettingsPageDevicesTouchpad", "\uEFA5", "trackpad gestures"),
            new(
                "display",
                "Display",
                "SettingsPagePCSystemDisplay",
                "\uE7F4",
                "resolution brightness scaling refresh rate monitor"
            ),
            new(
                "display-advancedgraphics",
                "Graphics",
                "SettingsPageGpuPreferenceView",
                "\uE950",
                "gpu graphics performance"
            ),
            new(
                "easeofaccess-audio",
                "Audio accessibility",
                "SettingsPageEaseOfAccessAudio",
                "\uE767",
                "mono audio flash notifications"
            ),
            new(
                "easeofaccess-closedcaptioning",
                "Captions",
                "SettingsPageEaseOfAccessClosedCaptioning",
                "\uE7F0",
                "subtitles closed captions"
            ),
            new(
                "easeofaccess-colorfilter",
                "Color filters",
                "SettingsPageEaseOfAccessColorFilter",
                "\uE790",
                "accessibility color blindness"
            ),
            new(
                "easeofaccess-display",
                "Text size",
                "SettingsPageEaseOfAccessTextSize",
                "\uE8D2",
                "accessibility font size"
            ),
            new(
                "easeofaccess-highcontrast",
                "Contrast themes",
                "SettingsPageEaseOfAccessHighContrast",
                "\uE793",
                "accessibility high contrast"
            ),
            new(
                "easeofaccess-keyboard",
                "Keyboard accessibility",
                "SettingsPageEaseOfAccessKeyboard",
                "\uE765",
                "sticky keys filter keys"
            ),
            new(
                "easeofaccess-magnifier",
                "Magnifier",
                "SettingsPageEaseOfAccessMagnifier",
                "\uE8A3",
                "accessibility zoom"
            ),
            new(
                "easeofaccess-mouse",
                "Mouse accessibility",
                "SettingsPageEaseOfAccessMouse",
                "\uE962",
                "mouse keys accessibility"
            ),
            new(
                "easeofaccess-mousepointer",
                "Mouse pointer",
                "SettingsPageEaseOfAccessMousePointer",
                "\uE7C9",
                "accessibility cursor size"
            ),
            new(
                "easeofaccess-narrator",
                "Narrator",
                "SettingsPageEaseOfAccessNarrator",
                "\uE776",
                "screen reader accessibility"
            ),
            new("emailandaccounts", "Email and accounts", "SettingsPageAccountsEmailApp", "\uE715"),
            new("fonts", "Fonts", "SettingsPageFonts", "\uE8D2", "typefaces"),
            new("gaming-gamemode", "Game Mode", "SettingsPageGameMode", "\uE7FC", "gaming"),
            new("lockscreen", "Lock screen", "SettingsPageLockScreen", "\uEE3F", "personalization spotlight"),
            new("mousetouchpad", "Mouse", "SettingsPagePCSystemDeviceSettings", "\uE962", "pointer speed scroll"),
            new(
                "multitasking",
                "Multitasking",
                "SettingsPageMultitasking",
                "\uE7C4",
                "snap windows virtual desktops alt tab"
            ),
            new(
                "network-advancedsettings",
                "Advanced network settings",
                "SettingsPageNetworkManageAdapterOptions",
                "\uE968",
                "network adapters",
                MinimumBuild: 22000
            ),
            new("network-airplanemode", "Airplane mode", "SettingsPageNetworkAirplaneMode", "\uE709", "flight mode"),
            new("network-dialup", "Dial-up", "SettingsPageNetworkDialUp", "\uE717", "modem network"),
            new("network-ethernet", "Ethernet", "SettingsPageNetworkEthernet", "\uE839", "wired network"),
            new(
                "network-mobilehotspot",
                "Mobile hotspot",
                "SettingsPageNetworkMobileHotspot",
                "\uE704",
                "internet sharing"
            ),
            new("network-proxy", "Proxy", "SettingsPageNetworkProxy", "\uE774", "internet connection"),
            new("network-status", "Network and internet", "SettingsPageGroupNetwork", "\uE774", "connection status"),
            new("network-vpn", "VPN", "SettingsPageNetworkVPN", "\uE705", "virtual private network"),
            new("network-wifi", "Wi-Fi", "SettingsPageNetworkWiFi", "\uE701", "wifi wireless network"),
            new(
                "nightlight",
                "Night light",
                "SystemSettings_Display_BlueLightSettings",
                "\uE708",
                "blue light display"
            ),
            new("notifications", "Notifications", "SettingsPageAppsNotifications", "\uEA8F", "do not disturb"),
            new("optionalfeatures", "Optional features", "SettingsPageOptionalFeatures", "\uEA86", "windows features"),
            new("pen", "Pen and Windows Ink", "SettingsPageDevicesPen", "\uE70F", "stylus handwriting ink"),
            new("personalization-background", "Desktop background", "SettingsPageBackground", "\uEB9F", "wallpaper"),
            new("personalization-colors", "Colors", "SettingsPageColors", "\uE790", "dark mode light mode accent"),
            new("personalization-start", "Start menu", "SettingsPageStart", "\uE8A9", "start pins personalization"),
            new(
                "powersleep",
                "Power and sleep",
                "SettingsPagePowerAndBattery",
                "\uE7E8",
                "battery energy screen timeout"
            ),
            new("printers", "Printers and scanners", "SettingsPageDevicesPrinters", "\uE749", "print queue"),
            new("privacy", "Privacy and security", "SettingsPageGroupPrivacy", "\uE72E", "permissions privacy"),
            new(
                "privacy-location",
                "Location privacy",
                "SettingsPagePrivacyLocation",
                "\uE81D",
                "location permissions"
            ),
            new(
                "privacy-microphone",
                "Microphone privacy",
                "SettingsPagePrivacyMicrophone",
                "\uE720",
                "microphone permissions"
            ),
            new(
                "privacy-notifications",
                "Notifications privacy",
                "SettingsPagePrivacyNotifications",
                "\uEA8F",
                "notification permissions"
            ),
            new("privacy-webcam", "Camera privacy", "SettingsPagePrivacyWebcam", "\uE722", "webcam permissions"),
            new("recovery", "Recovery", "SettingsPageRestoreRestore", "\uE777", "reset pc restart advanced startup"),
            new(
                "regionlanguage",
                "Language and region",
                "SettingsPageTimeRegionLanguage",
                "\uF2B7",
                "display language keyboard"
            ),
            new("remotedesktop", "Remote Desktop", "SettingsPageRemoteDesktop", "\uE8AF", "rdp"),
            new(
                "signinoptions",
                "Sign-in options",
                "SettingsPageSignInOptions",
                "\uE928",
                "windows hello pin password fingerprint"
            ),
            new("sound", "Sound", "SettingsPageAudio", "\uE767", "audio speakers microphone volume"),
            new("speech", "Speech", "SettingsPageSpeech", "\uEFA9", "voice recognition text to speech"),
            new("startupapps", "Startup apps", "SettingsPageStartup", "\uE7B5", "autorun boot programs"),
            new(
                "storagesense",
                "Storage",
                "SettingsPageStorageSenseStorageOverview",
                "\uEDA2",
                "disk space cleanup storage sense"
            ),
            new("taskbar", "Taskbar", "SettingsPageTaskbar", "\uE75B", "taskbar icons alignment autohide"),
            new("themes", "Themes", "SettingsPageThemes", "\uE771", "personalization desktop icons"),
            new("troubleshoot", "Troubleshoot", "SettingsPageTroubleshoot", "\uE90F", "troubleshooters"),
            new(
                "typing",
                "Typing",
                "SettingsPageTimeRegionKeyboard",
                "\uE765",
                "keyboard text suggestions autocorrect"
            ),
            new(
                "windowsdefender",
                "Windows Security",
                "SettingsPageGroupSecurity",
                "\uEA18",
                "defender antivirus firewall"
            ),
            new("windowsupdate", "Windows Update", "SettingsPageRestoreMusUpdate", "\uE895", "check for updates"),
            new(
                "windowsupdate-history",
                "Update history",
                "SystemSettings_MusUpdate_UpdateHistory",
                "\uE81C",
                "windows installed updates"
            ),
            new("yourinfo", "Your info", "SettingsPageAccountsPicture", "\uE77B", "account profile picture"),
        ];

        private readonly Lazy<Task<IReadOnlyList<SettingsEntry>>> _pages = new(() =>
            Task.Run<IReadOnlyList<SettingsEntry>>(() =>
                Pages
                    .Where(page => Environment.OSVersion.Version.Build >= page.MinimumBuild)
                    .Select(CreatePage)
                    .ToArray()
            )
        );

        public Task<IReadOnlyList<SettingsEntry>> GetPagesAsync() => _pages.Value;

        private static SettingsEntry CreatePage(Page page)
        {
            string name = ReadResource(page.Resource, "Description") ?? page.FallbackName;
            string? osKeywords = ReadResource(page.Resource, "HighKeywords");
            string keywords = string.IsNullOrEmpty(osKeywords)
                ? $"{page.FallbackName} {page.Keywords}"
                : $"{page.FallbackName} {page.Keywords} {osKeywords}";
            return new SettingsEntry(name, "ms-settings:" + page.Id, keywords.Trim(), page.Icon);
        }

        private static unsafe string? ReadResource(string resource, string property)
        {
            string source =
                $"@{{windows?ms-resource://Windows.UI.SettingsAppThreshold/SearchResources/{resource}/{property}}}";
            const int bufferLength = 2048;
            char* buffer = stackalloc char[bufferLength];
            fixed (char* sourcePointer = source)
            {
                if (PInvoke.SHLoadIndirectString(sourcePointer, buffer, bufferLength, null).Failed)
                    return null;
            }

            string value = new string(buffer).Trim();
            return value.Length > 0 && value[0] != '@' ? value : null;
        }
    }
}
