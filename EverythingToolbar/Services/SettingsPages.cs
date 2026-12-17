using System.Collections.Generic;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Properties;

namespace EverythingToolbar.Services
{
    internal sealed class SettingsPages : ISettingsPages
    {
        public string ApplicationLabel => Resources.StartMenuApplication;
        public string SettingLabel => Resources.StartMenuSetting;
        public IEnumerable<SettingsEntry> Pages
        {
            get
            {
                yield return new(Resources.StartMenuDisplay, "ms-settings:display", Resources.StartMenuDisplayKeywords);
                yield return new(Resources.StartMenuSound, "ms-settings:sound", Resources.StartMenuSoundKeywords);
                yield return new(
                    Resources.StartMenuBluetooth,
                    "ms-settings:bluetooth",
                    Resources.StartMenuBluetoothKeywords
                );
                yield return new(
                    Resources.StartMenuDefaultApps,
                    "ms-settings:defaultapps",
                    Resources.StartMenuDefaultAppsKeywords
                );
                yield return new(
                    Resources.StartMenuWindowsUpdate,
                    "ms-settings:windowsupdate",
                    Resources.StartMenuWindowsUpdateKeywords
                );
            }
        }
    }
}
