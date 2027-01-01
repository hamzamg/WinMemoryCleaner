// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using System.Xml;

namespace WinMemoryCleaner
{
    public partial class App : IDisposable
    {
        private static bool _isDisposed;
        private static bool _isRunning;
        private static Mutex _mutex;
        private static NotifyIcon _notifyIcon;
        private static DispatcherTimer _themeRefreshTimer;
        private static readonly List<string> _notifications = new List<string>();
        private static readonly object _showHidelock = new object();

        public App()
        {
            // Log
            Logger.Level = IsInDebugMode ? Enums.Log.Levels.Debug : Enums.Log.Levels.Information;

            // Events
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            Dispatcher.UnhandledException += OnDispatcherUnhandledException;
        }

        public static bool IsInDebugMode
        {
            get
            {
#if DEBUG
                return true;
#else
                return false;
#endif
            }
        }

        public static bool IsInDesignMode
        {
            get
            {
                return DesignerProperties.GetIsInDesignMode(new DependencyObject());
            }
        }

        public static string Path { get; private set; }

        public static Version Version { get; private set; }

        /// <summary>Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases unmanaged and - optionally - managed resources.</summary>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing && !_isDisposed)
            {
                _isDisposed = true;

                Logger.Dispose();

                try
                {
                    SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                    SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                    Themer.EffectiveThemeChanged -= OnEffectiveThemeChanged;
                }
                catch
                {
                }

                try
                {
                    if (_themeRefreshTimer != null)
                    {
                        _themeRefreshTimer.Stop();
                        _themeRefreshTimer = null;
                    }
                }
                catch
                {
                }

                IconAssetProvider.Release();

                if (_mutex != null)
                {
                    try
                    {
                        _mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }

                    try
                    {
                        _mutex.Dispose();
                    }
                    catch
                    {
                    }

                    _mutex = null;
                }

                try
                {
                    if (_notifyIcon != null)
                    {
                        _notifyIcon.Dispose();
                    }
                }
                catch
                {
                }
            }
        }

        private void Initialize()
        {
            // DI/IOC
            DependencyInjection.RegisterSingleton<IHotkeyService, HotkeyService>();
            DependencyInjection.RegisterSingleton<IMemoryService, MemoryService>();
            DependencyInjection.RegisterSingleton<INotificationService, NotificationService>();
            DependencyInjection.RegisterSingleton<IOperatingSystem, OperatingSystemService>();

            // App properties
            Path = Helper.GetExecutablePath();
            Version = Helper.GetVersion();

            // Check if app is already running
            bool abandoned;
            var createdNew = TryCreateInstanceMutex(Constants.App.Id, out _mutex, out abandoned);
            _isRunning = !createdNew;

            if (abandoned)
            {
                Logger.Warning("Abandoned application mutex detected; recovered primary instance ownership.");
            }

            // App Migration
            if (!_isRunning)
            {
                Migrator.Run();
                ValidateStartupTask(Path);
            }

            // App priority
            SetPriority(Settings.RunOnPriority);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;

            Logger.Error(e.Exception);
        }

        /// <summary>Handles power mode changes (suspend/resume from hibernation).</summary>
        /// <summary>Handles effective theme changes by updating the shared window and header icon resources.</summary>
        private static void OnEffectiveThemeChanged(object sender, EventArgs args)
        {
            try
            {
                var app = System.Windows.Application.Current;

                if (app == null || app.Dispatcher.HasShutdownStarted)
                {
                    return;
                }

                Action update = UpdateThemeIconResources;

                if (app.Dispatcher.CheckAccess())
                {
                    update();
                }
                else
                {
                    app.Dispatcher.BeginInvoke(update);
                }
            }
            catch (Exception exception)
            {
                Logger.Error("Failed to update theme icon resources: " + exception.Message);
            }
        }

        /// <summary>Updates the window and header icon resources for the current effective application theme.</summary>
        private static void UpdateThemeIconResources()
        {
            var app = System.Windows.Application.Current;

            if (app == null || app.Resources == null)
            {
                return;
            }

            app.Resources[Constants.App.WindowIconResourceKey] = IconAssetProvider.GetWindowIcon(Themer.EffectiveTheme);
            app.Resources[Constants.App.HeaderIconResourceKey] = IconAssetProvider.GetHeaderIcon(Themer.EffectiveTheme);
        }

        /// <summary>Handles Windows user preference changes and refreshes the effective theme without restarting.</summary>
        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs args)
        {
            try
            {
                var dispatcher = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;

                if (dispatcher == null || dispatcher.HasShutdownStarted)
                {
                    return;
                }

                Action scheduleRefresh = () =>
                {
                    if (_themeRefreshTimer == null)
                    {
                        _themeRefreshTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
                        _themeRefreshTimer.Interval = TimeSpan.FromMilliseconds(100);
                        _themeRefreshTimer.Tick += (timerSender, timerArgs) =>
                        {
                            _themeRefreshTimer.Stop();
                            Themer.Refresh();
                        };
                    }

                    _themeRefreshTimer.Stop();
                    _themeRefreshTimer.Start();
                };

                if (dispatcher.CheckAccess())
                {
                    scheduleRefresh();
                }
                else
                {
                    dispatcher.BeginInvoke(scheduleRefresh);
                }
            }
            catch (Exception exception)
            {
                Logger.Error("Failed to refresh theme on user preference change: " + exception.Message);
            }
        }

        private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            try
            {
                switch (e.Mode)
                {
                    case PowerModes.Resume:
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try
                            {
                                var operatingSystemService = DependencyInjection.Resolve<IOperatingSystem>();

                                // XP/2003 need more stabilization time before reinitialization
                                Thread.Sleep(operatingSystemService.OperatingSystem.IsWindowsXpOrLess ? 10000 : 5000);

                                var dispatcher = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;

                                if (dispatcher != null && !dispatcher.HasShutdownStarted)
                                {
                                    dispatcher.BeginInvoke(new Action(Themer.Refresh));
                                }

                                // Retry logic for handling transient failures during system resume
                                const int maxRetries = 3;
                                var retryCount = 0;
                                Exception lastException = null;

                                while (retryCount < maxRetries)
                                {
                                    try
                                    {
                                        var mainViewModel = DependencyInjection.Resolve<MainViewModel>();

                                        if (mainViewModel == null)
                                        {
                                            throw new InvalidOperationException("MainViewModel could not be resolved from the DI container");
                                        }

                                        mainViewModel.ReinitializeAfterHibernation();
                                        return;
                                    }
                                    catch (Exception ex)
                                    {
                                        lastException = ex;
                                        retryCount++;

                                        if (retryCount >= maxRetries)
                                        {
                                            var failureException = new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Failed to reinitialize after hibernation after {0} attempts", maxRetries), lastException);
                                            Logger.Error(failureException.Message + ": " + failureException.GetMessage());
                                            throw;
                                        }

                                        // Wait before retrying
                                        Thread.Sleep(5000);
                                    }
                                }
                            }
                            catch (Exception threadEx)
                            {
                                Logger.Error("Critical error in power mode resume handling: " + threadEx.GetMessage());
                            }
                        });
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error handling power mode change: " + ex.GetMessage());
            }
        }

        private void OnProcessExit(object sender, EventArgs e)
        {
            Dispose();

            try
            {
                if (Updater.Process != null)
                {
                    Process.Start(Updater.Process);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error starting update process." + ex);
            }
        }

        private void OnNotifyIconClick(object sender, MouseEventArgs e)
        {
            lock (_showHidelock)
            {
                switch (e.Button)
                {
                    // Show/Hide
                    case MouseButtons.Left:
                        if (MainWindow == null)
                        {
                            return;
                        }

                        if (MainWindow.OwnedWindows.Cast<View>().Any(window => window != null && window.IsDialog))
                        {
                            MainWindow.Activate();
                            MainWindow.SetCurrentValue(Window.TopmostProperty, true);
                            MainWindow.SetCurrentValue(Window.TopmostProperty, Settings.AlwaysOnTop);

                            return;
                        }

                        switch (MainWindow.Visibility)
                        {
                            case Visibility.Collapsed:
                            case Visibility.Hidden:
                                try
                                {
                                    ShowAndActivateMainWindow();
                                }
                                catch (ArgumentException)
                                {
                                    Logger.Warning("Recreating main window after visual target error (Parallels Coherence compatibility).");

                                    try
                                    {
                                        MainWindow.Close();
                                    }
                                    finally
                                    {
                                        MainWindow = new MainWindow();
                                        ShowAndActivateMainWindow();
                                    }
                                }
                                break;

                            case Visibility.Visible:
                                MainWindow.Hide();

                                MainWindow.ShowInTaskbar = false;
                                break;
                        }

                        ReleaseMemory();
                        return;

                    // Optimize
                    case MouseButtons.Middle:
                        if (!Settings.TrayIconOptimizeOnMiddleMouseClick)
                        {
                            return;
                        }

                        var mainViewModel = DependencyInjection.Resolve<MainViewModel>();

                        if (mainViewModel.OptimizeCommand.CanExecute(null))
                        {
                            mainViewModel.OptimizeCommand.Execute(null);
                        }

                        break;
                }
            }
        }

        internal static Enums.StartupType ParseStartupArguments(string[] args, Version currentVersion, out Enums.Memory.Areas memoryAreas, out List<string> notifications)
        {
            var startupType = Enums.StartupType.App;
            memoryAreas = Enums.Memory.Areas.None;
            notifications = new List<string>();

            if (args == null || args.Length == 0)
            {
                return startupType;
            }

            foreach (var rawArg in args)
            {
                if (string.IsNullOrWhiteSpace(rawArg))
                {
                    continue;
                }

                var argument = rawArg.Trim().Trim('"').Replace("-", "/").Replace("/", string.Empty).Trim();

                if (string.IsNullOrEmpty(argument))
                {
                    continue;
                }

                // Memory areas to optimize (reject arbitrary numeric values)
                if (!char.IsDigit(argument[0]))
                {
                    Enums.Memory.Areas area;

                    if (Enum.TryParse(argument, true, out area) && area != Enums.Memory.Areas.None)
                    {
                        memoryAreas |= area;
                        startupType = Enums.StartupType.Silent;
                    }
                }

                if (argument.Equals(Constants.App.CommandLineArgument.Install, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Installation;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Reset, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Reset;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Service, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Service;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Uninstall, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Uninstallation;
                }
                else if (currentVersion != null && argument.Equals(currentVersion.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    notifications.Add(string.Format(Localizer.Culture, Localizer.String.UpdatedToVersion, string.Format(Localizer.Culture, Constants.App.VersionFormat, currentVersion.Major, currentVersion.Minor, currentVersion.Build)));
                }
            }

            if ((memoryAreas & Enums.Memory.Areas.StandbyList) != 0 && (memoryAreas & Enums.Memory.Areas.StandbyListLowPriority) != 0)
            {
                memoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
            }

            return startupType;
        }

        protected override void OnStartup(StartupEventArgs startupEvent)
        {
            var startupType = Enums.StartupType.App;

            try
            {
                Initialize();

                var commandLineArguments = startupEvent != null ? startupEvent.Args.Select(arg => arg.Replace("-", "/").Trim()).ToArray() : null;
                Enums.Memory.Areas memoryAreas;
                List<string> parsedNotifications;

                startupType = ParseStartupArguments(commandLineArguments, Version, out memoryAreas, out parsedNotifications);

                if (parsedNotifications.Count > 0)
                {
                    _notifications.AddRange(parsedNotifications);
                }

                switch (startupType)
                {
                    case Enums.StartupType.App:
                        if (_isRunning)
                        {
                            try
                            {
                                var appHandle = NativeMethods.FindWindow(null, Constants.App.Title);

                                if (appHandle == IntPtr.Zero && Version != null)
                                {
                                    var versionedTitle = string.Format(Localizer.Culture, "{0} {1}", Constants.App.Title, string.Format(Localizer.Culture, Constants.App.VersionFormat, Version.Major, Version.Minor, Version.Build));
                                    appHandle = NativeMethods.FindWindow(null, versionedTitle);
                                }

                                if (appHandle != IntPtr.Zero)
                                {
                                    int appId;

                                    if (NativeMethods.GetWindowThreadProcessId(appHandle, out appId) != Constants.Win.SystemErrorCode.ErrorSuccess)
                                    {
                                        NativeMethods.AllowSetForegroundWindow(appId);
                                    }

                                    NativeMethods.ShowWindowAsync(appHandle, Constants.Win.ShowWindow.Restore);
                                    NativeMethods.SetForegroundWindow(appHandle);
                                }
                            }
                            finally
                            {
                                Shutdown(true);
                            }
                        }

                        if (commandLineArguments != null)
                        {
                            // Update to the latest version
                            Updater.Update(commandLineArguments);
                        }

                        using (var currentProcess = Process.GetCurrentProcess())
                        {
                            NativeMethods.AllowSetForegroundWindow(currentProcess.Id);
                        }

                        // App startup shortcut
                        Helper.StartMenuShortcut(Settings.CreateStartMenuShortcut);

                        // Theme
                        Themer.Theme = Settings.Theme;
                        UpdateThemeIconResources();
                        Themer.EffectiveThemeChanged += OnEffectiveThemeChanged;

                        // Notification Areas
                        _notifyIcon = new NotifyIcon();
                        _notifyIcon.MouseUp += OnNotifyIconClick;

                        // DI/IOC
                        DependencyInjection.RegisterInstance(_notifyIcon);

                        var mainWindow = new MainWindow();

                        if (!Settings.StartMinimized)
                        {
                            ShowAndActivateMainWindow();
                        }

                        Logger.Information(string.Format(CultureInfo.InvariantCulture, "Startup visibility state: StartMinimized={0}, Visibility={1}, PositionLeft={2}, PositionTop={3}.", Settings.StartMinimized, mainWindow.Visibility, Settings.PositionLeft, Settings.PositionTop));

                        // Subscribe to power and theme events
                        SystemEvents.PowerModeChanged += OnPowerModeChanged;
                        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

                        // Process notifications
                        foreach (var notification in _notifications)
                        {
                            Logger.Information(notification);
                            DependencyInjection.Resolve<INotificationService>().Notify(notification);
                        }

                        RunOnStartup(Settings.RunOnStartup);
                        ReleaseMemory();
                        break;

                    case Enums.StartupType.Installation:
                        WinServiceInstaller.Install();

                        Shutdown();
                        break;

                    case Enums.StartupType.Reset:
                        try
                        {
                            Logger.EnableConsoleOutput();

                            using (var currentProcess = Process.GetCurrentProcess())
                            {
                                TerminateMatchingInstances(currentProcess.ProcessName, currentProcess.Id, Path);
                            }

                            Settings.Reset(keepLanguage: true); // Reset settings to defaults while preserving language preference
                            Settings.AutoUpdate = false;        // Disable auto-update to prevent potential update-related issues

                            Settings.Save();

                            Logger.Information(Localizer.String.ResetCommand);
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(string.Format(Localizer.Culture, Localizer.String.ErrorResetCommand, ex.GetMessage()));
                        }
                        finally
                        {
                            Shutdown(true);
                        }

                        break;

                    case Enums.StartupType.Service:
                        using (var service = new WinService())
                        {
                            if (IsInDebugMode)
                            {
                                service.OnDebug(null);
                            }
                            else
                            {
                                ServiceBase.Run(service);
                            }
                        }

                        Shutdown();
                        break;

                    case Enums.StartupType.Silent:
                        {
                            var memoryService = DependencyInjection.Resolve<IMemoryService>();
                            var before = memoryService.Memory;
                            var stopwatch = Stopwatch.StartNew();

                            memoryService.Optimize(Enums.Memory.Optimization.Reason.Manual, memoryAreas);

                            stopwatch.Stop();

                            var after = memoryService.Memory;
                            var physicalFreedBytes = after.Physical.Free.Bytes > before.Physical.Free.Bytes
                                ? (long)(after.Physical.Free.Bytes - before.Physical.Free.Bytes)
                                : 0;
                            var virtualFreedBytes = after.Virtual.Free.Bytes > before.Virtual.Free.Bytes
                                ? (long)(after.Virtual.Free.Bytes - before.Virtual.Free.Bytes)
                                : 0;

                            Settings.RecordLastRun(Enums.Memory.Optimization.Reason.Manual, DateTimeOffset.Now, stopwatch.Elapsed, physicalFreedBytes, virtualFreedBytes, memoryAreas);
                        }

                        Shutdown();
                        break;

                    case Enums.StartupType.Uninstallation:
                        WinServiceInstaller.Uninstall();

                        Shutdown();
                        break;
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);

                if (startupType == Enums.StartupType.App)
                {
                    ShowDialog(e);
                }

                Shutdown(true);
            }
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;

            if (exception != null)
            {
                Logger.Error(exception);
            }
            else if (e.ExceptionObject != null)
            {
                Logger.Error(e.ExceptionObject.ToString());
            }
        }

        public static void ReleaseMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
            }
            catch
            {
            }

            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    NativeMethods.EmptyWorkingSet(process.Handle);
                }
            }
            catch (Exception)
            {
            }
        }

        internal static string BuildStartupTaskXml(string executablePath, string userSid, string author, DateTime creationTime)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new ArgumentException("Executable path cannot be null or empty.", "executablePath");
            }

            var principalId = IsValidUserSid(userSid) ? userSid : SecurityElement.Escape(Environment.UserName);
            var command = SecurityElement.Escape(QuoteSchtasksArgument(executablePath));
            var safeAuthor = SecurityElement.Escape(author ?? string.Empty);

            return string.Format
            (
                CultureInfo.InvariantCulture,
                @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
    <RegistrationInfo>
        <Author>{3}</Author>
        <Description>Runs {0} at logon.</Description>
        <Date>{4}</Date>
    </RegistrationInfo>
    <Triggers>
        <LogonTrigger>
            <Enabled>true</Enabled>
        </LogonTrigger>
    </Triggers>
    <Principals>
        <Principal id=""Author"">
            <UserId>{2}</UserId>
            <LogonType>InteractiveToken</LogonType>
            <RunLevel>HighestAvailable</RunLevel>
        </Principal>
    </Principals>
    <Settings>
        <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
        <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
        <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
        <AllowHardTerminate>true</AllowHardTerminate>
        <StartWhenAvailable>true</StartWhenAvailable>
        <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
        <IdleSettings>
            <WaitTimeout>PT10M</WaitTimeout>
            <StopOnIdleEnd>false</StopOnIdleEnd>
            <RestartOnIdle>false</RestartOnIdle>
        </IdleSettings>
        <AllowStartOnDemand>true</AllowStartOnDemand>
        <Enabled>true</Enabled>
        <Hidden>false</Hidden>
        <RunOnlyIfIdle>false</RunOnlyIfIdle>
        <WakeToRun>false</WakeToRun>
        <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
        <Priority>7</Priority>
    </Settings>
    <Actions Context=""Author"">
        <Exec>
            <Command>{1}</Command>
        </Exec>
    </Actions>
</Task>",
                SecurityElement.Escape(Constants.App.Title),
                command,
                principalId,
                safeAuthor,
                creationTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
            );
        }

        internal static string BuildFallbackStartupArguments(string title, string executablePath, string user)
        {
            return string.Format
            (
                CultureInfo.InvariantCulture,
                "/CREATE /F /SC ONLOGON /RL HIGHEST /TN {0} /TR {1} /RU {2}",
                QuoteSchtasksArgument(title),
                QuoteSchtasksArgument(QuoteSchtasksArgument(executablePath)),
                QuoteSchtasksArgument(user)
            );
        }

        internal static string BuildXmlStartupArguments(string title, string xmlPath)
        {
            return string.Format(CultureInfo.InvariantCulture, "/CREATE /F /TN {0} /XML {1}", QuoteSchtasksArgument(title), QuoteSchtasksArgument(xmlPath));
        }

        internal static string BuildDeleteStartupArguments(string title)
        {
            return string.Format(CultureInfo.InvariantCulture, "/DELETE /F /TN {0}", QuoteSchtasksArgument(title));
        }

        internal static bool IsValidUserSid(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && Regex.IsMatch(value, @"^S-1-[0-9]+(-[0-9]+)+$", RegexOptions.CultureInvariant);
        }

        internal static string QuoteSchtasksArgument(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Argument cannot be null or empty.", "value");
            }

            if (value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            {
                throw new ArgumentException("Argument contains invalid control characters.", "value");
            }

            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        public static void RunOnStartup(bool enable)
        {
            try
            {
                var operatingSystemService = DependencyInjection.Resolve<IOperatingSystem>();

                if (enable)
                {
                    var isTaskCreated = false;

                    string tempXmlFile = null;

                    try
                    {
                        string userSid;

                        using (var identity = WindowsIdentity.GetCurrent())
                        {
                            userSid = identity != null && identity.User != null ? identity.User.Value : string.Empty;
                        }
                        var author = string.Format(CultureInfo.InvariantCulture, "WMC {0} ({1})", string.Format(Localizer.Culture, Constants.App.VersionFormat, Version.Major, Version.Minor, Version.Build), Environment.UserName);
                        var taskXml = BuildStartupTaskXml(Path, userSid, author, DateTime.Now);

                        tempXmlFile = System.IO.Path.GetTempFileName();

                        File.WriteAllText(tempXmlFile, taskXml, Encoding.Unicode);

                        var createResult = operatingSystemService.Run(new ProcessStartInfo("schtasks")
                        {
                            Arguments = BuildXmlStartupArguments(Constants.App.Title, tempXmlFile),
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            RedirectStandardError = true
                        });

                        if (createResult.ExitCode == Constants.Win.SystemErrorCode.ErrorSuccess)
                        {
                            isTaskCreated = true;
                        }
                        else
                        {
                            Logger.Error(string.Format(Localizer.Culture, "XML task creation failed (will attempt fallback). Error: {0}", createResult.Error));
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(string.Format(Localizer.Culture, "An exception occurred during XML task creation (will attempt fallback): {0}", ex.GetMessage()));
                    }
                    finally
                    {
                        if (!string.IsNullOrWhiteSpace(tempXmlFile))
                        {
                            Helper.DeleteFile(tempXmlFile);
                        }
                    }

                    if (!isTaskCreated)
                    {
                        Logger.Information("Attempting basic fallback method to create startup task.");

                        var fallbackResult = operatingSystemService.Run(new ProcessStartInfo("schtasks")
                        {
                            Arguments = BuildFallbackStartupArguments(Constants.App.Title, Path, Environment.UserName),
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            RedirectStandardError = true
                        });

                        if (fallbackResult.ExitCode != Constants.Win.SystemErrorCode.ErrorSuccess)
                        {
                            Logger.Error(string.Format(Localizer.Culture, "Fallback task creation also failed for '{0}'. Error: {1}", Constants.App.Title, fallbackResult.Error));
                        }
                    }
                }
                else
                {
                    operatingSystemService.Run(new ProcessStartInfo("schtasks")
                    {
                        Arguments = BuildDeleteStartupArguments(Constants.App.Title),
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                }
            }
            catch (Exception e)
            {
                Logger.Error(string.Format(Localizer.Culture, "An error occurred while managing the scheduled task for app startup. Error: {0}", e.GetMessage()));
            }
        }

        public static void SetPriority(Enums.Priority priority)
        {
            bool priorityBoostEnabled;
            ProcessPriorityClass processPriorityClass;
            ThreadPriority threadPriority;
            ThreadPriorityLevel threadPriorityLevel;

            switch (priority)
            {
                case Enums.Priority.Low:
                    priorityBoostEnabled = false;
                    processPriorityClass = ProcessPriorityClass.Idle;
                    threadPriority = ThreadPriority.Lowest;
                    threadPriorityLevel = ThreadPriorityLevel.Idle;
                    break;

                case Enums.Priority.Normal:
                    priorityBoostEnabled = true;
                    processPriorityClass = ProcessPriorityClass.Normal;
                    threadPriority = ThreadPriority.Normal;
                    threadPriorityLevel = ThreadPriorityLevel.Normal;
                    break;

                case Enums.Priority.High:
                    priorityBoostEnabled = true;
                    processPriorityClass = ProcessPriorityClass.High;
                    threadPriority = ThreadPriority.Highest;
                    threadPriorityLevel = ThreadPriorityLevel.Highest;
                    break;

                default:
                    throw new NotImplementedException();
            }

            try
            {
                Thread.CurrentThread.Priority = threadPriority;
            }
            catch
            {
            }

            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    try
                    {
                        process.PriorityBoostEnabled = priorityBoostEnabled;
                    }
                    catch
                    {
                    }

                    try
                    {
                        process.PriorityClass = processPriorityClass;
                    }
                    catch
                    {
                    }

                    foreach (ProcessThread thread in process.Threads)
                    {
                        using (thread)
                        {
                            try
                            {
                                thread.PriorityBoostEnabled = priorityBoostEnabled;
                            }
                            catch
                            {
                            }

                            try
                            {
                                thread.PriorityLevel = threadPriorityLevel;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        internal static void TerminateMatchingInstances(
            string processName,
            int currentProcessId,
            string expectedPath,
            Func<string, Process[]> processesProvider = null,
            Func<Process, int> processIdReader = null,
            Func<Process, string> imagePathReader = null,
            Action<Process> processTerminator = null)
        {
            if (string.IsNullOrWhiteSpace(processName) || string.IsNullOrWhiteSpace(expectedPath))
            {
                return;
            }

            var provider = processesProvider ?? new Func<string, Process[]>(Process.GetProcessesByName);
            var idReader = processIdReader ?? new Func<Process, int>(process => process.Id);
            var reader = imagePathReader ?? new Func<Process, string>(process => process.MainModule.FileName);
            var terminator = processTerminator ?? new Action<Process>(process =>
            {
                process.Kill();
                process.WaitForExit(5000);
            });

            Process[] processes;

            try
            {
                processes = provider(processName);
            }
            catch (Exception ex)
            {
                Logger.Debug("Failed to enumerate processes for reset: " + ex.GetMessage());
                return;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    try
                    {
                        var processId = idReader(process);

                        if (processId == currentProcessId)
                        {
                            continue;
                        }

                        var imagePath = reader(process);

                        if (!Helper.IsExecutablePathMatch(imagePath, expectedPath))
                        {
                            Logger.Debug("Skipping reset termination of process " + processId.ToString(CultureInfo.InvariantCulture) + " with unmatched executable path.");
                            continue;
                        }

                        terminator(process);
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug("Failed to terminate process: " + ex.GetMessage());
                    }
                }
            }
        }

        internal static string GetStartupTaskCommand(string taskXml)
        {
            if (string.IsNullOrWhiteSpace(taskXml))
            {
                return null;
            }

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null
                };

                var document = new XmlDocument { XmlResolver = null };

                using (var reader = XmlReader.Create(new StringReader(taskXml), settings))
                {
                    document.Load(reader);
                }
                var node = document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Actions']/*[local-name()='Exec']/*[local-name()='Command']");
                var command = node != null ? node.InnerText : null;

                if (string.IsNullOrWhiteSpace(command))
                {
                    return null;
                }

                var trimmed = command.Trim();

                if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
                {
                    trimmed = trimmed.Substring(1, trimmed.Length - 2);
                }

                return trimmed;
            }
            catch (Exception ex)
            {
                Logger.Debug("Failed to parse startup task XML: " + ex.GetMessage());
                return null;
            }
        }

        internal static bool IsStartupTaskCommandValid(string taskXml, string expectedPath)
        {
            var command = GetStartupTaskCommand(taskXml);

            return !string.IsNullOrWhiteSpace(command) && Helper.IsExecutablePathMatch(command, expectedPath);
        }

        internal static string ReadStartupTaskXml()
        {
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo("schtasks")
                {
                    Arguments = string.Format(CultureInfo.InvariantCulture, @"/QUERY /TN ""{0}"" /XML /FO LIST", Constants.App.Title),
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                process.Start();
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(5000);

                return process.ExitCode == Constants.Win.SystemErrorCode.ErrorSuccess ? output : null;
            }
        }

        internal static bool TryCreateInstanceMutex(string name, out Mutex mutex, out bool abandoned)
        {
            abandoned = false;
            mutex = null;
            bool createdNew;

            try
            {
                mutex = new Mutex(false, name, out createdNew);
                var acquired = false;

                try
                {
                    acquired = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    abandoned = true;
                    return true;
                }

                if (!createdNew || !acquired)
                {
                    if (acquired)
                    {
                        mutex.ReleaseMutex();
                    }

                    mutex.Dispose();
                    mutex = null;
                }

                return createdNew && acquired;
            }
            catch
            {
                if (mutex != null)
                {
                    mutex.Dispose();
                    mutex = null;
                }

                return false;
            }
        }

        internal static void ValidateStartupTask(string expectedPath, Func<string> taskXmlReader = null, Action taskRemover = null)
        {
            if (string.IsNullOrWhiteSpace(expectedPath))
            {
                return;
            }

            var reader = taskXmlReader ?? ReadStartupTaskXml;
            var remover = taskRemover ?? (() => RunOnStartup(false));

            string taskXml;

            try
            {
                taskXml = reader();
            }
            catch (Exception ex)
            {
                Logger.Debug("Failed to query startup task: " + ex.GetMessage());
                return;
            }

            if (string.IsNullOrWhiteSpace(taskXml) || IsStartupTaskCommandValid(taskXml, expectedPath))
            {
                return;
            }

            Logger.Warning("Startup task points to an unexpected executable; removing orphaned task.");

            try
            {
                remover();
            }
            catch (Exception ex)
            {
                Logger.Debug("Failed to remove orphaned startup task: " + ex.GetMessage());
            }
        }

        /// <summary>Helper to Show, Activate, and Set Focus on the Main Window. Extracts complex UI logic to avoid duplication in the try-catch recovery block.</summary>
        private void ShowAndActivateMainWindow()
        {
            MainWindow.WindowState = WindowState.Normal;

            MainWindow.Show();
            MainWindow.Activate();
            MainWindow.Focus();

            MainWindow.SetCurrentValue(Window.TopmostProperty, true);
            MainWindow.SetCurrentValue(Window.TopmostProperty, Settings.AlwaysOnTop);

            MainWindow.ShowInTaskbar = true;
        }

        private void ShowDialog(Exception exception, string message = null)
        {
            ShowDialog(message ?? exception.GetMessage(), MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void ShowDialog(string message, MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.OK, System.Windows.MessageBoxOptions options = System.Windows.MessageBoxOptions.None)
        {
            try
            {
                System.Windows.MessageBox.Show(message, Constants.App.Title, button, icon, defaultResult, options);
            }
            catch
            {
            }
        }

        /// <summary>Initiates the termination of the application lifecycle. Attempts a graceful shutdown via the current application instance first; if that fails or is bypassed, enforces an immediate process exit.</summary>
        public static void Shutdown(bool force = false)
        {
            if (!force && Current != null)
            {
                try
                {
                    Current.Shutdown();
                    return;
                }
                catch
                {
                }
            }

            Environment.Exit(Constants.Win.SystemErrorCode.ErrorSuccess);
        }
    }
}
