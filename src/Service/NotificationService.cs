// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Threading;
using Cursors = System.Windows.Input.Cursors;
using WpfApplication = System.Windows.Application;

namespace WinMemoryCleaner
{
    public class NotificationService : INotificationService
    {
        private int _currentRotationAngle;
        private Icon _currentIcon;
        private bool _disposed;
        private Memory _lastMemory;
        private bool _lastIsOptimizing;
        private readonly NotifyIcon _notifyIcon;
        private readonly object _disposeLock = new object();
        private DispatcherTimer _rotationTimer;

        public NotificationService(NotifyIcon notifyIcon)
        {
            _currentRotationAngle = 0;
            _notifyIcon = notifyIcon;

            Themer.EffectiveThemeChanged -= OnEffectiveThemeChanged;
            Themer.EffectiveThemeChanged += OnEffectiveThemeChanged;

            Initialize();
        }

        public void Initialize()
        {
            if (_notifyIcon == null)
            {
                return;
            }

            // Notification Areas (Menu)
            _notifyIcon.ContextMenuStrip = new TrayIconContextMenuControl();

            // Optimize
            _notifyIcon.ContextMenuStrip.Items.Add(Localizer.String.Optimize, null, (sender, args) =>
            {
                var mainViewModel = DependencyInjection.Resolve<MainViewModel>();

                if (mainViewModel.OptimizeCommand.CanExecute(null))
                {
                    mainViewModel.OptimizeCommand.Execute(null);
                }
            });

            _notifyIcon.ContextMenuStrip.Items.Add(new ToolStripSeparator());

            // Exit
            _notifyIcon.ContextMenuStrip.Items.Add(Localizer.String.Exit, null, (sender, args) => App.Shutdown());

            Update(new Memory());

            _notifyIcon.Visible = true;
        }

        /// <summary>Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases unmanaged and - optionally - managed resources.</summary>
        /// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                lock (_disposeLock)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _disposed = true;
                }

                Themer.EffectiveThemeChanged -= OnEffectiveThemeChanged;

                try
                {
                    if (_rotationTimer != null)
                    {
                        _rotationTimer.Stop();
                        _rotationTimer.Tick -= OnRotationTimerTick;
                        _rotationTimer = null;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }

                try
                {
                    if (_notifyIcon != null)
                    {
                        _notifyIcon.Visible = false;
                        _notifyIcon.Icon = null;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }

                try
                {
                    if (_currentIcon != null && !IconAssetProvider.IsSharedIcon(_currentIcon))
                    {
                        _currentIcon.Dispose();
                        _currentIcon = null;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }

                try
                {
                    if (_notifyIcon != null)
                    {
                        _notifyIcon.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }
            }
        }

        /// <summary>Cleans up the rotation timer resources and resets the rotation angle</summary>
        private void CleanupRotationTimer()
        {
            try
            {
                _currentRotationAngle = 0;

                if (_rotationTimer != null)
                {
                    _rotationTimer.Stop();
                    _rotationTimer.Tick -= OnRotationTimerTick;
                    _rotationTimer = null;
                }
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        /// <summary>Gets the background brush color based on memory usage and optimization state</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>A solid brush with the appropriate background color</returns>
        private Brush GetBackgroundBrush(Memory memory, bool isOptimizing)
        {
            try
            {
                if (Settings.TrayIconUseTransparentBackground)
                {
                    return new SolidBrush(Color.Transparent);
                }

                if (isOptimizing)
                {
                    var solidBrush = Settings.TrayIconOptimizingColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                if (memory.Physical.Used.Percentage >= Settings.TrayIconDangerLevel)
                {
                    var solidBrush = Settings.TrayIconDangerColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                if (memory.Physical.Used.Percentage >= Settings.TrayIconWarningLevel)
                {
                    var solidBrush = Settings.TrayIconWarningColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                var backgroundBrush = Settings.TrayIconBackgroundColor as SolidBrush;
                return new SolidBrush(backgroundBrush.Color);
            }
            catch (Exception)
            {
                return new SolidBrush(Color.Black);
            }
        }

        /// <summary>Gets the shared tray icon for the current effective shell theme.</summary>
        /// <returns>The shared notification area icon.</returns>
        private static Icon GetBaseTrayIcon()
        {
            return IconAssetProvider.GetTrayIcon(Themer.EffectiveShellTheme);
        }

        /// <summary>Gets the appropriate tray icon based on settings and current state</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>The tray icon to display</returns>
        private Icon GetIcon(Memory memory, bool isOptimizing)
        {
            try
            {
                return Settings.TrayIconShowMemoryUsage ? GetMemoryUsageIcon(memory, isOptimizing) : GetImageIcon(isOptimizing);
            }
            catch
            {
                return GetBaseTrayIcon();
            }
        }

        /// <summary>Gets the static application icon with optional rotation animation during optimization</summary>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>The application icon, optionally rotated</returns>
        private Icon GetImageIcon(bool isOptimizing)
        {
            try
            {
                var baseIcon = GetBaseTrayIcon();

                if (isOptimizing)
                {
                    StartRotationAnimation();

                    if (_currentRotationAngle > 0)
                    {
                        return GetRotatedIcon(baseIcon, _currentRotationAngle);
                    }
                }
                else
                {
                    StopRotationAnimation();
                }

                return baseIcon;
            }
            catch
            {
                return GetBaseTrayIcon();
            }
        }

        /// <summary>Gets a custom icon displaying the current memory usage percentage</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>An icon with rendered memory percentage text</returns>
        private Icon GetMemoryUsageIcon(Memory memory, bool isOptimizing)
        {
            try
            {
                var iconSize = SystemInformation.SmallIconSize;
                var width = iconSize.Width > 0 ? iconSize.Width : 16;
                var height = iconSize.Height > 0 ? iconSize.Height : 16;
                var fontSize = (float)Settings.ClampTrayIconFontSize(Settings.TrayIconFontSize);

                fontSize = Math.Max(6F, (fontSize / 16F) * Math.Min(width, height));

                using (var image = new Bitmap(width, height))
                using (var graphics = Graphics.FromImage(image))
                using (var font = new Font("Consolas", fontSize, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var format = new StringFormat())
                using (var backgroundBrush = GetBackgroundBrush(memory, isOptimizing))
                using (var textBrush = GetTextBrush(memory, isOptimizing))
                {
                    // Configure format
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;

                    // Configure graphics quality
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

                    // Draw background
                    if (!Settings.TrayIconUseTransparentBackground)
                    {
                        using (var path = new GraphicsPath())
                        {
                            var radius = Math.Max(4, Math.Min(width, height) * 5 / 8);
                            var diameter = Math.Max(4, radius);
                            var right = width - diameter;
                            var bottom = height - diameter;

                            path.AddArc(0, 0, diameter, diameter, 180, 90);
                            path.AddArc(right, 0, diameter, diameter, 270, 90);
                            path.AddArc(right, bottom, diameter, diameter, 0, 90);
                            path.AddArc(0, bottom, diameter, diameter, 90, 90);
                            path.CloseFigure();

                            graphics.FillPath(backgroundBrush, path);
                        }
                    }

                    // Draw text
                    graphics.DrawString(string.Format(CultureInfo.InvariantCulture, "{0:00}", memory.Physical.Used.Percentage == 100 ? 99 : memory.Physical.Used.Percentage), font, textBrush, width / 2F, (height / 2F) + 1F, format);

                    var handle = image.GetHicon();

                    using (var icon = Icon.FromHandle(handle))
                    {
                        var clonedIcon = (Icon)icon.Clone();

                        NativeMethods.DestroyIcon(handle);

                        return clonedIcon;
                    }
                }
            }
            catch
            {
                return GetBaseTrayIcon();
            }
        }

        private Icon GetRotatedIcon(Icon icon, float angle)
        {
            if (icon == null || angle == 0)
            {
                return icon;
            }

            try
            {
                using (var image = icon.ToBitmap())
                using (var rotatedImage = new Bitmap(image.Width, image.Height))
                using (var graphics = Graphics.FromImage(rotatedImage))
                {
                    // Configure graphics quality
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.SmoothingMode = SmoothingMode.HighQuality;

                    // Rotate around center point
                    var centerX = image.Width / 2f;
                    var centerY = image.Height / 2f;

                    graphics.TranslateTransform(centerX, centerY);
                    graphics.RotateTransform(angle);
                    graphics.TranslateTransform(-centerX, -centerY);

                    graphics.DrawImage(image, new Point(0, 0));

                    var handle = rotatedImage.GetHicon();

                    using (var tempIcon = Icon.FromHandle(handle))
                    {
                        var clonedIcon = (Icon)tempIcon.Clone();

                        NativeMethods.DestroyIcon(handle);

                        return clonedIcon;
                    }
                }
            }
            catch
            {
                return icon;
            }
        }

        internal static string BuildTrayText(string optimizingText, string physicalMemoryLabel, byte physicalUsedPercentage, string virtualMemoryLabel, byte virtualUsedPercentage, bool showVirtualMemory, bool isOptimizing, CultureInfo culture)
        {
            string text;

            if (isOptimizing)
            {
                text = (optimizingText ?? string.Empty).ToUpper(culture ?? CultureInfo.InvariantCulture);
            }
            else
            {
                text = showVirtualMemory
                    ? string.Format(culture ?? CultureInfo.InvariantCulture, "{0}: {1}%{2}{3}: {4}%", physicalMemoryLabel, physicalUsedPercentage, Environment.NewLine, virtualMemoryLabel, virtualUsedPercentage)
                    : string.Format(culture ?? CultureInfo.InvariantCulture, "{0}: {1}%", physicalMemoryLabel, physicalUsedPercentage);
            }

            if (text.Length > 63)
            {
                text = text.Substring(0, 63);
            }

            return text;
        }

        /// <summary>Gets the tray icon tooltip text based on memory usage and optimization state</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>The formatted tooltip text</returns>
        private string GetText(Memory memory, bool isOptimizing)
        {
            try
            {
                return BuildTrayText(Localizer.String.Optimizing, Localizer.String.PhysicalMemory, (byte)memory.Physical.Used.Percentage, Localizer.String.VirtualMemory, (byte)memory.Virtual.Used.Percentage, Settings.ShowVirtualMemory, isOptimizing, Localizer.Culture);
            }
            catch
            {
                return Constants.App.Title;
            }
        }

        /// <summary>Gets the text brush color based on memory usage and optimization state</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <returns>A solid brush with the appropriate text color</returns>
        private Brush GetTextBrush(Memory memory, bool isOptimizing)
        {
            try
            {
                if (!Settings.TrayIconUseTransparentBackground)
                {
                    var solidBrush = Settings.TrayIconTextColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                if (isOptimizing)
                {
                    var solidBrush = Settings.TrayIconOptimizingColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                if (memory.Physical.Used.Percentage >= Settings.TrayIconDangerLevel)
                {
                    var solidBrush = Settings.TrayIconDangerColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                if (memory.Physical.Used.Percentage >= Settings.TrayIconWarningLevel)
                {
                    var solidBrush = Settings.TrayIconWarningColor as SolidBrush;
                    return new SolidBrush(solidBrush.Color);
                }

                var textBrush = Settings.TrayIconTextColor as SolidBrush;
                return new SolidBrush(textBrush.Color);
            }
            catch (Exception)
            {
                return new SolidBrush(Color.White);
            }
        }

        private static void InvokeOnUIThread(Action action)
        {
            if (action == null)
            {
                return;
            }

            var app = WpfApplication.Current;
            var dispatcher = app != null ? app.Dispatcher : null;

            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return;
            }

            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            {
                return;
            }

            dispatcher.BeginInvoke(action);
        }

        /// <summary>Shows or hides the loading cursor and enables/disables the context menu</summary>
        /// <param name="running">if set to <c>true</c> shows loading cursor and disables menu</param>
        public void Loading(bool running)
        {
            if (WpfApplication.Current == null || WpfApplication.Current.Dispatcher == null)
            {
                return;
            }

            InvokeOnUIThread(() =>
            {
                try
                {
                    Mouse.OverrideCursor = running ? Cursors.Wait : null;
                }
                catch
                {
                }

                if (_notifyIcon != null && _notifyIcon.ContextMenuStrip != null)
                {
                    _notifyIcon.ContextMenuStrip.Enabled = !running;
                }
            });
        }

        /// <summary>Displays a balloon tip notification from the system tray</summary>
        /// <param name="message">The notification message text</param>
        /// <param name="title">The notification title</param>
        /// <param name="timeout">The time period in seconds to display the notification</param>
        /// <param name="icon">The notification icon type</param>
        public void Notify(string message, string title = null, int timeout = 5, Enums.Icon.Notification icon = Enums.Icon.Notification.None)
        {
            if (_notifyIcon == null)
            {
                return;
            }

            InvokeOnUIThread(() =>
            {
                lock (_disposeLock)
                {
                    if (_disposed || _notifyIcon == null)
                    {
                        return;
                    }

                    try
                    {
                        if (!_notifyIcon.Visible)
                        {
                            _notifyIcon.Visible = true;
                        }

                        _notifyIcon.ShowBalloonTip(timeout * 1000, title, message, (ToolTipIcon)icon);
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug(ex);
                    }
                }
            });
        }

        /// <summary>Handles the rotation timer tick event to animate the icon rotation</summary>
        /// <param name="sender">The event sender</param>
        /// <param name="e">The event arguments</param>
        private void OnRotationTimerTick(object sender, EventArgs e)
        {
            lock (_disposeLock)
            {
                if (_disposed)
                {
                    return;
                }

                try
                {
                    _currentRotationAngle = (_currentRotationAngle + 90) % 360;

                    var newIcon = GetRotatedIcon(GetBaseTrayIcon(), _currentRotationAngle);
                    var oldIcon = _currentIcon;

                    _notifyIcon.Icon = newIcon;
                    _currentIcon = newIcon;

                    if (oldIcon != null && !IconAssetProvider.IsSharedIcon(oldIcon) && oldIcon != newIcon)
                    {
                        try
                        {
                            oldIcon.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    // Already disposed, ignore
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }
            }
        }

        /// <summary>Starts the icon rotation animation for the optimization state</summary>
        private void StartRotationAnimation()
        {
            if (WpfApplication.Current == null || WpfApplication.Current.Dispatcher == null)
            {
                return;
            }

            try
            {
                InvokeOnUIThread(() =>
                {
                    lock (_disposeLock)
                    {
                        if (_disposed || _rotationTimer != null)
                        {
                            return;
                        }

                        try
                        {
                            _currentRotationAngle = 0;

                            _rotationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                            _rotationTimer.Tick += OnRotationTimerTick;
                            _rotationTimer.Start();
                        }
                        catch (Exception ex)
                        {
                            Logger.Debug(ex);
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        private void StopRotationAnimation()
        {
            try
            {
                if (WpfApplication.Current == null || WpfApplication.Current.Dispatcher == null)
                {
                    CleanupRotationTimer();
                    return;
                }

                InvokeOnUIThread(() =>
                {
                    lock (_disposeLock)
                    {
                        CleanupRotationTimer();
                    }
                });
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        /// <summary>Updates the tray icon and tooltip text based on current memory usage and optimization state</summary>
        /// <param name="memory">The memory information</param>
        /// <param name="isOptimizing">if set to <c>true</c> the system is optimizing</param>
        /// <exception cref="ArgumentNullException">memory</exception>
        public void Update(Memory memory, bool isOptimizing = false)
        {
            if (memory == null)
            {
                throw new ArgumentNullException("memory");
            }

            lock (_disposeLock)
            {
                if (_disposed || _notifyIcon == null)
                {
                    return;
                }

                _lastMemory = memory;
                _lastIsOptimizing = isOptimizing;
            }

            var text = GetText(memory, isOptimizing);
            var newIcon = GetIcon(memory, isOptimizing);

            InvokeOnUIThread(() =>
            {
                Icon iconToDispose = null;

                lock (_disposeLock)
                {
                    if (_disposed || _notifyIcon == null)
                    {
                        if (newIcon != null && !IconAssetProvider.IsSharedIcon(newIcon))
                        {
                            iconToDispose = newIcon;
                        }
                    }
                    else
                    {
                        try
                        {
                            _notifyIcon.Text = text;

                            var oldIcon = _currentIcon;

                            _notifyIcon.Icon = newIcon;
                            _currentIcon = newIcon;

                            if (!_notifyIcon.Visible)
                            {
                                _notifyIcon.Visible = true;
                            }

                            if (oldIcon != null && !IconAssetProvider.IsSharedIcon(oldIcon) && oldIcon != newIcon)
                            {
                                iconToDispose = oldIcon;
                            }
                        }
                        catch (ObjectDisposedException)
                        {
                            if (newIcon != null && !IconAssetProvider.IsSharedIcon(newIcon))
                            {
                                iconToDispose = newIcon;
                            }
                        }
                        catch (Exception ex)
                        {
                            Logger.Debug(ex);
                        }
                    }
                }

                if (iconToDispose != null)
                {
                    try
                    {
                        iconToDispose.Dispose();
                    }
                    catch
                    {
                    }
                }
            });
        }

        /// <summary>Handles effective shell theme changes by refreshing the tray icon and context menu.</summary>
        private void OnEffectiveThemeChanged(object sender, EventArgs e)
        {
            try
            {
                InvokeOnUIThread(ApplyShellTheme);
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        /// <summary>Applies the current effective shell theme without changing memory usage display or rotation behavior.</summary>
        public void ApplyShellTheme()
        {
            if (_disposed || _notifyIcon == null)
            {
                return;
            }

            lock (_disposeLock)
            {
                if (_disposed || _notifyIcon == null)
                {
                    return;
                }

                try
                {
                    var menu = _notifyIcon.ContextMenuStrip as TrayIconContextMenuControl;

                    if (menu != null)
                    {
                        menu.ApplyTheme();
                    }

                    var newIcon = GetBaseTrayIcon();

                    if (Settings.TrayIconShowMemoryUsage && _lastMemory != null)
                    {
                        newIcon = GetMemoryUsageIcon(_lastMemory, _lastIsOptimizing);
                    }
                    else if (_lastIsOptimizing && _currentRotationAngle > 0)
                    {
                        newIcon = GetRotatedIcon(newIcon, _currentRotationAngle);
                    }

                    var oldIcon = _currentIcon;

                    _notifyIcon.Icon = newIcon;
                    _currentIcon = newIcon;

                    if (oldIcon != null && !IconAssetProvider.IsSharedIcon(oldIcon) && oldIcon != newIcon)
                    {
                        try
                        {
                            oldIcon.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }
            }
        }
    }
}
