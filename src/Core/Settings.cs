// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace WinMemoryCleaner
{
    public static class Settings
    {
        private static readonly CultureInfo _culture = new CultureInfo(Constants.Win.Locale.Name.English);

        static Settings()
        {
            Load();
            Save();
        }

        public static bool AlwaysOnTop { get; set; }

        public static int AutoOptimizationInterval { get; set; }

        public static int AutoOptimizationMemoryUsage { get; set; }

        public static bool AutoUpdate { get; set; }

        public static bool CloseAfterOptimization { get; set; }

        public static bool CloseToTheNotificationArea { get; set; }

        public static bool CompactMode { get; set; }

        public static bool CreateStartMenuShortcut { get; set; }

        public static bool EnableDiagnosticsPanel { get; set; }

        public static bool EnableGuardedTriggerWindow { get; set; }

        public static bool EnableProcessTrigger { get; set; }

        public static double FontSize { get; set; }

        public static int GuardedTriggerWindowEndHour { get; set; }

        public static int GuardedTriggerWindowStartHour { get; set; }

        public static double TrayIconFontSize { get; set; }

        public static string Language { get; set; }

        public static Enums.Memory.Areas MemoryAreas { get; set; }

        public static Key OptimizationKey { get; set; }

        public static ModifierKeys OptimizationModifiers { get; set; }

        public static double PositionLeft { get; set; }

        public static double PositionTop { get; set; }

        public static SortedSet<string> ProcessExclusionList { get; private set; }

        public static Enums.Priority RunOnPriority { get; set; }

        public static bool RunOnStartup { get; set; }

        public static bool ShowOptimizationNotifications { get; set; }

        public static bool ShowVirtualMemory { get; set; }

        public static bool StartMinimized { get; set; }

        public static Enums.Theme Theme { get; set; }

        public static Brush TrayIconBackgroundColor { get; set; }

        public static Brush TrayIconDangerColor { get; set; }

        public static byte TrayIconDangerLevel { get; set; }

        public static bool TrayIconOptimizeOnMiddleMouseClick { get; set; }

        public static Brush TrayIconOptimizingColor { get; set; }

        public static bool TrayIconShowMemoryUsage { get; set; }

        public static Brush TrayIconTextColor { get; set; }

        public static bool TrayIconUseTransparentBackground { get; set; }

        public static Brush TrayIconWarningColor { get; set; }

        public static byte TrayIconWarningLevel { get; set; }

        public static bool UseHotkey { get; set; }

        public static string ProcessTriggerNames { get; set; }

        public static string LastRunReason { get; set; }

        public static DateTimeOffset LastRunTimestamp { get; set; }

        public static double LastRunDurationSeconds { get; set; }

        public static long LastRunPhysicalFreedBytes { get; set; }

        public static long LastRunVirtualFreedBytes { get; set; }

        public static Enums.Memory.Areas LastRunMemoryAreas { get; set; }

        internal static int ClampHour(int hour)
        {
            if (hour < 0)
            {
                return 0;
            }

            return hour > 23 ? 23 : hour;
        }

        internal static string NormalizeProcessTriggerNames(string names)
        {
            return string.Join(",", AutoOptimizationPolicy.ParseProcessTriggerNames(names));
        }

        internal static double ClampTrayIconFontSize(double size)
        {
            if (size < 8)
            {
                return 8;
            }

            return size > 24 ? 24 : size;
        }

        internal static T ReadSetting<T>(string name, T defaultValue, Func<object, T> converter, Func<string, object> getValue)
        {
            try
            {
                var rawValue = getValue(name);

                return rawValue == null ? defaultValue : converter(rawValue);
            }
            catch (Exception e)
            {
                Logger.Warning(string.Format(_culture, "Failed to read setting '{0}'; using default value. {1}", name, e.GetMessage()));
                return defaultValue;
            }
        }

        internal static string NormalizeProcessExclusionName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var trimmed = name.Trim().Trim('"');
            var value = trimmed.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0
                ? Path.GetFileName(trimmed)
                : trimmed;

            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(0, value.Length - 4);
            }

            value = value.Replace(".exe", string.Empty).RemoveWhitespaces();

            if (string.IsNullOrWhiteSpace(value) || value == "." || value == ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return null;
            }

            return value;
        }

        internal static void ReadProcessExclusionNames(IEnumerable<string> names, ISet<string> target)
        {
            foreach (var name in names)
            {
                try
                {
                    var normalized = name.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture);

                    if (!string.IsNullOrWhiteSpace(normalized) && normalized != "." && normalized != ".." && normalized.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                    {
                        target.Add(normalized);
                    }
                }
                catch (Exception e)
                {
                    Logger.Warning("Failed to read process exclusion entry: " + e.GetMessage());
                }
            }
        }

        internal static bool WriteSetting(string name, object value, Action<string, object> setValue)
        {
            try
            {
                setValue(name, value);
                return true;
            }
            catch (Exception e)
            {
                Logger.Warning(string.Format(_culture, "Failed to write setting '{0}'. {1}", name, e.GetMessage()));
                return false;
            }
        }

        private static void Load(bool loadUserValues = true)
        {
            // Default values
            AlwaysOnTop = false;
            AutoOptimizationInterval = 0;
            AutoOptimizationMemoryUsage = 0;
            AutoUpdate = true;
            CloseAfterOptimization = false;
            CloseToTheNotificationArea = false;
            CompactMode = false;
            CreateStartMenuShortcut = true;
            EnableDiagnosticsPanel = false;
            EnableGuardedTriggerWindow = false;
            EnableProcessTrigger = false;
            FontSize = 14;
            GuardedTriggerWindowEndHour = 0;
            GuardedTriggerWindowStartHour = 0;
            TrayIconFontSize = 14;
            Language = Constants.Win.Locale.Name.English;
            MemoryAreas = Enums.Memory.Areas.CombinedPageList | Enums.Memory.Areas.RegistryCache | Enums.Memory.Areas.StandbyListLowPriority | Enums.Memory.Areas.SystemFileCache | Enums.Memory.Areas.WorkingSet;
            OptimizationKey = Key.M;
            OptimizationModifiers = ModifierKeys.Control | ModifierKeys.Shift;
            PositionLeft = double.NaN;
            PositionTop = double.NaN;
            ProcessExclusionList = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            RunOnPriority = Enums.Priority.Low;
            RunOnStartup = false;
            ShowOptimizationNotifications = true;
            ShowVirtualMemory = false;
            StartMinimized = false;
            Theme = Enums.Theme.System;
            TrayIconBackgroundColor = Brushes.DarkGreen;
            TrayIconDangerColor = Brushes.DarkRed;
            TrayIconDangerLevel = 90;
            TrayIconOptimizeOnMiddleMouseClick = false;
            TrayIconOptimizingColor = Brushes.DimGray;
            TrayIconShowMemoryUsage = false;
            TrayIconTextColor = Brushes.White;
            TrayIconUseTransparentBackground = false;
            TrayIconWarningColor = Brushes.DarkGoldenrod;
            TrayIconWarningLevel = 80;
            UseHotkey = false;
            ProcessTriggerNames = string.Empty;
            LastRunReason = string.Empty;
            LastRunTimestamp = DateTimeOffset.MinValue;
            LastRunDurationSeconds = 0;
            LastRunPhysicalFreedBytes = 0;
            LastRunVirtualFreedBytes = 0;
            LastRunMemoryAreas = Enums.Memory.Areas.None;

            // User values
            if (!loadUserValues)
            {
                return;
            }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.ProcessExclusionList))
                {
                    if (key != null)
                    {
                        ReadProcessExclusionNames(key.GetValueNames(), ProcessExclusionList);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Warning("Failed to read process exclusion list: " + e.GetMessage());
            }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.Settings))
                {
                    if (key != null)
                    {
                        Func<string, object> get = name => key.GetValue(name, null);
                        var defaultMemoryAreas = MemoryAreas;
                        var defaultBackgroundColor = TrayIconBackgroundColor;
                        var defaultDangerColor = TrayIconDangerColor;
                        var defaultOptimizingColor = TrayIconOptimizingColor;
                        var defaultTextColor = TrayIconTextColor;
                        var defaultWarningColor = TrayIconWarningColor;

                        AlwaysOnTop = ReadSetting(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop, value => Convert.ToBoolean(value, _culture), get);
                        AutoOptimizationInterval = ReadSetting(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval, value => Convert.ToInt32(value, _culture), get);
                        AutoOptimizationMemoryUsage = ReadSetting(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage, value => Convert.ToInt32(value, _culture), get);
                        AutoUpdate = ReadSetting(Helper.NameOf(() => AutoUpdate), AutoUpdate, value => Convert.ToBoolean(value, _culture), get);
                        CloseAfterOptimization = ReadSetting(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization, value => Convert.ToBoolean(value, _culture), get);
                        CloseToTheNotificationArea = ReadSetting(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea, value => Convert.ToBoolean(value, _culture), get);
                        CompactMode = ReadSetting(Helper.NameOf(() => CompactMode), CompactMode, value => Convert.ToBoolean(value, _culture), get);
                        CreateStartMenuShortcut = ReadSetting(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut, value => Convert.ToBoolean(value, _culture), get);
                        EnableDiagnosticsPanel = ReadSetting(Helper.NameOf(() => EnableDiagnosticsPanel), EnableDiagnosticsPanel, value => Convert.ToBoolean(value, _culture), get);
                        EnableGuardedTriggerWindow = ReadSetting(Helper.NameOf(() => EnableGuardedTriggerWindow), EnableGuardedTriggerWindow, value => Convert.ToBoolean(value, _culture), get);
                        EnableProcessTrigger = ReadSetting(Helper.NameOf(() => EnableProcessTrigger), EnableProcessTrigger, value => Convert.ToBoolean(value, _culture), get);
                        FontSize = ReadSetting(Helper.NameOf(() => FontSize), FontSize, value => Convert.ToDouble(value, _culture), get);
                        GuardedTriggerWindowEndHour = ReadSetting(Helper.NameOf(() => GuardedTriggerWindowEndHour), GuardedTriggerWindowEndHour, value => ClampHour(Convert.ToInt32(value, _culture)), get);
                        GuardedTriggerWindowStartHour = ReadSetting(Helper.NameOf(() => GuardedTriggerWindowStartHour), GuardedTriggerWindowStartHour, value => ClampHour(Convert.ToInt32(value, _culture)), get);
                        TrayIconFontSize = ReadSetting(Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize, value => ClampTrayIconFontSize(Convert.ToDouble(value, _culture)), get);
                        Language = ReadSetting(Helper.NameOf(() => Language), Language, value => Convert.ToString(value, CultureInfo.InvariantCulture), get);
                        MemoryAreas = ReadSetting(Helper.NameOf(() => MemoryAreas), defaultMemoryAreas, value =>
                        {
                            Enums.Memory.Areas parsed;

                            if (Enum.TryParse(Convert.ToString(value, _culture), out parsed) && parsed.IsValid())
                            {
                                if ((parsed & Enums.Memory.Areas.StandbyList) != 0 && (parsed & Enums.Memory.Areas.StandbyListLowPriority) != 0)
                                {
                                    parsed &= ~Enums.Memory.Areas.StandbyListLowPriority;
                                }

                                return parsed;
                            }

                            return defaultMemoryAreas;
                        }, get);
                        OptimizationKey = ReadSetting(Helper.NameOf(() => OptimizationKey), OptimizationKey, value =>
                        {
                            Key parsed;

                            return Enum.TryParse(Convert.ToString(value, _culture), out parsed) && parsed.IsValid() ? parsed : OptimizationKey;
                        }, get);
                        OptimizationModifiers = ReadSetting(Helper.NameOf(() => OptimizationModifiers), OptimizationModifiers, value =>
                        {
                            ModifierKeys parsed;

                            return Enum.TryParse(Convert.ToString(value, _culture), out parsed) && parsed.IsValid() ? parsed : OptimizationModifiers;
                        }, get);
                        PositionLeft = ReadSetting(Helper.NameOf(() => PositionLeft), PositionLeft, value => Convert.ToDouble(value, _culture), get);
                        PositionTop = ReadSetting(Helper.NameOf(() => PositionTop), PositionTop, value => Convert.ToDouble(value, _culture), get);
                        RunOnPriority = ReadSetting(Helper.NameOf(() => RunOnPriority), RunOnPriority, value =>
                        {
                            Enums.Priority parsed;

                            return Enum.TryParse(Convert.ToString(value, _culture), out parsed) && parsed.IsValid() ? parsed : RunOnPriority;
                        }, get);
                        RunOnStartup = ReadSetting(Helper.NameOf(() => RunOnStartup), RunOnStartup, value => Convert.ToBoolean(value, _culture), get);
                        ShowOptimizationNotifications = ReadSetting(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications, value => Convert.ToBoolean(value, _culture), get);
                        ShowVirtualMemory = ReadSetting(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory, value => Convert.ToBoolean(value, _culture), get);
                        StartMinimized = ReadSetting(Helper.NameOf(() => StartMinimized), StartMinimized, value => Convert.ToBoolean(value, _culture), get);
                        Theme = ReadSetting(Helper.NameOf(() => Theme), Theme, value =>
                        {
                            Enums.Theme parsed;

                            return Enum.TryParse(Convert.ToString(value, _culture), out parsed) && parsed.IsValid() ? parsed : Theme;
                        }, get);
                        TrayIconBackgroundColor = ReadSetting(Helper.NameOf(() => TrayIconBackgroundColor), defaultBackgroundColor, value => Convert.ToString(value, _culture).ToBrush(defaultBackgroundColor), get);
                        TrayIconDangerColor = ReadSetting(Helper.NameOf(() => TrayIconDangerColor), defaultDangerColor, value => Convert.ToString(value, _culture).ToBrush(defaultDangerColor), get);
                        TrayIconDangerLevel = ReadSetting(Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel, value => Convert.ToByte(value, _culture), get);
                        TrayIconOptimizeOnMiddleMouseClick = ReadSetting(Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick, value => Convert.ToBoolean(value, _culture), get);
                        TrayIconOptimizingColor = ReadSetting(Helper.NameOf(() => TrayIconOptimizingColor), defaultOptimizingColor, value => Convert.ToString(value, _culture).ToBrush(defaultOptimizingColor), get);
                        TrayIconShowMemoryUsage = ReadSetting(Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage, value => Convert.ToBoolean(value, _culture), get);
                        TrayIconTextColor = ReadSetting(Helper.NameOf(() => TrayIconTextColor), defaultTextColor, value => Convert.ToString(value, _culture).ToBrush(defaultTextColor), get);
                        TrayIconUseTransparentBackground = ReadSetting(Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground, value => Convert.ToBoolean(value, _culture), get);
                        TrayIconWarningColor = ReadSetting(Helper.NameOf(() => TrayIconWarningColor), defaultWarningColor, value => Convert.ToString(value, _culture).ToBrush(defaultWarningColor), get);
                        TrayIconWarningLevel = ReadSetting(Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel, value => Convert.ToByte(value, _culture), get);
                        UseHotkey = ReadSetting(Helper.NameOf(() => UseHotkey), UseHotkey, value => Convert.ToBoolean(value, _culture), get);
                        ProcessTriggerNames = ReadSetting(Helper.NameOf(() => ProcessTriggerNames), ProcessTriggerNames, value => NormalizeProcessTriggerNames(Convert.ToString(value, CultureInfo.InvariantCulture)), get);
                        LastRunReason = ReadSetting(Helper.NameOf(() => LastRunReason), LastRunReason, value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty, get);
                        LastRunTimestamp = ReadSetting(Helper.NameOf(() => LastRunTimestamp), LastRunTimestamp, value =>
                        {
                            DateTimeOffset parsed;
                            return DateTimeOffset.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed) ? parsed : LastRunTimestamp;
                        }, get);
                        LastRunDurationSeconds = ReadSetting(Helper.NameOf(() => LastRunDurationSeconds), LastRunDurationSeconds, value => Convert.ToDouble(value, CultureInfo.InvariantCulture), get);
                        LastRunPhysicalFreedBytes = ReadSetting(Helper.NameOf(() => LastRunPhysicalFreedBytes), LastRunPhysicalFreedBytes, value => Convert.ToInt64(value, CultureInfo.InvariantCulture), get);
                        LastRunVirtualFreedBytes = ReadSetting(Helper.NameOf(() => LastRunVirtualFreedBytes), LastRunVirtualFreedBytes, value => Convert.ToInt64(value, CultureInfo.InvariantCulture), get);
                        LastRunMemoryAreas = ReadSetting(Helper.NameOf(() => LastRunMemoryAreas), LastRunMemoryAreas, value =>
                        {
                            Enums.Memory.Areas parsed;
                            return Enum.TryParse(Convert.ToString(value, _culture), out parsed) ? parsed : LastRunMemoryAreas;
                        }, get);
                    }
                    else
                    {
                        // Smart language setter for the first run
                        var culture = CultureInfo.CurrentCulture;
                        var languages = Localizer.Languages.Select(language => language.Name).ToList();

                        do
                        {
                            if (languages.Contains(culture.Name, StringComparer.OrdinalIgnoreCase))
                            {
                                Localizer.Language = new Language(culture);
                                Language = culture.Name;
                                break;
                            }

                            culture = culture.Parent;
                        }
                        while (culture.LCID != CultureInfo.InvariantCulture.LCID);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        public static void Reset(bool keepLanguage = false)
        {
            var language = Language;

            Load(false);

            if (keepLanguage)
            {
                Language = language;
            }

            Save();
        }

        public static void Save()
        {
            try
            {
                Registry.LocalMachine.DeleteSubKey(Constants.App.Registry.Key.ProcessExclusionList, false);
            }
            catch (Exception e)
            {
                Logger.Warning("Failed to clear process exclusion list: " + e.GetMessage());
            }

            if (ProcessExclusionList.Any())
            {
                try
                {
                    using (var key = Registry.LocalMachine.CreateSubKey(Constants.App.Registry.Key.ProcessExclusionList))
                    {
                        if (key != null)
                        {
                            foreach (var process in ProcessExclusionList)
                            {
                                var normalized = NormalizeProcessExclusionName(process);

                                if (!string.IsNullOrWhiteSpace(normalized))
                                {
                                    WriteSetting(normalized.ToLower(_culture), string.Empty, (name, value) => key.SetValue(name, value, RegistryValueKind.String));
                                }
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Logger.Warning("Failed to save process exclusion list: " + e.GetMessage());
                }
            }

            try
            {
                using (var key = Registry.LocalMachine.CreateSubKey(Constants.App.Registry.Key.Settings))
                {
                    if (key != null)
                    {
                        Action<string, object> set = (name, value) => key.SetValue(name, value);

                        WriteSetting(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval, set);
                        WriteSetting(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage, set);
                        WriteSetting(Helper.NameOf(() => AutoUpdate), AutoUpdate ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => CompactMode), CompactMode ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => EnableDiagnosticsPanel), EnableDiagnosticsPanel ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => EnableGuardedTriggerWindow), EnableGuardedTriggerWindow ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => EnableProcessTrigger), EnableProcessTrigger ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => FontSize), FontSize, set);
                        WriteSetting(Helper.NameOf(() => GuardedTriggerWindowEndHour), GuardedTriggerWindowEndHour, set);
                        WriteSetting(Helper.NameOf(() => GuardedTriggerWindowStartHour), GuardedTriggerWindowStartHour, set);
                        WriteSetting(Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize, set);
                        WriteSetting(Helper.NameOf(() => Language), Language, set);
                        WriteSetting(Helper.NameOf(() => MemoryAreas), (int)MemoryAreas, set);
                        WriteSetting(Helper.NameOf(() => OptimizationKey), (int)OptimizationKey, set);
                        WriteSetting(Helper.NameOf(() => OptimizationModifiers), (int)OptimizationModifiers, set);
                        WriteSetting(Helper.NameOf(() => PositionLeft), PositionLeft, set);
                        WriteSetting(Helper.NameOf(() => PositionTop), PositionTop, set);
                        WriteSetting(Helper.NameOf(() => RunOnPriority), (int)RunOnPriority, set);
                        WriteSetting(Helper.NameOf(() => RunOnStartup), RunOnStartup ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => StartMinimized), StartMinimized ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => Theme), (int)Theme, set);
                        WriteSetting(Helper.NameOf(() => TrayIconBackgroundColor), TrayIconBackgroundColor.GetHex(true), set);
                        WriteSetting(Helper.NameOf(() => TrayIconDangerColor), TrayIconDangerColor.GetHex(true), set);
                        WriteSetting(Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel, set);
                        WriteSetting(Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => TrayIconOptimizingColor), TrayIconOptimizingColor.GetHex(true), set);
                        WriteSetting(Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => TrayIconTextColor), TrayIconTextColor.GetHex(true), set);
                        WriteSetting(Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => TrayIconWarningColor), TrayIconWarningColor.GetHex(true), set);
                        WriteSetting(Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel, set);
                        WriteSetting(Helper.NameOf(() => UseHotkey), UseHotkey ? 1 : 0, set);
                        WriteSetting(Helper.NameOf(() => ProcessTriggerNames), NormalizeProcessTriggerNames(ProcessTriggerNames), set);
                        WriteSetting(Helper.NameOf(() => LastRunReason), LastRunReason ?? string.Empty, set);
                        WriteSetting(Helper.NameOf(() => LastRunTimestamp), LastRunTimestamp == DateTimeOffset.MinValue ? string.Empty : LastRunTimestamp.ToString("o", CultureInfo.InvariantCulture), set);
                        WriteSetting(Helper.NameOf(() => LastRunDurationSeconds), LastRunDurationSeconds, set);
                        WriteSetting(Helper.NameOf(() => LastRunPhysicalFreedBytes), LastRunPhysicalFreedBytes, set);
                        WriteSetting(Helper.NameOf(() => LastRunVirtualFreedBytes), LastRunVirtualFreedBytes, set);
                        WriteSetting(Helper.NameOf(() => LastRunMemoryAreas), (int)LastRunMemoryAreas, set);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Warning("Failed to open settings key for writing: " + e.GetMessage());
            }
        }

        public static void RecordLastRun(Enums.Memory.Optimization.Reason reason, DateTimeOffset timestamp, TimeSpan duration, long physicalFreedBytes, long virtualFreedBytes, Enums.Memory.Areas areas)
        {
            LastRunReason = reason.ToString();
            LastRunTimestamp = timestamp;
            LastRunDurationSeconds = duration.TotalSeconds;
            LastRunPhysicalFreedBytes = physicalFreedBytes < 0 ? 0 : physicalFreedBytes;
            LastRunVirtualFreedBytes = virtualFreedBytes < 0 ? 0 : virtualFreedBytes;
            LastRunMemoryAreas = areas;
            Save();
        }
    }
}
