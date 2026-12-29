// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Globalization;

namespace WinMemoryCleaner
{
    /// <summary>Reads Windows personalization theme values and resolves the effective application and shell themes.</summary>
    internal static class WindowsThemeService
    {
        private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";
        private const string SystemUsesLightThemeValue = "SystemUsesLightTheme";

        /// <summary>Reads the Windows personalization values independently. Missing values fall back to dark theme.</summary>
        /// <param name="appsUseLightTheme">Whether Windows applications use the light theme.</param>
        /// <param name="systemUsesLightTheme">Whether the Windows shell uses the light theme.</param>
        internal static void GetPersonalizationValues(out bool appsUseLightTheme, out bool systemUsesLightTheme)
        {
            appsUseLightTheme = false;
            systemUsesLightTheme = false;

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath))
                {
                    if (key == null)
                    {
                        return;
                    }

                    appsUseLightTheme = ReadLightThemeValue(key, AppsUseLightThemeValue);
                    systemUsesLightTheme = ReadLightThemeValue(key, SystemUsesLightThemeValue);
                }
            }
            catch (Exception e)
            {
                Logger.Warning("Failed to read Windows personalization theme values: " + e.Message);
            }
        }

        /// <summary>Resolves the effective theme for application surfaces (window, header, WPF resources).</summary>
        /// <param name="preference">The user theme preference.</param>
        /// <param name="appsUseLightTheme">Whether Windows applications use the light theme.</param>
        /// <returns>The resolved dark or light theme.</returns>
        internal static Enums.Theme ResolveAppTheme(Enums.Theme preference, bool appsUseLightTheme)
        {
            if (preference == Enums.Theme.System)
            {
                return appsUseLightTheme ? Enums.Theme.Light : Enums.Theme.Dark;
            }

            return preference == Enums.Theme.Light ? Enums.Theme.Light : Enums.Theme.Dark;
        }

        /// <summary>Resolves the effective theme for shell surfaces (notification area and tray menu).</summary>
        /// <param name="preference">The user theme preference.</param>
        /// <param name="systemUsesLightTheme">Whether the Windows shell uses the light theme.</param>
        /// <returns>The resolved dark or light theme.</returns>
        internal static Enums.Theme ResolveShellTheme(Enums.Theme preference, bool systemUsesLightTheme)
        {
            if (preference == Enums.Theme.System)
            {
                return systemUsesLightTheme ? Enums.Theme.Light : Enums.Theme.Dark;
            }

            return preference == Enums.Theme.Light ? Enums.Theme.Light : Enums.Theme.Dark;
        }

        private static bool ReadLightThemeValue(RegistryKey key, string name)
        {
            try
            {
                var value = key.GetValue(name);
                return value != null && Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;
            }
            catch (Exception e)
            {
                Logger.Warning("Failed to read Windows theme value " + name + ": " + e.Message);
                return false;
            }
        }
    }
}
