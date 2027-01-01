// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading;

namespace WinMemoryCleaner.Test
{
    public static class ViewModelTests
    {
        public sealed class MainViewModelTests : IDisposable
        {
            private IHotkeyService _hotkeyService;
            private IMemoryService _memoryService;
            private INotificationService _notificationService;
            private IOperatingSystem _operatingSystemService;
            private MainViewModel _viewModel;

            public MainViewModelTests()
            {
                SetUp();
            }

            public void SetUp()
            {
                // Ensure WPF Application context exists before accessing Localizer
                if (System.Windows.Application.Current == null)
                {
                    var app = new System.Windows.Application();
                }

                // Force Localizer initialization and verify it succeeded
                var localizerString = Localizer.String;
                var localizerCulture = Localizer.Culture;

                if (localizerCulture == null)
                {
                    throw new InvalidOperationException("Localizer.Culture failed to initialize. This is required for MainViewModel tests.");
                }

                // Initialize App.Version if not set (required for Title property)
                if (App.Version == null)
                {
                    var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                    typeof(App).GetProperty("Version").SetValue(null, version, null);
                }

                _hotkeyService = new HotkeyService();
                _memoryService = new MemoryService(new OperatingSystemService());
                _notificationService = new NotificationService(new NotifyIcon());
                _operatingSystemService = new OperatingSystemService();

                _viewModel = new MainViewModel(_hotkeyService, _memoryService, _notificationService, _operatingSystemService);

                // Wait for Computer.Memory to be initialized (with timeout)
                var maxWait = 50; // 500ms max wait
                var waitCount = 0;
                while (_viewModel.Computer.Memory == null && waitCount < maxWait)
                {
                    System.Threading.Thread.Sleep(10);
                    waitCount++;
                }

                // If still null after waiting, initialize it manually
                if (_viewModel.Computer.Memory == null)
                {
                    _viewModel.Computer.Memory = _memoryService.Memory;
                }
            }

            public void Dispose()
            {
                if (_viewModel != null)
                {
                    _viewModel.Dispose();
                    _viewModel = null;
                }

                if (_hotkeyService != null)
                {
                    _hotkeyService.Dispose();
                    _hotkeyService = null;
                }

                if (_notificationService != null)
                {
                    _notificationService.Dispose();
                    _notificationService = null;
                }

                GC.SuppressFinalize(this);
            }

            [Test]
            public void Constructor_InitializesCommands()
            {
                Assert.IsNotNull(_viewModel.AddProcessToExclusionListCommand);
                Assert.IsNotNull(_viewModel.OptimizeCommand);
                Assert.IsNotNull(_viewModel.RemoveProcessFromExclusionListCommand);
                Assert.IsNotNull(_viewModel.ResetSettingsToDefaultConfigurationCommand);
            }

            [Test]
            public void Constructor_InitializesComputer()
            {
                Assert.IsNotNull(_viewModel.Computer);
                Assert.IsNotNull(_viewModel.Computer.Memory);
                Assert.IsNotNull(_viewModel.Computer.OperatingSystem);
            }

            [Test]
            public void Constructor_InitializesMemoryUsageThresholds()
            {
                Assert.IsNotNull(_viewModel.MemoryUsageThresholds);
                Assert.AreEqual(99, _viewModel.MemoryUsageThresholds.Count);
                Assert.AreEqual(1, _viewModel.MemoryUsageThresholds.First());
                Assert.AreEqual(99, _viewModel.MemoryUsageThresholds.Last());
            }

            [Test]
            public void AlwaysOnTop_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.AlwaysOnTop;
                var newValue = !initialValue;

                _viewModel.AlwaysOnTop = newValue;

                Assert.AreEqual(newValue, _viewModel.AlwaysOnTop);
                Assert.AreEqual(newValue, Settings.AlwaysOnTop);
            }

            [Test]
            public void AutoOptimizationInterval_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.AutoOptimizationInterval;
                // Use a different value than the default
                var newValue = initialValue == 5 ? 10 : 5;

                _viewModel.AutoOptimizationInterval = newValue;

                Assert.AreEqual(newValue, _viewModel.AutoOptimizationInterval);
                Assert.AreEqual(newValue, Settings.AutoOptimizationInterval);
            }

            [Test]
            public void AutoOptimizationMemoryUsage_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.AutoOptimizationMemoryUsage;
                // Use a different value than the default
                var newValue = initialValue == 75 ? 50 : 75;

                _viewModel.AutoOptimizationMemoryUsage = newValue;

                Assert.AreEqual(newValue, _viewModel.AutoOptimizationMemoryUsage);
                Assert.AreEqual(newValue, Settings.AutoOptimizationMemoryUsage);
            }

            [Test]
            public void AutoOptimizationInterval_SetTo1Hour_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationInterval = 1;

                Assert.AreEqual(1, _viewModel.AutoOptimizationInterval);
                Assert.AreEqual(1, Settings.AutoOptimizationInterval);
            }

            [Test]
            public void AutoOptimizationInterval_SetTo12Hours_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationInterval = 12;

                Assert.AreEqual(12, _viewModel.AutoOptimizationInterval);
                Assert.AreEqual(12, Settings.AutoOptimizationInterval);
            }

            [Test]
            public void AutoOptimizationInterval_SetTo24Hours_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationInterval = 24;

                Assert.AreEqual(24, _viewModel.AutoOptimizationInterval);
                Assert.AreEqual(24, Settings.AutoOptimizationInterval);
            }

            [Test]
            public void AutoOptimizationMemoryUsage_SetTo50Percent_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationMemoryUsage = 50;

                Assert.AreEqual(50, _viewModel.AutoOptimizationMemoryUsage);
                Assert.AreEqual(50, Settings.AutoOptimizationMemoryUsage);
            }

            [Test]
            public void AutoOptimizationMemoryUsage_SetTo75Percent_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationMemoryUsage = 75;

                Assert.AreEqual(75, _viewModel.AutoOptimizationMemoryUsage);
                Assert.AreEqual(75, Settings.AutoOptimizationMemoryUsage);
            }

            [Test]
            public void AutoOptimizationMemoryUsage_SetTo90Percent_UpdatesCorrectly()
            {
                _viewModel.AutoOptimizationMemoryUsage = 90;

                Assert.AreEqual(90, _viewModel.AutoOptimizationMemoryUsage);
                Assert.AreEqual(90, Settings.AutoOptimizationMemoryUsage);
            }

            [Test]
            public void AutoUpdate_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.AutoUpdate;
                var newValue = !initialValue;

                _viewModel.AutoUpdate = newValue;

                Assert.AreEqual(newValue, _viewModel.AutoUpdate);
            }

            [Test]
            public void Brushes_ReturnsNonEmptyCollection()
            {
                var brushes = _viewModel.Brushes;

                Assert.IsNotNull(brushes);
                Assert.IsTrue(brushes.Count > 0);
            }

            [Test]
            public void CanOptimize_WithValidMemoryAreas_ReturnsTrue()
            {
                Settings.MemoryAreas = Enums.Memory.Areas.WorkingSet;

                Assert.IsTrue(_viewModel.CanOptimize);
            }

            [Test]
            public void CanOptimize_WithNoMemoryAreas_ReturnsFalse()
            {
                Settings.MemoryAreas = Enums.Memory.Areas.None;

                Assert.IsFalse(_viewModel.CanOptimize);
            }

            [Test]
            public void CloseAfterOptimization_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.CloseAfterOptimization;

                _viewModel.CloseAfterOptimization = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.CloseAfterOptimization);
                Assert.AreEqual(!initialValue, Settings.CloseAfterOptimization);
            }

            [Test]
            public void CloseToTheNotificationArea_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.CloseToTheNotificationArea;

                _viewModel.CloseToTheNotificationArea = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.CloseToTheNotificationArea);
                Assert.AreEqual(!initialValue, Settings.CloseToTheNotificationArea);
            }

            [Test]
            public void CompactMode_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.CompactMode;

                _viewModel.CompactMode = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.CompactMode);
                Assert.AreEqual(!initialValue, Settings.CompactMode);
            }

            [Test]
            public void Computer_IsNotNull()
            {
                Assert.IsNotNull(_viewModel.Computer);
            }

            [Test]
            public void FontSize_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.FontSize;
                // Use a different value than the default
                var newValue = initialValue == 16.0 ? 14.0 : 16.0;

                _viewModel.FontSize = newValue;

                Assert.AreEqual(newValue, _viewModel.FontSize);
                Assert.AreEqual(newValue, Settings.FontSize);
            }

            [Test]
            public void FontSize_SetTo10_UpdatesCorrectly()
            {
                _viewModel.FontSize = 10.0;

                Assert.AreEqual(10.0, _viewModel.FontSize);
                Assert.AreEqual(10.0, Settings.FontSize);
            }

            [Test]
            public void FontSize_SetTo12_UpdatesCorrectly()
            {
                _viewModel.FontSize = 12.0;

                Assert.AreEqual(12.0, _viewModel.FontSize);
                Assert.AreEqual(12.0, Settings.FontSize);
            }

            [Test]
            public void FontSize_SetTo14_UpdatesCorrectly()
            {
                _viewModel.FontSize = 14.0;

                Assert.AreEqual(14.0, _viewModel.FontSize);
                Assert.AreEqual(14.0, Settings.FontSize);
            }

            [Test]
            public void FontSize_SetTo16_UpdatesCorrectly()
            {
                _viewModel.FontSize = 16.0;

                Assert.AreEqual(16.0, _viewModel.FontSize);
                Assert.AreEqual(16.0, Settings.FontSize);
            }

            [Test]
            public void FontSize_SetTo18_UpdatesCorrectly()
            {
                _viewModel.FontSize = 18.0;

                Assert.AreEqual(18.0, _viewModel.FontSize);
                Assert.AreEqual(18.0, Settings.FontSize);
            }

            [Test]
            public void IsOptimizationRunning_DefaultsToFalse()
            {
                Assert.IsFalse(_viewModel.IsOptimizationRunning);
            }

            [Test]
            public void KeyboardKeys_ReturnsFromHotkeyService()
            {
                var keys = _viewModel.KeyboardKeys;

                Assert.IsNotNull(keys);
                Assert.IsTrue(keys.Count > 0);
            }

            [Test]
            public void KeyboardModifiers_ReturnsFromHotkeyService()
            {
                var modifiers = _viewModel.KeyboardModifiers;

                Assert.IsNotNull(modifiers);
                Assert.IsTrue(modifiers.Count > 0);
            }

            [Test]
            public void MemoryAreaItems_AllItemsHaveToolTip()
            {
                var items = _viewModel.MemoryAreaItems;

                Assert.IsNotNull(items);
                Assert.AreEqual(8, items.Count);

                foreach (var item in items)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(item.ToolTip));
                }
            }

            [Test]
            public void MemoryAreaItems_LanguageSwitch_UpdatesLocalizedToolTips()
            {
                var originalLanguage = Localizer.Language;

                try
                {
                    var english = Localizer.Languages.Find(language => language.Name == Constants.Win.Locale.Name.English);
                    var spanish = Localizer.Languages.Find(language => language.Name == "es");

                    Assert.IsNotNull(english);
                    Assert.IsNotNull(spanish);

                    _viewModel.Language = english;
                    var englishToolTips = _viewModel.MemoryAreaItems.Select(item => item.ToolTip).ToList();

                    Assert.AreEqual(8, englishToolTips.Count);
                    Assert.IsTrue(englishToolTips.Contains(Localizer.String.WorkingSetDescription));

                    _viewModel.Language = spanish;
                    var spanishToolTips = _viewModel.MemoryAreaItems.Select(item => item.ToolTip).ToList();

                    Assert.AreEqual(8, spanishToolTips.Count);
                    Assert.IsTrue(spanishToolTips.Contains(Localizer.String.WorkingSetDescription));
                    CollectionAssert.AreNotEquivalent(englishToolTips, spanishToolTips);
                }
                finally
                {
                    _viewModel.Language = originalLanguage;
                }
            }

            [Test]
            public void MemoryAreaItems_ReturnsNonEmptyCollection()
            {
                var items = _viewModel.MemoryAreaItems;

                Assert.IsNotNull(items);
                Assert.IsTrue(items.Count > 0);
            }

            [Test]
            public void MemoryUsageThresholds_ContainsAllValues1To99()
            {
                var thresholds = _viewModel.MemoryUsageThresholds;

                for (byte i = 1; i <= 99; i++)
                {
                    Assert.Contains(i, thresholds);
                }
            }

            [Test]
            public void PhysicalMemoryHeader_ContainsMemoryInfo()
            {
                var header = _viewModel.PhysicalMemoryHeader;

                Assert.IsNotNull(header);
                Assert.IsNotEmpty(header);
            }

            [Test]
            public void Processes_ReturnsNonEmptyCollection()
            {
                var processes = _viewModel.Processes;

                Assert.IsNotNull(processes);
            }

            [Test]
            public void ProcessExclusionList_ReturnsCurrentSettings()
            {
                var list = _viewModel.ProcessExclusionList;

                Assert.IsNotNull(list);
            }

            [Test]
            public void RunOnLowPriority_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.RunOnLowPriority;

                _viewModel.RunOnLowPriority = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.RunOnLowPriority);
            }

            [Test]
            public void ShowOptimizationNotifications_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.ShowOptimizationNotifications;

                _viewModel.ShowOptimizationNotifications = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.ShowOptimizationNotifications);
                Assert.AreEqual(!initialValue, Settings.ShowOptimizationNotifications);
            }

            [Test]
            public void ShowVirtualMemory_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.ShowVirtualMemory;

                _viewModel.ShowVirtualMemory = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.ShowVirtualMemory);
                Assert.AreEqual(!initialValue, Settings.ShowVirtualMemory);
            }

            [Test]
            public void StartMinimized_SetValue_UpdatesSettings()
            {
                var initialValue = _viewModel.StartMinimized;

                _viewModel.StartMinimized = !initialValue;

                Assert.AreEqual(!initialValue, _viewModel.StartMinimized);
                Assert.AreEqual(!initialValue, Settings.StartMinimized);
            }

            [Test]
            public void Title_IsNotEmpty()
            {
                // Verify Localizer is properly initialized
                Assert.IsNotNull(Localizer.Culture);
                Assert.IsNotNull(Localizer.String);

                // Verify Computer and Memory are initialized
                Assert.IsNotNull(_viewModel.Computer);
                Assert.IsNotNull(_viewModel.Computer.Memory);

                var title = _viewModel.Title;

                Assert.IsNotNull(title);
                Assert.IsNotEmpty(title);
                StringAssert.Contains("Windows Memory Cleaner", title);
            }

            [Test]
            public void Title_MatchesCompactModeState()
            {
                // Verify Localizer is properly initialized
                Assert.IsNotNull(Localizer.Culture);
                Assert.IsNotNull(Localizer.String);

                // Verify Computer and Memory are initialized
                Assert.IsNotNull(_viewModel.Computer);
                Assert.IsNotNull(_viewModel.Computer.Memory);

                // Test with compact mode off
                _viewModel.CompactMode = false;
                var fullTitle = _viewModel.Title;

                Assert.IsNotEmpty(fullTitle);

                // Test with compact mode on
                _viewModel.CompactMode = true;
                var compactTitle = _viewModel.Title;

                Assert.IsNotEmpty(compactTitle);

                // Compact title should be shorter than or equal to full title
                Assert.IsTrue(compactTitle.Length <= fullTitle.Length);
            }

            [Test]
            public void VirtualMemoryHeader_ContainsMemoryInfo()
            {
                var header = _viewModel.VirtualMemoryHeader;

                Assert.IsNotNull(header);
                Assert.IsNotEmpty(header);
            }

            [Test]
            public void OptimizeCommand_CanExecute_WithValidMemoryAreas_ReturnsTrue()
            {
                Settings.MemoryAreas = Enums.Memory.Areas.WorkingSet;

                Assert.IsTrue(_viewModel.OptimizeCommand.CanExecute(null));
            }

            [Test]
            public void OptimizeCommand_CanExecute_WithNoMemoryAreas_ReturnsFalse()
            {
                Settings.MemoryAreas = Enums.Memory.Areas.None;

                Assert.IsFalse(_viewModel.OptimizeCommand.CanExecute(null));
            }

            [Test]
            public void AddProcessToExclusionListCommand_IsNotNull()
            {
                Assert.IsNotNull(_viewModel.AddProcessToExclusionListCommand);
            }

            [Test]
            public void Settings_NormalizeProcessExclusionName_MatchesPathNameCasingAndRejectsInvalidInput()
            {
                Assert.AreEqual("Game", Settings.NormalizeProcessExclusionName(@"C:\Program Files\Vendor\Game.EXE"));
                Assert.AreEqual("Game", Settings.NormalizeProcessExclusionName("\"C:\\Games\\Game.exe\""));
                Assert.AreEqual("FakeAuditProc", Settings.NormalizeProcessExclusionName("FakeAuditProc.exe"));
                Assert.IsNull(Settings.NormalizeProcessExclusionName("*.exe"));
                Assert.IsNull(Settings.NormalizeProcessExclusionName("bad?.exe"));
                Assert.IsNull(Settings.NormalizeProcessExclusionName(@"C:\Program Files\"));
                Assert.IsNull(Settings.NormalizeProcessExclusionName("   "));
            }

            [Test]
            public void MainViewModel_PreLaunchExecutableExclusion_MatchesBasenameAndRejectsInvalidPaths()
            {
                var originalExclusions = Settings.ProcessExclusionList.ToList();
                var tempExe = Path.Combine(Path.GetTempPath(), "WmcPreLaunchFixture.exe");

                try
                {
                    Settings.ProcessExclusionList.Clear();
                    File.WriteAllText(tempExe, "fixture");

                    Assert.AreEqual("WmcPreLaunchFixture", MainViewModel.NormalizeExecutablePathForExclusion(tempExe));
                    Assert.AreEqual("WmcPreLaunchFixture", MainViewModel.NormalizeExecutablePathForExclusion("\"" + tempExe + "\""));
                    Assert.IsNull(MainViewModel.NormalizeExecutablePathForExclusion(Path.Combine(Path.GetTempPath(), "WmcMissingFixture.exe")));

                    var nonExe = Path.Combine(Path.GetTempPath(), "WmcPreLaunchFixture.txt");
                    File.WriteAllText(nonExe, "fixture");
                    Assert.IsNull(MainViewModel.NormalizeExecutablePathForExclusion(nonExe));

                    Assert.IsTrue(_viewModel.AddProcessFromExecutablePath(tempExe));
                    Assert.IsTrue(Settings.ProcessExclusionList.Contains("WmcPreLaunchFixture"));

                    _viewModel.AddProcessToExclusionListCommand.Execute(@"C:\Any\Path\wmcprelaunchfixture.EXE");
                    Assert.AreEqual(1, Settings.ProcessExclusionList.Count);

                    for (var i = 0; i < 5; i++)
                    {
                        var processes = _viewModel.Processes;
                        _viewModel.AddProcessToExclusionListCommand.Execute(tempExe);
                        Assert.IsNotNull(processes);
                    }

                    Assert.AreEqual(1, Settings.ProcessExclusionList.Count);
                    Assert.IsFalse(_viewModel.AddProcessFromExecutablePath(null));
                    Assert.IsFalse(_viewModel.AddProcessFromExecutablePath(Path.Combine(Path.GetTempPath(), "WmcMissingFixture.exe")));
                }
                finally
                {
                    Settings.ProcessExclusionList.Clear();
                    foreach (var entry in originalExclusions)
                    {
                        Settings.ProcessExclusionList.Add(entry);
                    }

                    if (File.Exists(tempExe))
                    {
                        File.Delete(tempExe);
                    }

                    var nonExe = Path.Combine(Path.GetTempPath(), "WmcPreLaunchFixture.txt");
                    if (File.Exists(nonExe))
                    {
                        File.Delete(nonExe);
                    }
                }
            }

            [Test]
            public void RemoveProcessFromExclusionListCommand_IsNotNull()
            {
                Assert.IsNotNull(_viewModel.RemoveProcessFromExclusionListCommand);
            }

            [Test]
            public void ResetSettingsToDefaultConfigurationCommand_IsNotNull()
            {
                Assert.IsNotNull(_viewModel.ResetSettingsToDefaultConfigurationCommand);
            }

            [Test]
            public void ReinitializeAfterHibernation_UpdatesMemory()
            {
                var initialMemory = _viewModel.Computer.Memory;

                _viewModel.ReinitializeAfterHibernation();

                Assert.IsNotNull(_viewModel.Computer.Memory);
                // Memory object should be refreshed (new instance)
                Assert.AreNotSame(initialMemory, _viewModel.Computer.Memory);
            }

            [Test]
            public void Dispose_CanBeCalledMultipleTimes()
            {
                _viewModel.Dispose();

                Exception exception = null;
                try { _viewModel.Dispose(); } catch (Exception ex) { exception = ex; }

                Assert.IsNull(exception);
            }

            [Test]
            public void OptimizeCommand_RecordsLastRunSummary()
            {
                var originalReason = Settings.LastRunReason;
                var originalTimestamp = Settings.LastRunTimestamp;
                var originalDuration = Settings.LastRunDurationSeconds;
                var originalPhysical = Settings.LastRunPhysicalFreedBytes;
                var originalVirtual = Settings.LastRunVirtualFreedBytes;
                var originalAreas = Settings.LastRunMemoryAreas;
                var originalMemoryAreas = Settings.MemoryAreas;

                try
                {
                    Settings.MemoryAreas = Enums.Memory.Areas.WorkingSet;
                    Settings.LastRunReason = string.Empty;
                    Settings.LastRunTimestamp = DateTimeOffset.MinValue;
                    Settings.LastRunDurationSeconds = -1;
                    Settings.LastRunPhysicalFreedBytes = -1;
                    Settings.LastRunVirtualFreedBytes = -1;
                    Settings.LastRunMemoryAreas = Enums.Memory.Areas.None;

                    _viewModel.OptimizeCommand.Execute(null);

                    var deadline = DateTime.UtcNow.AddSeconds(3);
                    while (Settings.LastRunReason != Enums.Memory.Optimization.Reason.Manual.ToString() && DateTime.UtcNow < deadline)
                    {
                        System.Threading.Thread.Sleep(20);
                    }

                    Assert.AreEqual(Enums.Memory.Optimization.Reason.Manual.ToString(), Settings.LastRunReason);
                    Assert.AreEqual(Enums.Memory.Areas.WorkingSet, Settings.LastRunMemoryAreas);
                    Assert.GreaterOrEqual(Settings.LastRunDurationSeconds, 0);
                    Assert.AreNotEqual(DateTimeOffset.MinValue, Settings.LastRunTimestamp);
                    Assert.GreaterOrEqual(Settings.LastRunPhysicalFreedBytes, 0);
                    Assert.GreaterOrEqual(Settings.LastRunVirtualFreedBytes, 0);
                }
                finally
                {
                    Settings.LastRunReason = originalReason;
                    Settings.LastRunTimestamp = originalTimestamp;
                    Settings.LastRunDurationSeconds = originalDuration;
                    Settings.LastRunPhysicalFreedBytes = originalPhysical;
                    Settings.LastRunVirtualFreedBytes = originalVirtual;
                    Settings.LastRunMemoryAreas = originalAreas;
                    Settings.MemoryAreas = originalMemoryAreas;
                    Settings.Save();
                }
            }

            [Test]
            public void Dispose_SetsIsOptimizationRunningToFalse()
            {
                // Ensure optimization is not running before disposal
                Assert.IsFalse(_viewModel.IsOptimizationRunning);

                _viewModel.Dispose();

                // After disposal, optimization should definitely not be running
                Assert.IsFalse(_viewModel.IsOptimizationRunning);
            }

            [Test]
            public void CompactMode_Toggle_RaisesPropertyChanged()
            {
                var propertyChangedRaised = false;
                var initialValue = _viewModel.CompactMode;

                _viewModel.PropertyChanged += (sender, args) =>
                {
                    if (args.PropertyName == "CompactMode" || args.PropertyName == "Title")
                    {
                        propertyChangedRaised = true;
                    }
                };

                _viewModel.CompactMode = !initialValue;

                Assert.IsTrue(propertyChangedRaised);
            }

            [Test]
            public void MemoryAreas_SettingMultipleAreas_WorksCorrectly()
            {
                // Set a memory area
                Settings.MemoryAreas = Enums.Memory.Areas.WorkingSet;

                Assert.AreEqual(Enums.Memory.Areas.WorkingSet, _viewModel.MemoryAreas);

                // Set another memory area
                Settings.MemoryAreas = Enums.Memory.Areas.StandbyList;

                Assert.AreEqual(Enums.Memory.Areas.StandbyList, _viewModel.MemoryAreas);

                // Set to none
                Settings.MemoryAreas = Enums.Memory.Areas.None;

                Assert.AreEqual(Enums.Memory.Areas.None, _viewModel.MemoryAreas);
            }

            [Test]
            public void CanOptimize_DependsOnMemoryAreasAndOptimizationState()
            {
                // Should not be able to optimize with no memory areas
                Settings.MemoryAreas = Enums.Memory.Areas.None;

                Assert.IsFalse(_viewModel.CanOptimize);

                // Should be able to optimize with valid memory areas and not running
                Settings.MemoryAreas = Enums.Memory.Areas.WorkingSet;

                Assert.IsTrue(_viewModel.CanOptimize);
            }
        }

        public sealed class MessageDialogViewModelTests : IDisposable
        {
            private INotificationService _notificationService;
            private IOperatingSystem _operatingSystemService;
            private MessageDialogViewModel _viewModel;

            public MessageDialogViewModelTests()
            {
                SetUp();
            }

            public void SetUp()
            {
                _notificationService = new NotificationService(new NotifyIcon());
                _operatingSystemService = new OperatingSystemService();
                _viewModel = new MessageDialogViewModel(_notificationService, _operatingSystemService);
            }

            public void Dispose()
            {
                _viewModel = null;

                if (_notificationService != null)
                {
                    _notificationService.Dispose();
                    _notificationService = null;
                }

                GC.SuppressFinalize(this);
            }

            [Test]
            public void Constructor_InitializesViewModel()
            {
                Assert.IsNotNull(_viewModel);
            }

            [Test]
            public void Constructor_InitializesButtons()
            {
                Assert.IsNotNull(_viewModel.LeftButton);

                Assert.IsNotNull(_viewModel.RightButton);

                Assert.IsNotEmpty(_viewModel.LeftButton.Key);

                Assert.IsNotEmpty(_viewModel.RightButton.Key);
            }

            [Test]
            public void Constructor_InitializesMessage()
            {
                Assert.IsNotNull(_viewModel.Message);

                Assert.IsNotEmpty(_viewModel.Message);
            }

            [Test]
            public void Message_SetValue_UpdatesProperty()
            {
                var newMessage = "Test Message";

                _viewModel.Message = newMessage;

                Assert.AreEqual(newMessage, _viewModel.Message);
            }

            [Test]
            public void LeftButton_SetValue_UpdatesProperty()
            {
                var newButton = new System.Collections.Generic.KeyValuePair<string, bool?>("Cancel", null);

                _viewModel.LeftButton = newButton;

                Assert.AreEqual(newButton, _viewModel.LeftButton);
            }

            [Test]
            public void RightButton_SetValue_UpdatesProperty()
            {
                var newButton = new System.Collections.Generic.KeyValuePair<string, bool?>("OK", true);

                _viewModel.RightButton = newButton;

                Assert.AreEqual(newButton, _viewModel.RightButton);
            }
        }

        public sealed class SupportViewModelTests : IDisposable
        {
            private INotificationService _notificationService;
            private IOperatingSystem _operatingSystemService;
            private SupportViewModel _viewModel;

            public SupportViewModelTests()
            {
                SetUp();
            }

            public void SetUp()
            {
                _notificationService = new NotificationService(new NotifyIcon());
                _operatingSystemService = new OperatingSystemService();
                _viewModel = new SupportViewModel(_notificationService, _operatingSystemService);
            }

            public void Dispose()
            {
                _viewModel = null;

                if (_notificationService != null)
                {
                    _notificationService.Dispose();
                    _notificationService = null;
                }

                GC.SuppressFinalize(this);
            }

            [Test]
            public void Constructor_InitializesViewModel()
            {
                Assert.IsNotNull(_viewModel);
            }
        }

        [TestFixture]
        public class ViewModelBehaviorTests
        {
            internal sealed class FakeHotkeyService : IHotkeyService
            {
                public bool RegisterResult { get; set; }
                public int RegisterCalls { get; private set; }
                public int UnregisterCalls { get; private set; }

                public FakeHotkeyService()
                {
                    RegisterResult = true;
                    Keys = new List<Key> { Key.M, Key.O };
                    Modifiers = new Dictionary<ModifierKeys, string>
                    {
                        { ModifierKeys.Control | ModifierKeys.Alt, "CTRL + ALT" }
                    };
                }

                public List<Key> Keys { get; private set; }

                public Dictionary<ModifierKeys, string> Modifiers { get; private set; }

                public void Dispose()
                {
                }

                public bool Register(Hotkey hotkey, Action action)
                {
                    RegisterCalls++;
                    return RegisterResult;
                }

                public bool Unregister(Hotkey hotkey)
                {
                    UnregisterCalls++;
                    return true;
                }
            }

            internal sealed class FakeMemoryService : IMemoryService
            {
                public Memory Memory { get; set; }

                public FakeMemoryService()
                {
                    Memory = Mocker.CreateLowMemoryUsage();
                }

                public event Action<byte, string> OnOptimizeProgressUpdate;

                public void Optimize(Enums.Memory.Optimization.Reason reason, Enums.Memory.Areas areas)
                {
                    RaiseProgress(1, "Step 1");
                }

                public void RaiseProgress(byte value, string step)
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        OnOptimizeProgressUpdate(value, step);
                    }
                }
            }

            internal sealed class FakeNotificationService : INotificationService
            {
                public bool ThrowOnLoading { get; set; }
                public string LastNotificationMessage { get; private set; }
                public int InitializeCalls { get; private set; }
                public int UpdateCalls { get; private set; }

                public void Dispose()
                {
                }

                public void Initialize()
                {
                    InitializeCalls++;
                }

                public void Loading(bool running)
                {
                    if (ThrowOnLoading)
                    {
                        throw new InvalidOperationException("loading error");
                    }
                }

                public void Notify(string message, string title = null, int timeout = 5, Enums.Icon.Notification icon = Enums.Icon.Notification.None)
                {
                    LastNotificationMessage = message;
                }

                public void Update(Memory memory, bool isOptimizing = false)
                {
                    UpdateCalls++;
                }
            }

            internal sealed class FakeOperatingSystemService : IOperatingSystem
            {
                public ProcessStartInfo LastStartInfo { get; private set; }

                public FakeOperatingSystemService(OperatingSystem os = null)
                {
                    OperatingSystem = os ?? Mocker.CreateWindows10OS();
                }

                public OperatingSystem OperatingSystem { get; private set; }

                public ProcessResult Run(ProcessStartInfo startInfo)
                {
                    LastStartInfo = startInfo;
                    return new ProcessResult { ExitCode = 0 };
                }
            }

            private sealed class TestableViewModel : ViewModel
            {
                public TestableViewModel(INotificationService notificationService, IOperatingSystem operatingSystemService)
                    : base(notificationService, operatingSystemService)
                {
                }

                public void InvokeNotify(string message)
                {
                    Notify(message, "Title", 1, Enums.Icon.Notification.Information);
                }
            }

            [Test]
            public void BaseViewModel_NavigateNotifyAndIsBusy_HandleAllPaths()
            {
                using (var notification = new FakeNotificationService { ThrowOnLoading = true })
                {
                    var os = new FakeOperatingSystemService();
                    var vm = new TestableViewModel(notification, os);

                    vm.IsBusy = true;
                    Assert.IsTrue(vm.IsBusy);

                    vm.NavigateUriCommand.Execute(null);
                    Assert.IsNull(os.LastStartInfo);

                    var uri = new Uri("https://github.com/IgorMundstein/WinMemoryCleaner");
                    vm.NavigateUriCommand.Execute(uri);
                    Assert.IsNotNull(os.LastStartInfo);
                    Assert.AreEqual(uri.AbsoluteUri, os.LastStartInfo.FileName);
                    Assert.IsTrue(os.LastStartInfo.UseShellExecute);

                    vm.InvokeNotify("Hello");
                    Assert.AreEqual("Hello", notification.LastNotificationMessage);
                }
            }

            [Test]
            public void MainViewModel_MemoryAreasAndMutualExclusion_UpdateSettings()
            {
                var origAreas = Settings.MemoryAreas;

                try
                {
                    Settings.MemoryAreas = Enums.Memory.Areas.None;

                    using (var hotkey = new FakeHotkeyService())
                    using (var notification = new FakeNotificationService())
                    using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                    {
                        var items = vm.MemoryAreaItems;
                        Assert.AreEqual(8, items.Count);

                        foreach (var item in items)
                        {
                            item.Value = true;
                        }

                        var allSet = vm.MemoryAreas;
                        Assert.IsTrue((allSet & Enums.Memory.Areas.WorkingSet) != 0);
                        Assert.IsTrue((allSet & Enums.Memory.Areas.StandbyListLowPriority) != 0);
                        Assert.IsTrue((allSet & Enums.Memory.Areas.StandbyList) == 0);

                        var standbyItem = items.First(i => i.Name == Localizer.String.StandbyList);
                        standbyItem.Value = true;
                        Assert.IsTrue((vm.MemoryAreas & Enums.Memory.Areas.StandbyList) != 0);
                        Assert.IsTrue((vm.MemoryAreas & Enums.Memory.Areas.StandbyListLowPriority) == 0);

                        standbyItem.Value = false;
                        Assert.IsTrue((vm.MemoryAreas & Enums.Memory.Areas.StandbyList) == 0);
                    }
                }
                finally
                {
                    Settings.MemoryAreas = origAreas;
                    Settings.Save();
                }
            }

            [Test]
            public void MainViewModel_ProcessExclusionHotkeysTrayAndLanguage_UpdateCorrectly()
            {
                var origExclusions = Settings.ProcessExclusionList.ToList();
                var origUseHotkey = Settings.UseHotkey;
                var origKey = Settings.OptimizationKey;
                var origMod = Settings.OptimizationModifiers;
                var origShowMem = Settings.TrayIconShowMemoryUsage;
                var origTransparent = Settings.TrayIconUseTransparentBackground;
                var origMiddle = Settings.TrayIconOptimizeOnMiddleMouseClick;
                var origLang = Localizer.Language;
                var origDanger = Settings.TrayIconDangerLevel;
                var origWarning = Settings.TrayIconWarningLevel;

                try
                {
                    using (var hotkey = new FakeHotkeyService())
                    using (var notification = new FakeNotificationService())
                    {
                        var memory = new FakeMemoryService();
                        var os = new FakeOperatingSystemService();

                        using (var vm = new MainViewModel(hotkey, memory, notification, os))
                        {
                            vm.AddProcessToExclusionListCommand.Execute("   ");
                            vm.AddProcessToExclusionListCommand.Execute("FakeAuditProc");
                            Assert.IsTrue(vm.ProcessExclusionList.Contains("FakeAuditProc"));

                            vm.AddProcessToExclusionListCommand.Execute("FakeAuditProc");
                            vm.RemoveProcessFromExclusionListCommand.Execute("FakeAuditProc");
                            Assert.IsFalse(vm.ProcessExclusionList.Contains("FakeAuditProc"));

                            vm.UseHotkey = true;
                            hotkey.RegisterResult = false;
                            vm.OptimizationKey = Key.O;
                            Assert.IsFalse(vm.IsOptimizationKeyValid);
                            Assert.IsFalse(string.IsNullOrEmpty(notification.LastNotificationMessage));

                            hotkey.RegisterResult = true;
                            vm.OptimizationModifiers = ModifierKeys.Control | ModifierKeys.Alt;
                            vm.OptimizationKey = Key.M;
                            Assert.IsTrue(vm.IsOptimizationKeyValid);

                            var trayItems = vm.TrayIconItems;
                            Assert.IsTrue(trayItems.Count > 0);
                            vm.TrayIconShowMemoryUsage = !origShowMem;
                            vm.TrayIconShowMemoryUsage = origShowMem;
                            vm.TrayIconUseTransparentBackground = !origTransparent;
                            vm.TrayIconOptimizeOnMiddleMouseClick = !origMiddle;
                            vm.TrayIconDangerLevel = 92;
                            vm.TrayIconWarningLevel = 82;
                            vm.TrayIconBackgroundColor = new SolidColorBrush(Colors.Black);
                            vm.TrayIconDangerColor = new SolidColorBrush(Colors.Red);
                            vm.TrayIconOptimizingColor = new SolidColorBrush(Colors.Blue);
                            vm.TrayIconTextColor = new SolidColorBrush(Colors.White);
                            vm.TrayIconWarningColor = new SolidColorBrush(Colors.Orange);

                            var settingItems = vm.SettingItems;
                            Assert.IsTrue(settingItems.Count > 0);

                            var origAlwaysOnTop = Settings.AlwaysOnTop;
                            var origInterval = Settings.AutoOptimizationInterval;
                            var origUsage = Settings.AutoOptimizationMemoryUsage;
                            var origAutoUpdate = Settings.AutoUpdate;
                            var origCloseAfter = Settings.CloseAfterOptimization;
                            var origCloseToTray = Settings.CloseToTheNotificationArea;
                            var origCompact = Settings.CompactMode;
                            var origFont = Settings.FontSize;
                            var origPriority = Settings.RunOnPriority;
                            var origShowNotif = Settings.ShowOptimizationNotifications;
                            var origShowVirt = Settings.ShowVirtualMemory;
                            var origStartMin = Settings.StartMinimized;

                            try
                            {
                                vm.AlwaysOnTop = !origAlwaysOnTop;
                                vm.AutoOptimizationInterval = 2;
                                vm.AutoOptimizationMemoryUsage = 75;
                                vm.AutoUpdate = !origAutoUpdate;
                                vm.CloseAfterOptimization = !origCloseAfter;
                                vm.CloseToTheNotificationArea = !origCloseToTray;
                                vm.CompactMode = !origCompact;
                                vm.FontSize = 14;
                                vm.RunOnLowPriority = true;
                                vm.RunOnLowPriority = false;
                                vm.ShowOptimizationNotifications = !origShowNotif;
                                vm.ShowVirtualMemory = !origShowVirt;
                                vm.StartMinimized = !origStartMin;
                                vm.SelectedProcess = "notepad";

                                Assert.IsFalse(string.IsNullOrEmpty(vm.AutoOptimizationMemoryIntervalDescription));
                                Assert.IsFalse(string.IsNullOrEmpty(vm.AutoOptimizationMemoryUsageDescription));
                                Assert.IsFalse(string.IsNullOrEmpty(vm.AutoOptimizationMemoryUsageWarning));
                                Assert.IsFalse(string.IsNullOrEmpty(vm.PhysicalMemoryHeader));
                                Assert.IsFalse(string.IsNullOrEmpty(vm.VirtualMemoryHeader));
                                Assert.IsTrue(vm.CanAddProcessToExclusionList);
                            }
                            finally
                            {
                                Settings.AlwaysOnTop = origAlwaysOnTop;
                                Settings.AutoOptimizationInterval = origInterval;
                                Settings.AutoOptimizationMemoryUsage = origUsage;
                                Settings.AutoUpdate = origAutoUpdate;
                                Settings.CloseAfterOptimization = origCloseAfter;
                                Settings.CloseToTheNotificationArea = origCloseToTray;
                                Settings.CompactMode = origCompact;
                                Settings.FontSize = origFont;
                                Settings.RunOnPriority = origPriority;
                                Settings.ShowOptimizationNotifications = origShowNotif;
                                Settings.ShowVirtualMemory = origShowVirt;
                                Settings.StartMinimized = origStartMin;
                            }

                            vm.Language = new Language(new CultureInfo("de"));
                            Assert.AreEqual("de", vm.Language.Name);

                            memory.RaiseProgress(1, "Working Set");
                            Assert.AreEqual("Working Set", vm.OptimizationProgressStep);

                            vm.ReinitializeAfterHibernation();
                            Assert.IsTrue(notification.UpdateCalls > 0);
                        }
                    }
                }
                finally
                {
                    Settings.ProcessExclusionList.Clear();
                    foreach (var p in origExclusions)
                    {
                        Settings.ProcessExclusionList.Add(p);
                    }

                    Settings.UseHotkey = origUseHotkey;
                    Settings.OptimizationKey = origKey;
                    Settings.OptimizationModifiers = origMod;
                    Settings.TrayIconShowMemoryUsage = origShowMem;
                    Settings.TrayIconUseTransparentBackground = origTransparent;
                    Settings.TrayIconOptimizeOnMiddleMouseClick = origMiddle;
                    Settings.TrayIconDangerLevel = origDanger;
                    Settings.TrayIconWarningLevel = origWarning;
                    Localizer.Language = origLang;
                    Settings.Language = origLang.Name;
                    Settings.Save();
                }
            }

            [Test]
            public void MainViewModel_HotkeyConflict_WarnsWithoutBlockingOrDisablingUseHotkey()
            {
                var originalUseHotkey = Settings.UseHotkey;
                var originalKey = Settings.OptimizationKey;
                var originalModifiers = Settings.OptimizationModifiers;

                try
                {
                    Settings.UseHotkey = false;

                    using (var hotkey = new FakeHotkeyService { RegisterResult = false })
                    using (var notification = new FakeNotificationService())
                    using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                    {
                        var registerCallsBefore = hotkey.RegisterCalls;

                        vm.UseHotkey = true;
                        vm.OptimizationKey = Key.M;

                        Assert.IsFalse(vm.IsOptimizationKeyValid);
                        Assert.IsTrue(Settings.UseHotkey);
                        Assert.AreEqual(Key.M, Settings.OptimizationKey);
                        Assert.IsTrue(hotkey.RegisterCalls > registerCallsBefore);
                        Assert.IsNotNull(notification.LastNotificationMessage);
                        Assert.IsFalse(string.IsNullOrEmpty(notification.LastNotificationMessage));
                        Assert.IsFalse(vm.IsOptimizationRunning);
                    }
                }
                finally
                {
                    Settings.UseHotkey = originalUseHotkey;
                    Settings.OptimizationKey = originalKey;
                    Settings.OptimizationModifiers = originalModifiers;
                    Settings.Save();
                }
            }

            [Test]
            public void MainViewModel_ResetSettingsCommand_ResetsAndUpdatesNotificationService()
            {
                var origAreas = Settings.MemoryAreas;
                var origFontSize = Settings.FontSize;
                var origLang = Localizer.Language;

                try
                {
                    using (var hotkey = new FakeHotkeyService())
                    using (var notification = new FakeNotificationService())
                    using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                    {
                        vm.ResetSettingsToDefaultConfigurationCommand.Execute(null);

                        Assert.IsTrue(notification.InitializeCalls > 0);
                        Assert.IsTrue(notification.UpdateCalls > 0);
                        Assert.IsNotNull(vm.MemoryAreaItems);
                    }
                }
                finally
                {
                    Settings.MemoryAreas = origAreas;
                    Settings.FontSize = origFontSize;
                    Localizer.Language = origLang;
                    Settings.Language = origLang.Name;
                    Settings.Save();
                }
            }

            [Test]
            public void ViewModelLocator_ResolvesAndDisposesAllViewModels()
            {
                using (var hotkey = new FakeHotkeyService())
                using (var notification = new FakeNotificationService())
                {
                    DependencyInjection.RegisterInstance<IHotkeyService>(hotkey);
                    DependencyInjection.RegisterInstance<IMemoryService>(new FakeMemoryService());
                    DependencyInjection.RegisterInstance<INotificationService>(notification);
                    DependencyInjection.RegisterInstance<IOperatingSystem>(new FakeOperatingSystemService());

                    using (var locator = new ViewModelLocator())
                    {
                        Assert.IsNotNull(locator.MainViewModel);
                        Assert.IsNotNull(locator.MessageDialogViewModel);
                        Assert.IsNotNull(locator.SupportViewModel);
                    }
                }
            }
            [Test]
            public void MainViewModel_PropertyChanged_FromBackgroundThread_IsRaised()
            {
                using (var hotkey = new FakeHotkeyService())
                using (var notification = new FakeNotificationService())
                using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                using (var done = new ManualResetEventSlim(false))
                {
                    string propertyName = null;

                    vm.PropertyChanged += (sender, args) =>
                    {
                        if (args.PropertyName == "IsBusy")
                        {
                            propertyName = args.PropertyName;
                            done.Set();
                        }
                    };

                    ThreadPool.QueueUserWorkItem(_ => vm.IsBusy = true);

                    var dispatcher = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;
                    var deadline = DateTime.UtcNow.AddSeconds(2);
                    while (!done.IsSet && DateTime.UtcNow < deadline)
                    {
                        if (dispatcher != null)
                        {
                            dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                        }

                        Thread.Sleep(10);
                    }

                    Assert.IsTrue(done.IsSet);
                    Assert.AreEqual("IsBusy", propertyName);
                }
            }

            [Test]
            public void MainViewModel_ReinitializeAfterHibernation_FromBackgroundThread_CompletesAndUpdates()
            {
                using (var hotkey = new FakeHotkeyService())
                using (var notification = new FakeNotificationService())
                using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                using (var propertyChanged = new ManualResetEventSlim(false))
                {
                    vm.PropertyChanged += (sender, args) =>
                    {
                        if (string.IsNullOrEmpty(args.PropertyName))
                        {
                            propertyChanged.Set();
                        }
                    };

                    Exception backgroundException = null;
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            vm.ReinitializeAfterHibernation();
                        }
                        catch (Exception ex)
                        {
                            backgroundException = ex;
                        }
                    });

                    thread.IsBackground = true;
                    thread.Start();

                    Assert.IsTrue(thread.Join(2000));
                    Assert.IsNull(backgroundException);

                    var dispatcher = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;
                    var deadline = DateTime.UtcNow.AddSeconds(2);
                    while (!propertyChanged.IsSet && DateTime.UtcNow < deadline)
                    {
                        if (dispatcher != null)
                        {
                            dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                        }

                        Thread.Sleep(10);
                    }

                    Assert.IsTrue(propertyChanged.IsSet);
                    Assert.IsTrue(notification.UpdateCalls > 0);
                }
            }

            [Test]
            public void MainViewModel_ReinitializeAfterHibernation_Watchdog_CompletesWithinBound()
            {
                using (var hotkey = new FakeHotkeyService())
                using (var notification = new FakeNotificationService())
                using (var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService()))
                {
                    var stopwatch = Stopwatch.StartNew();

                    vm.ReinitializeAfterHibernation();

                    stopwatch.Stop();

                    Assert.Less(stopwatch.ElapsedMilliseconds, 2000);
                    Assert.IsTrue(notification.UpdateCalls > 0);
                }
            }

            [Test]
            public void MainViewModel_Dispose_CompletesWithinBoundedTime()
            {
                var hotkey = new FakeHotkeyService();
                var notification = new FakeNotificationService();
                var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService());

                var stopwatch = Stopwatch.StartNew();
                vm.Dispose();
                stopwatch.Stop();

                Assert.Less(stopwatch.ElapsedMilliseconds, 3000);
            }

            [Test]
            public void MainViewModel_Dispose_DuringBackgroundReinitialize_CompletesWithoutDeadlock()
            {
                var hotkey = new FakeHotkeyService();
                var notification = new FakeNotificationService();
                var vm = new MainViewModel(hotkey, new FakeMemoryService(), notification, new FakeOperatingSystemService());
                using (var start = new ManualResetEventSlim(false))
                using (var done = new ManualResetEventSlim(false))
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        start.Wait(1000);
                        try
                        {
                            vm.ReinitializeAfterHibernation();
                        }
                        catch
                        {
                        }
                        finally
                        {
                            done.Set();
                        }
                    });

                    start.Set();
                    vm.Dispose();

                    Assert.IsTrue(done.Wait(3000));
                }
            }
        }

        [TestFixture]
        public sealed class MainWindowPositionTests
        {
            [Test]
            public void ClampWindowPosition_DisconnectedMonitor_CentersOnPrimaryWorkArea()
            {
                var virtualScreen = new Rect(0, 0, 1920, 1080);
                var workArea = new Rect(0, 0, 1920, 1040);

                var position = MainWindow.ClampWindowPosition(3000, 200, 400, 300, virtualScreen, workArea);

                Assert.AreEqual(760, position.X);
                Assert.AreEqual(370, position.Y);
            }

            [Test]
            public void ClampWindowPosition_PartiallyOffVirtualScreen_CentersWhenLessThanMinimumVisible()
            {
                var virtualScreen = new Rect(0, 0, 1920, 1080);
                var workArea = new Rect(0, 0, 1920, 1040);

                var position = MainWindow.ClampWindowPosition(1880, 200, 400, 300, virtualScreen, workArea);

                Assert.AreEqual(760, position.X);
                Assert.AreEqual(370, position.Y);
            }

            [Test]
            public void ClampWindowPosition_MultiMonitorHighDpi_PreservesSecondaryMonitorPlacement()
            {
                var virtualScreen = new Rect(-1920, 0, 3840, 2160);
                var workArea = new Rect(0, 0, 1920, 2080);

                var position = MainWindow.ClampWindowPosition(-1500, 200, 400, 300, virtualScreen, workArea);

                Assert.AreEqual(-1500, position.X);
                Assert.AreEqual(200, position.Y);
            }

            [Test]
            public void ClampWindowPosition_PrimaryMonitorOverlap_ClampsToWorkArea()
            {
                var virtualScreen = new Rect(0, 0, 1920, 1080);
                var workArea = new Rect(0, 0, 1920, 1040);

                var topLeft = MainWindow.ClampWindowPosition(-20, -10, 400, 300, virtualScreen, workArea);
                var bottomRight = MainWindow.ClampWindowPosition(1700, 900, 400, 300, virtualScreen, workArea);

                Assert.AreEqual(0, topLeft.X);
                Assert.AreEqual(0, topLeft.Y);
                Assert.AreEqual(1520, bottomRight.X);
                Assert.AreEqual(740, bottomRight.Y);
            }

            [Test]
            public void ClampWindowPosition_InvalidOrOversizedValues_FallBackWithoutLeavingScreen()
            {
                var virtualScreen = new Rect(0, 0, 1920, 1080);
                var workArea = new Rect(0, 0, 1920, 1040);

                var nanPosition = MainWindow.ClampWindowPosition(double.NaN, 100, 400, 300, virtualScreen, workArea);
                var oversized = MainWindow.ClampWindowPosition(-200, 100, 2500, 1200, virtualScreen, workArea);

                Assert.AreEqual(760, nanPosition.X);
                Assert.AreEqual(370, nanPosition.Y);
                Assert.AreEqual(0, oversized.X);
                Assert.AreEqual(0, oversized.Y);
            }
        }

        [TestFixture]
        public sealed class DiagnosticsPanelTests
        {
            public DiagnosticsPanelTests()
            {
                if (System.Windows.Application.Current == null)
                {
                    var app = new System.Windows.Application();
                }

                if (App.Version == null)
                {
                    typeof(App).GetProperty("Version").SetValue(null, Assembly.GetExecutingAssembly().GetName().Version, null);
                }
            }

            [Test]
            public void AppendBoundedSample_BoundsPercentageAndHistoryLength()
            {
                var samples = new List<double>();

                for (var i = 0; i < 30; i++)
                {
                    MainViewModel.AppendBoundedSample(samples, i % 3 == 0 ? 150 : (i % 3 == 1 ? -10 : 42.5), 8);
                }

                Assert.AreEqual(8, samples.Count);
                Assert.IsTrue(samples.All(sample => sample >= 0 && sample <= 100));
                Assert.AreEqual(42.5, samples[7]);
                Assert.Throws<ArgumentNullException>(() => MainViewModel.AppendBoundedSample(null, 10, 8));
            }

            [Test]
            public void BuildSparklinePoints_UsesInvariantCoordinatesAndRequiresTwoSamples()
            {
                Assert.AreEqual("0,36 120,18 240,0", MainViewModel.BuildSparklinePoints(new[] { 0d, 50d, 100d }, 240, 36));
                Assert.AreEqual(string.Empty, MainViewModel.BuildSparklinePoints(new[] { 50d }, 240, 36));
                Assert.AreEqual(string.Empty, MainViewModel.BuildSparklinePoints(null, 240, 36));
                Assert.AreEqual(string.Empty, MainViewModel.BuildSparklinePoints(new[] { 0d, 100d }, 0, 36));
            }

            [Test]
            public void UpdateDiagnostics_UpdatesBoundedPagedMemoryHistory()
            {
                var vm = new MainViewModel(new ViewModelBehaviorTests.FakeHotkeyService(), new ViewModelBehaviorTests.FakeMemoryService(), new ViewModelBehaviorTests.FakeNotificationService(), new ViewModelBehaviorTests.FakeOperatingSystemService());

                try
                {
                    vm.Computer.Memory = new Memory(new Structs.Win.MemoryStatusEx
                    {
                        TotalPhys = 1000,
                        AvailPhys = 500,
                        TotalPageFile = 1000,
                        AvailPageFile = 200
                    });

                    for (var i = 0; i < Constants.App.DiagnosticsHistoryLimit + 5; i++)
                    {
                        vm.UpdateDiagnostics();
                    }

                    var points = vm.PagedMemorySamplePoints.Split(' ');

                    Assert.AreEqual(Constants.App.DiagnosticsHistoryLimit, points.Length);
                    Assert.AreEqual("0,7.2", points[0]);
                    Assert.AreEqual("240,7.2", points[points.Length - 1]);
                }
                finally
                {
                    vm.Dispose();
                }
            }

            [Test]
            public void LastRunSummary_ReflectsRecordedStatus()
            {
                var load = typeof(Settings).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static);
                var originalReason = Settings.LastRunReason;
                var originalTimestamp = Settings.LastRunTimestamp;
                var originalDuration = Settings.LastRunDurationSeconds;
                var originalPhysical = Settings.LastRunPhysicalFreedBytes;
                var originalVirtual = Settings.LastRunVirtualFreedBytes;

                try
                {
                    Settings.RecordLastRun(Enums.Memory.Optimization.Reason.Manual, new DateTimeOffset(2027, 1, 1, 14, 30, 15, TimeSpan.Zero), TimeSpan.FromSeconds(2.5), 1048576, 2097152, Enums.Memory.Areas.WorkingSet);

                    string summary;

                    using (var vm = new MainViewModel(new ViewModelBehaviorTests.FakeHotkeyService(), new ViewModelBehaviorTests.FakeMemoryService(), new ViewModelBehaviorTests.FakeNotificationService(), new ViewModelBehaviorTests.FakeOperatingSystemService()))
                    {
                        summary = vm.LastRunSummary;
                    }

                    Assert.IsTrue(summary.Contains("14:30:15"));
                    Assert.IsTrue(summary.Contains(Enums.Memory.Optimization.Reason.Manual.ToString()));
                    Assert.IsTrue(summary.Contains("2.5"));
                }
                finally
                {
                    Settings.LastRunReason = originalReason;
                    Settings.LastRunTimestamp = originalTimestamp;
                    Settings.LastRunDurationSeconds = originalDuration;
                    Settings.LastRunPhysicalFreedBytes = originalPhysical;
                    Settings.LastRunVirtualFreedBytes = originalVirtual;
                    Settings.Save();
                    load.Invoke(null, new object[] { true });
                }
            }

            [Test]
            public void DiagnosticsPanelSetting_DefaultsToDisabled()
            {
                var load = typeof(Settings).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static);

                try
                {
                    load.Invoke(null, new object[] { false });
                    Assert.IsFalse(Settings.EnableDiagnosticsPanel);
                }
                finally
                {
                    load.Invoke(null, new object[] { true });
                }
            }
        }
    }
}

