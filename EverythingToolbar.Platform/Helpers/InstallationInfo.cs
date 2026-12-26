using System;
using System.IO;
using Microsoft.Win32;

namespace EverythingToolbar.Platform.Helpers
{
    public enum InstallScope
    {
        /// <summary>Not set up by the installer, e.g. a development build or an unpacked copy.</summary>
        None,
        CurrentUser,
        AllUsers,
    }

    public static class InstallationInfo
    {
        // AppId from Installer/SharedInstaller.iss
        private const string UninstallKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{b5f0ac2d-98da-4392-9d12-78444db9caa9}_is1";

        /// <summary>
        /// Finds out how the running copy was installed. A per-user and an all-users installation can exist side
        /// by side, so the location has to match as well.
        /// </summary>
        public static InstallScope GetScope()
        {
            if (IsInstalledIn(Registry.CurrentUser))
                return InstallScope.CurrentUser;

            return IsInstalledIn(Registry.LocalMachine) ? InstallScope.AllUsers : InstallScope.None;
        }

        private static bool IsInstalledIn(RegistryKey root)
        {
            using var key = root.OpenSubKey(UninstallKey);
            if (key?.GetValue("InstallLocation") is not string { Length: > 0 } installLocation)
                return false;

            var currentLocation = Path.GetDirectoryName(typeof(InstallationInfo).Assembly.Location);
            return string.Equals(
                Path.TrimEndingDirectorySeparator(installLocation),
                currentLocation,
                StringComparison.OrdinalIgnoreCase
            );
        }
    }
}
