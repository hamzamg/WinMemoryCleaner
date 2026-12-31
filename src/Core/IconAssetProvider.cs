// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinMemoryCleaner
{
    /// <summary>Provides theme-aware icon assets loaded from embedded WPF resources.</summary>
    internal static class IconAssetProvider
    {
        private const string ResourceUriFormat = "pack://application:,,,/WinMemoryCleaner;component/Resources/Images/{0}";
        private const int WindowIconSize = 32;
        private const int HeaderIconSize = 16;

        private static readonly object _lockObject = new object();
        private static readonly Dictionary<string, ImageSource> _imageSources = new Dictionary<string, ImageSource>(StringComparer.Ordinal);
        private static readonly Dictionary<Enums.Theme, Icon> _trayIcons = new Dictionary<Enums.Theme, Icon>();

        /// <summary>Gets the window icon for the effective application theme.</summary>
        /// <param name="theme">The effective application theme.</param>
        /// <returns>The frozen window icon image source.</returns>
        internal static ImageSource GetWindowIcon(Enums.Theme theme)
        {
            return GetImageSource(theme, WindowIconSize);
        }

        /// <summary>Gets the header icon for the effective application theme.</summary>
        /// <param name="theme">The effective application theme.</param>
        /// <returns>The frozen header icon image source.</returns>
        internal static ImageSource GetHeaderIcon(Enums.Theme theme)
        {
            return GetImageSource(theme, HeaderIconSize);
        }

        /// <summary>Gets the notification area icon for the effective shell theme. Icons are owned by the provider.</summary>
        /// <param name="theme">The effective shell theme.</param>
        /// <returns>The shared notification area icon.</returns>
        internal static Icon GetTrayIcon(Enums.Theme theme)
        {
            lock (_lockObject)
            {
                Icon icon;

                if (_trayIcons.TryGetValue(theme, out icon))
                {
                    return icon;
                }

                try
                {
                    using (var stream = OpenResourceStream(GetIconFileName(theme)))
                    {
                        var size = System.Windows.Forms.SystemInformation.SmallIconSize;
                        icon = size.Width > 0 && size.Height > 0 ? new System.Drawing.Icon(stream, size) : new System.Drawing.Icon(stream);
                    }
                }
                catch (Exception e)
                {
                    Logger.Warning("Failed to load themed tray icon: " + e.Message);
                    icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                }

                _trayIcons[theme] = icon;
                return icon;
            }
        }

        /// <summary>Determines whether the specified icon is owned by the provider and must not be disposed by callers.</summary>
        /// <param name="icon">The icon to check.</param>
        /// <returns><c>true</c> if the icon is a shared cached tray icon; otherwise, <c>false</c>.</returns>
        internal static bool IsSharedIcon(Icon icon)
        {
            if (icon == null)
            {
                return false;
            }

            lock (_lockObject)
            {
                return _trayIcons.Values.Contains(icon);
            }
        }

        /// <summary>Releases cached GDI icons and clears cached image sources.</summary>
        internal static void Release()
        {
            lock (_lockObject)
            {
                foreach (var icon in _trayIcons.Values)
                {
                    try
                    {
                        icon.Dispose();
                    }
                    catch (Exception e)
                    {
                        Logger.Warning("Failed to dispose cached tray icon: " + e.Message);
                    }
                }

                _trayIcons.Clear();
                _imageSources.Clear();
            }
        }

        private static ImageSource GetImageSource(Enums.Theme theme, int size)
        {
            var key = string.Format(CultureInfo.InvariantCulture, "{0}:{1}", theme, size);

            lock (_lockObject)
            {
                ImageSource source;

                if (_imageSources.TryGetValue(key, out source))
                {
                    return source;
                }

                using (var stream = OpenResourceStream(GetIconFileName(theme)))
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.DecodePixelHeight = size;
                    image.DecodePixelWidth = size;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    source = image;
                }

                _imageSources[key] = source;
                return source;
            }
        }

        private static Stream OpenResourceStream(string fileName)
        {
            var uri = new Uri(string.Format(CultureInfo.InvariantCulture, ResourceUriFormat, fileName), UriKind.Absolute);
            var resource = System.Windows.Application.GetResourceStream(uri);

            if (resource == null || resource.Stream == null)
            {
                throw new InvalidOperationException("Icon resource not found: " + fileName);
            }

            return resource.Stream;
        }

        private static string GetIconFileName(Enums.Theme theme)
        {
            switch (theme)
            {
                case Enums.Theme.Light:
                    return "win-memory-cleaner-light.ico";

                case Enums.Theme.Dark:
                    return "win-memory-cleaner-dark.ico";

                default:
                    return "win-memory-cleaner.ico";
            }
        }
    }
}
