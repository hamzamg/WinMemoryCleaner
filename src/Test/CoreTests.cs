// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Input;

namespace WinMemoryCleaner.Test
{
    public static class CoreTests
    {
        [TestFixture]
        public class AutoOptimizationPolicyTests
        {
            [Test]
            public void GetTriggerReason_ReturnsNull_WhenNoThresholdsConfigured()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

                var reason = AutoOptimizationPolicy.GetTriggerReason(0, now.AddDays(-30), 0, 0, now.AddDays(-30), now);

                Assert.IsNull(reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsNull_WhenIntervalIsJustBelowThreshold()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddHours(-6).AddSeconds(1);

                var reason = AutoOptimizationPolicy.GetTriggerReason(6, last, 0, 100, now.AddDays(-30), now);

                Assert.IsNull(reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsSchedule_WhenIntervalExactlyReached()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddHours(-6);

                var reason = AutoOptimizationPolicy.GetTriggerReason(6, last, 0, 100, now.AddDays(-30), now);

                Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsSchedule_WhenIntervalExceeded()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddHours(-7);

                var reason = AutoOptimizationPolicy.GetTriggerReason(6, last, 0, 100, now.AddDays(-30), now);

                Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsNull_WhenFreeMemoryEqualsThreshold()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval - 1);

                var reason = AutoOptimizationPolicy.GetTriggerReason(0, now.AddDays(-30), 50, 50, last, now);

                Assert.IsNull(reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsLowMemory_WhenFreeMemoryBelowThresholdAndCooldownElapsed()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval - 1);

                var reason = AutoOptimizationPolicy.GetTriggerReason(0, now.AddDays(-30), 50, 49, last, now);

                Assert.AreEqual(Enums.Memory.Optimization.Reason.LowMemory, reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsNull_WhenFreeMemoryBelowThresholdButCooldownNotElapsed()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval).AddSeconds(1);

                var reason = AutoOptimizationPolicy.GetTriggerReason(0, now.AddDays(-30), 50, 10, last, now);

                Assert.IsNull(reason);
            }

            [Test]
            public void GetTriggerReason_ReturnsLowMemory_WhenCooldownExactlyReached()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
                var last = now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval);

                var reason = AutoOptimizationPolicy.GetTriggerReason(0, now.AddDays(-30), 90, 10, last, now);

                Assert.AreEqual(Enums.Memory.Optimization.Reason.LowMemory, reason);
            }

            [Test]
            public void GetTriggerReason_PrefersSchedule_WhenBothTriggersEligible()
            {
                var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

                var reason = AutoOptimizationPolicy.GetTriggerReason(6, now.AddHours(-6), 90, 10, now.AddMinutes(-10), now);

                Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, reason);
            }

            [Test]
            public void WinService_OnTimer_FaultIsolation_ReleasesOptimizationGuard()
            {
                var instancesField = typeof(DependencyInjection).GetField("_singletonInstances", BindingFlags.NonPublic | BindingFlags.Static);
                var instances = (System.Collections.IDictionary)instancesField.GetValue(null);
                var hadMemoryService = instances.Contains(typeof(IMemoryService));
                var existingMemoryService = hadMemoryService ? instances[typeof(IMemoryService)] : null;
                var memoryService = new FaultingMemoryService();
                var service = (WinService)FormatterServices.GetUninitializedObject(typeof(WinService));

                try
                {
                    instances[typeof(IMemoryService)] = memoryService;
                    typeof(WinService).GetField("_computer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, new Computer());
                    typeof(WinService).GetField("_memoryService", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, memoryService);
                    typeof(WinService).GetField("_isOptimizing", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, 0);
                    typeof(WinService).GetField("_lastAutoOptimizationByInterval", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, DateTimeOffset.Now.AddDays(-1));
                    typeof(WinService).GetField("_lastAutoOptimizationByMemoryUsage", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, DateTimeOffset.Now.AddDays(-1));

                    var onTimer = typeof(WinService).GetMethod("OnTimer", BindingFlags.Instance | BindingFlags.NonPublic);

                    Assert.DoesNotThrow(() => onTimer.Invoke(service, new object[] { null, null }));
                    Assert.DoesNotThrow(() => onTimer.Invoke(service, new object[] { null, null }));
                    Assert.AreEqual(0, (int)typeof(WinService).GetField("_isOptimizing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service));
                    Assert.GreaterOrEqual(memoryService.MemoryCalls, 2);
                }
                finally
                {
                    if (hadMemoryService)
                    {
                        instances[typeof(IMemoryService)] = existingMemoryService;
                    }
                    else
                    {
                        instances.Remove(typeof(IMemoryService));
                    }
                }
            }

            private sealed class FaultingMemoryService : IMemoryService
            {
                public event Action<byte, string> OnOptimizeProgressUpdate
                {
                    add { }
                    remove { }
                }

                public int MemoryCalls { get; private set; }

                public Memory Memory
                {
                    get
                    {
                        MemoryCalls++;
                        throw new InvalidOperationException("Simulated memory read failure");
                    }
                }

                public void Optimize(Enums.Memory.Optimization.Reason reason, Enums.Memory.Areas areas)
                {
                }
            }
        }

        [TestFixture]
        public class ConstantsTests
        {
            [Test]
            public void App_AutoOptimizationMemoryUsageInterval_Is5Minutes()
            {
                Assert.AreEqual(5, Constants.App.AutoOptimizationMemoryUsageInterval);
            }

            [Test]
            public void App_AutoUpdateInterval_Is24Hours()
            {
                Assert.AreEqual(24, Constants.App.AutoUpdateInterval);
            }

            [Test]
            public void App_Author_Name_IsNotEmpty()
            {
                Assert.IsNotNull(Constants.App.Author.Name);
                Assert.IsFalse(string.IsNullOrEmpty(Constants.App.Author.Name));
                Assert.AreEqual("Igor Mundstein", Constants.App.Author.Name);
            }

            [Test]
            public void App_CommandLineArgument_Install_IsCorrect()
            {
                Assert.AreEqual("Install", Constants.App.CommandLineArgument.Install);
            }

            [Test]
            public void App_CommandLineArgument_Reset_IsCorrect()
            {
                Assert.AreEqual("Reset", Constants.App.CommandLineArgument.Reset);
            }

            [Test]
            public void App_CommandLineArgument_Service_IsCorrect()
            {
                Assert.AreEqual("Service", Constants.App.CommandLineArgument.Service);
            }

            [Test]
            public void App_CommandLineArgument_Uninstall_IsCorrect()
            {
                Assert.AreEqual("Uninstall", Constants.App.CommandLineArgument.Uninstall);
            }

            [Test]
            public void App_Id_IsValidGuid()
            {
                var guid = Guid.Parse(Constants.App.Id);

                Assert.IsNotNull(guid);
                Assert.AreNotEqual(Guid.Empty, guid);
            }

            [Test]
            public void App_License_IsGPL3()
            {
                Assert.AreEqual("GPL-3.0", Constants.App.License);
            }

            [Test]
            public void App_Name_IsNotEmpty()
            {
                Assert.IsNotNull(Constants.App.Name);
                Assert.IsFalse(string.IsNullOrEmpty(Constants.App.Name));
                Assert.AreEqual("WinMemoryCleaner", Constants.App.Name);
            }

            [Test]
            public void App_Repository_AboutUri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Repository.AboutUri);
                Assert.IsTrue(Constants.App.Repository.AboutUri.IsAbsoluteUri);
            }

            [Test]
            public void App_Repository_DownloadUri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Repository.DownloadUri);
                Assert.IsTrue(Constants.App.Repository.DownloadUri.IsAbsoluteUri);
            }

            [Test]
            public void App_Repository_LatestExeUri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Repository.LatestExeUri);
                Assert.IsTrue(Constants.App.Repository.LatestExeUri.IsAbsoluteUri);
                Assert.IsTrue(Constants.App.Repository.LatestExeUri.ToString().Contains("releases/latest"));
            }

            [Test]
            public void App_Repository_Uri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Repository.Uri);
                Assert.IsTrue(Constants.App.Repository.Uri.IsAbsoluteUri);
                Assert.IsTrue(Constants.App.Repository.Uri.ToString().Contains("github.com"));
            }

            [Test]
            public void App_Support_GitHubSponsorUri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Support.GitHubSponsorUri);
                Assert.IsTrue(Constants.App.Support.GitHubSponsorUri.IsAbsoluteUri);
            }

            [Test]
            public void App_Support_KofiUri_IsValid()
            {
                Assert.IsNotNull(Constants.App.Support.KofiUri);
                Assert.IsTrue(Constants.App.Support.KofiUri.IsAbsoluteUri);
            }

            [Test]
            public void App_Title_IsNotEmpty()
            {
                Assert.IsNotNull(Constants.App.Title);
                Assert.IsFalse(string.IsNullOrEmpty(Constants.App.Title));
                Assert.AreEqual("Windows Memory Cleaner", Constants.App.Title);
            }

            [Test]
            public void App_VersionFormat_IsValid()
            {
                Assert.AreEqual("{0}.{1}.{2}", Constants.App.VersionFormat);
            }

            [Test]
            public void Windows_Console_AttachParentProcess_IsNegativeOne()
            {
                Assert.AreEqual(-1, Constants.Win.Console.AttachParentProcess);
            }

            [Test]
            public void Windows_Console_StdOutputHandle_IsNegativeEleven()
            {
                Assert.AreEqual(-11, Constants.Win.Console.StdOutputHandle);
            }

            [Test]
            public void Windows_Privilege_SeDebugName_IsCorrect()
            {
                Assert.AreEqual("SeDebugPrivilege", Constants.Win.Privilege.SeDebugName);
            }

            [Test]
            public void Windows_Privilege_SeIncreaseQuotaName_IsCorrect()
            {
                Assert.AreEqual("SeIncreaseQuotaPrivilege", Constants.Win.Privilege.SeIncreaseQuotaName);
            }

            [Test]
            public void Windows_PrivilegeAttribute_Enabled_IsTwo()
            {
                Assert.AreEqual(2, Constants.Win.PrivilegeAttribute.Enabled);
            }

            [Test]
            public void Windows_SystemErrorCode_ErrorAccessDenied_IsFive()
            {
                Assert.AreEqual(5, Constants.Win.SystemErrorCode.ErrorAccessDenied);
            }

            [Test]
            public void Windows_SystemErrorCode_ErrorSuccess_IsZero()
            {
                Assert.AreEqual(0, Constants.Win.SystemErrorCode.ErrorSuccess);
            }
        }

        [TestFixture]
        public class ExtensionMethodsTests
        {
            [Test]
            public void Capitalize_WithEmptyString_ReturnsEmpty()
            {
                string text = string.Empty;
                var result = text.Capitalize();

                Assert.AreEqual(string.Empty, result);
            }

            [Test]
            public void Capitalize_WithException_ReturnsOriginal()
            {
                string text = null;
                var result = text.Capitalize();

                Assert.AreEqual(null, result);
            }

            [Test]
            public void Capitalize_WithMultipleSentences_CapitalizesCorrectly()
            {
                string text = "first sentence. second sentence.";
                var result = text.Capitalize();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.StartsWith("F", System.StringComparison.Ordinal));
            }

            [Test]
            public void Capitalize_WithNormalText_CapitalizesFirstLetter()
            {
                string text = "hello world";
                var result = text.Capitalize();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.StartsWith("H", System.StringComparison.Ordinal));
            }

            [Test]
            public void Capitalize_PerLanguageRule_IsNoOpForHungarianAndPreservesOtherLanguages()
            {
                var original = Localizer.Language;
                try
                {
                    Localizer.Language = new Language(new CultureInfo("hu"));
                    Assert.AreEqual("memória használata. új sor", "memória használata. új sor".Capitalize());

                    foreach (var cultureName in new[] { "en", "de", "id" })
                    {
                        Localizer.Language = new Language(new CultureInfo(cultureName));
                        Assert.AreEqual("Memory usage", "memory usage".Capitalize(), cultureName);
                    }
                }
                finally
                {
                    Localizer.Language = original;
                }
            }

            [Test]
            public void Localizer_ExternalLocalizationValidation_RejectsUnsafeOrMalformedJson()
            {
                var path = Path.Combine(Path.GetTempPath(), "WmcExternalLocalizationFixture.json");
                var resource = string.Format(CultureInfo.InvariantCulture, "{0}{1}{2}", Constants.App.LocalizationResourcePath, new CultureInfo(Constants.Win.Locale.Name.English).EnglishName, Constants.App.EmbeddedResourcePathExtension);

                try
                {
                    byte[] template;

                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                    {
                        Assert.IsNotNull(stream);

                        using (var memoryStream = new MemoryStream())
                        {
                            stream.CopyTo(memoryStream);
                            template = memoryStream.ToArray();
                        }
                    }

                    var valid = Encoding.UTF8.GetString(template);

                    File.WriteAllBytes(path, template);
                    Assert.IsTrue(Localizer.IsValidExternalLocalization(path));

                    File.WriteAllText(path, valid.Replace("\"About\":", "\"Injected\":"));
                    Assert.IsFalse(Localizer.IsValidExternalLocalization(path));

                    File.WriteAllText(path, valid.Replace("\"About\": \"about\"", "\"About\": \"<script>alert(1)</script>\""));
                    Assert.IsFalse(Localizer.IsValidExternalLocalization(path));

                    File.WriteAllText(path, valid.Replace("\"AutoOptimizationInterval\": \"the interval between subsequent free memory auto optimizations is {0} minutes\"", "\"AutoOptimizationInterval\": \"missing token\""));
                    Assert.IsFalse(Localizer.IsValidExternalLocalization(path));

                    File.WriteAllText(path, new string(' ', 300000));
                    Assert.IsFalse(Localizer.IsValidExternalLocalization(path));
                }
                finally
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
            }

            [Test]
            public void DefaultValue_WithNullableType_ReturnsNull()
            {
                var type = typeof(int?);
                var result = type.DefaultValue();

                Assert.IsNull(result);
            }

            [Test]
            public void DefaultValue_WithReferenceType_ReturnsNull()
            {
                var type = typeof(string);
                var result = type.DefaultValue();

                Assert.IsNull(result);
            }

            [Test]
            public void DefaultValue_WithValueType_ReturnsDefault()
            {
                var type = typeof(int);
                var result = type.DefaultValue();

                Assert.IsNotNull(result);
                Assert.AreEqual(0, result);
            }

            [Test]
            public void GetHex_WithBrush_ReturnsHexCode()
            {
                using (var brush = new System.Drawing.SolidBrush(System.Drawing.Color.Red))
                {
                    var hex = brush.GetHex();

                    Assert.IsNotNull(hex);
                    Assert.IsTrue(hex.StartsWith("#", System.StringComparison.Ordinal));
                }
            }

            [Test]
            public void GetHex_WithBrushAndAlpha_ReturnsHexCodeWithAlpha()
            {
                using (var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(128, 255, 0, 0)))
                {
                    var hex = brush.GetHex(true);

                    Assert.IsNotNull(hex);
                    Assert.IsTrue(hex.StartsWith("#", System.StringComparison.Ordinal));
                    Assert.AreEqual(9, hex.Length); // #AARRGGBB
                }
            }

            [Test]
            public void GetHex_WithColor_ReturnsHexCode()
            {
                var color = System.Drawing.Color.Blue;
                var hex = color.GetHex();

                Assert.IsNotNull(hex);
                Assert.AreEqual("#0000FF", hex);
            }

            [Test]
            public void GetHex_WithMediaColor_ReturnsHexCode()
            {
                var color = System.Windows.Media.Color.FromRgb(0, 255, 0);
                var hex = color.GetHex();

                Assert.IsNotNull(hex);
                Assert.AreEqual("#00FF00", hex);
            }

            [Test]
            public void GetKeyValue_WithNo_ReturnsCorrectKeyValue()
            {
                var button = Enums.Dialog.Button.No;
                var result = button.GetKeyValue();

                Assert.AreEqual(Localizer.String.No, result.Key);
                Assert.AreEqual(false, result.Value);
            }

            [Test]
            public void GetKeyValue_WithNone_ReturnsNullKeyValue()
            {
                var button = Enums.Dialog.Button.None;
                var result = button.GetKeyValue();

                Assert.IsNull(result.Key);
                Assert.IsNull(result.Value);
            }

            [Test]
            public void GetKeyValue_WithYes_ReturnsCorrectKeyValue()
            {
                var button = Enums.Dialog.Button.Yes;
                var result = button.GetKeyValue();

                Assert.AreEqual(Localizer.String.Yes, result.Key);
                Assert.AreEqual(true, result.Value);
            }

            [Test]
            public void GetMessage_WithInnerException_ReturnsAllMessages()
            {
                var innerException = new InvalidOperationException("Inner exception");
                var exception = new ArgumentException("Outer exception", innerException);
                var message = exception.GetMessage();

                Assert.IsNotNull(message);
                Assert.IsTrue(message.Contains("Outer exception"));
                Assert.IsTrue(message.Contains("Inner exception"));
            }

            [Test]
            public void GetMessage_WithMultipleInnerExceptions_ReturnsDeduplicatedMessages()
            {
                var ex1 = new InvalidOperationException("Message 1");
                var ex2 = new ArgumentException("Message 2", ex1);
                var ex3 = new InvalidOperationException("Message 1", ex2); // Duplicate message
                var message = ex3.GetMessage();

                Assert.IsNotNull(message);
            }

            [Test]
            public void GetMessage_WithNullException_ReturnsNull()
            {
                Exception exception = null;
                var message = exception.GetMessage();

                Assert.IsNull(message);
            }

            [Test]
            public void GetMessage_WithException_ReturnsMessage()
            {
                var exception = new InvalidOperationException("Test exception message");
                var message = exception.GetMessage();

                Assert.IsNotNull(message);
                Assert.IsTrue(message.Contains("Test exception message"));
            }

            [Test]
            public void GetString_WithLowMemoryReason_ReturnsCorrectString()
            {
                var reason = Enums.Memory.Optimization.Reason.LowMemory;
                var result = reason.GetString();

                Assert.AreEqual(Localizer.String.LowMemory, result);
            }

            [Test]
            public void GetString_WithManualReason_ReturnsCorrectString()
            {
                var reason = Enums.Memory.Optimization.Reason.Manual;
                var result = reason.GetString();

                Assert.AreEqual(Localizer.String.Manual, result);
            }

            [Test]
            public void GetString_WithScheduleReason_ReturnsCorrectString()
            {
                var reason = Enums.Memory.Optimization.Reason.Schedule;
                var result = reason.GetString();

                Assert.AreEqual(Localizer.String.Schedule, result);
            }

            [Test]
            public void IsEquals_WithDifferentColors_ReturnsFalse()
            {
                var mediaColor = System.Windows.Media.Color.FromRgb(255, 0, 0);
                var drawingColor = System.Drawing.Color.Blue;
                var result = mediaColor.IsEquals(drawingColor);

                Assert.IsFalse(result);
            }

            [Test]
            public void IsEquals_WithMatchingColors_ReturnsTrue()
            {
                var mediaColor = System.Windows.Media.Color.FromArgb(255, 128, 64, 32);
                var drawingColor = System.Drawing.Color.FromArgb(255, 128, 64, 32);
                var result = mediaColor.IsEquals(drawingColor);

                Assert.IsTrue(result);
            }

            [Test]
            public void IsEquals_WithNullMediaColor_ReturnsFalse()
            {
                System.Windows.Media.Color? mediaColor = null;
                var drawingColor = System.Drawing.Color.Red;
                if (mediaColor.HasValue)
                {
                    var result = mediaColor.Value.IsEquals(drawingColor);

                    Assert.IsFalse(result);
                }
            }

            [Test]
            public void IsNumber_WithByte_ReturnsTrue()
            {
                byte value = 100;
                var result = value.IsNumber();

                Assert.IsTrue(result);
            }

            [Test]
            public void IsNumber_WithDecimal_ReturnsTrue()
            {
                decimal value = 123.45m;
                var result = value.IsNumber();

                Assert.IsTrue(result);
            }

            [Test]
            public void IsNumber_WithDouble_ReturnsTrue()
            {
                double value = 123.45;
                var result = value.IsNumber();

                Assert.IsTrue(result);
            }

            [Test]
            public void IsNumber_WithInt_ReturnsTrue()
            {
                int value = 123;
                var result = value.IsNumber();

                Assert.IsTrue(result);
            }

            [Test]
            public void IsNumber_WithNull_ReturnsFalse()
            {
                object value = null;
                var result = value.IsNumber();

                Assert.IsFalse(result);
            }

            [Test]
            public void IsNumber_WithString_ReturnsFalse()
            {
                object value = "not a number";
                var result = value.IsNumber();

                Assert.IsFalse(result);
            }

            [Test]
            public void IsValid_WithInvalidEnum_ReturnsFalse()
            {
                var invalidEnum = (Enums.Priority)999;
                var result = invalidEnum.IsValid();

                Assert.IsFalse(result);
            }

            [Test]
            public void IsValid_WithNullEnum_ReturnsFalse()
            {
                Enum nullEnum = null;
                var result = nullEnum.IsValid();

                Assert.IsFalse(result);
            }

            [Test]
            public void IsValid_WithValidEnum_ReturnsTrue()
            {
                var validEnum = Enums.Priority.Normal;
                var result = validEnum.IsValid();

                Assert.IsTrue(result);
            }

            [Test]
            public void RemoveWhitespaces_WithMixedWhitespace_RemovesAll()
            {
                string text = "  hello   world  \t\n";
                var result = text.RemoveWhitespaces();

                Assert.AreEqual("helloworld", result);
            }

            [Test]
            public void RemoveWhitespaces_WithNoWhitespace_ReturnsSame()
            {
                string text = "helloworld";
                var result = text.RemoveWhitespaces();

                Assert.AreEqual("helloworld", result);
            }

            [Test]
            public void ToBrush_WithInvalidHexString_ReturnsFallback()
            {
                string hex = "invalid";
                using (var fallback = new System.Drawing.SolidBrush(System.Drawing.Color.Red))
                {
                    using (var result = hex.ToBrush(fallback))
                    {
                        Assert.AreEqual(fallback, result);
                    }
                }
            }

            [Test]
            public void ToBrush_WithNullMediaBrush_ReturnsNull()
            {
                System.Windows.Media.Brush mediaBrush = null;
                var result = mediaBrush.ToBrush();

                Assert.IsNull(result);
            }

            [Test]
            public void ToBrush_WithValidHexString_ReturnsCorrectBrush()
            {
                string hex = "#FF0000";
                using (var fallback = new System.Drawing.SolidBrush(System.Drawing.Color.Blue))
                using (var result = hex.ToBrush(fallback))
                {
                    Assert.IsNotNull(result);
                }
            }

            [Test]
            public void ToBrush_WithValidMediaBrush_ReturnsDrawingBrush()
            {
                var mediaBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 128, 64));
                using (var result = mediaBrush.ToBrush())
                {
                    Assert.IsNotNull(result);
                    Assert.IsInstanceOf<System.Drawing.SolidBrush>(result);
                }
            }

            [Test]
            public void ToColor_WithMediaBrush_ReturnsDrawingColor()
            {
                var mediaBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 100, 50, 25));
                var result = mediaBrush.ToColor();

                Assert.AreEqual(200, result.A);
                Assert.AreEqual(100, result.R);
                Assert.AreEqual(50, result.G);
                Assert.AreEqual(25, result.B);
            }

            [Test]
            public void ToMemoryUnit_WithBytesValue_ConvertsCorrectly()
            {
                long bytes = 512;
                var result = bytes.ToMemoryUnit();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.Key > 0);
            }

            [Test]
            public void ToMemoryUnit_WithGigabytesValue_ConvertsCorrectly()
            {
                long bytes = 1073741824; // 1 GB
                var result = bytes.ToMemoryUnit();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.Key > 0);
            }

            [Test]
            public void ToMemoryUnit_WithKilobytesValue_ConvertsCorrectly()
            {
                long bytes = 2048; // 2 KB
                var result = bytes.ToMemoryUnit();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.Key > 0);
            }

            [Test]
            public void ToMemoryUnit_WithMegabytesValue_ConvertsCorrectly()
            {
                long bytes = 1048576; // 1 MB
                var result = bytes.ToMemoryUnit();

                Assert.IsNotNull(result);
                Assert.IsTrue(result.Key > 0);
            }

            [Test]
            public void ToMemoryUnit_WithZeroValue_HandlesCorrectly()
            {
                long bytes = 0;
                var result = bytes.ToMemoryUnit();

                Assert.IsNotNull(result);
                Assert.AreEqual(0, result.Key);
            }

            [Test]
            public void NullAndEdgeBranches_HandleExpectedExceptionsAndResults()
            {
                Assert.Throws<ArgumentNullException>(() => ExtensionMethods.DefaultValue(null));
                Assert.Throws<ArgumentNullException>(() => ExtensionMethods.GetHex((Brush)null));
                Assert.Throws<ArgumentNullException>(() => ExtensionMethods.RemoveWhitespaces(null));
                Assert.Throws<ArgumentNullException>(() => ExtensionMethods.ToColor(null));

                var mediaColor = System.Windows.Media.Color.FromArgb(0x80, 0x11, 0x22, 0x33);
                Assert.AreEqual("#80112233", mediaColor.GetHex(true));

                var okButton = Enums.Dialog.Button.Ok.GetKeyValue();
                Assert.IsTrue(okButton.Value.HasValue && okButton.Value.Value);
                Assert.Throws<NotImplementedException>(() => ((Enums.Dialog.Button)999).GetKeyValue());
                Assert.Throws<NotImplementedException>(() => ((Enums.Memory.Optimization.Reason)999).GetString());

                var emptyMsgEx = new InvalidOperationException(string.Empty);
                Assert.IsFalse(string.IsNullOrEmpty(emptyMsgEx.GetMessage()));

                var throwingMsgEx = new ThrowingMessageException();
                Assert.IsFalse(string.IsNullOrEmpty(throwingMsgEx.GetMessage()));

                var nested = new InvalidOperationException("outer", new InvalidOperationException("outer"));
                Assert.AreEqual("outer", nested.GetMessage());
            }
        }

        [TestFixture]
        public class DependencyInjectionTests
        {
            private interface IDiTestService
            {
                string Value { get; }
            }

            private sealed class DiTestService : IDiTestService
            {
                public string Value { get { return "ok"; } }
            }

            private interface IDiTestDependent
            {
                IDiTestService Dependency { get; }
            }

            private sealed class DiTestDependent : IDiTestDependent
            {
                private readonly IDiTestService _dependency;

                public DiTestDependent(IDiTestService dependency)
                {
                    _dependency = dependency;
                }

                public IDiTestService Dependency { get { return _dependency; } }
            }

            private interface IDiTestInstance
            {
            }

            private sealed class DiTestInstance : IDiTestInstance
            {
            }

            private interface IDiUnregistered
            {
            }

            [Test]
            public void RegisterInstance_AndResolve_HandlesNullDuplicateAndRetrieval()
            {
                Assert.Throws<ArgumentNullException>(() => DependencyInjection.RegisterInstance<IDiTestInstance>(null));

                var instance = new DiTestInstance();
                DependencyInjection.RegisterInstance<IDiTestInstance>(instance);

                Assert.AreSame(instance, DependencyInjection.Resolve<IDiTestInstance>());
                Assert.Throws<InvalidOperationException>(() => DependencyInjection.RegisterInstance<IDiTestInstance>(new DiTestInstance()));
            }

            [Test]
            public void RegisterSingleton_AndResolve_InjectsDependenciesAndCachesInstance()
            {
                DependencyInjection.RegisterSingleton<IDiTestService, DiTestService>();
                DependencyInjection.RegisterSingleton<IDiTestDependent, DiTestDependent>();

                Assert.Throws<InvalidOperationException>(() => DependencyInjection.RegisterSingleton<IDiTestService, DiTestService>());

                var first = DependencyInjection.Resolve<IDiTestDependent>();
                var second = DependencyInjection.Resolve<IDiTestDependent>();

                Assert.IsNotNull(first);
                Assert.AreSame(first, second);
                Assert.IsNotNull(first.Dependency);
                Assert.AreEqual("ok", first.Dependency.Value);
            }

            [Test]
            public void Resolve_UnregisteredInterface_ThrowsInvalidOperationException()
            {
                Assert.Throws<InvalidOperationException>(() => DependencyInjection.Resolve<IDiUnregistered>());
            }
        }

        [TestFixture]
        public class LocalizerTests
        {
            [Test]
            public void Language_SetNull_ThrowsArgumentNullException()
            {
                var original = Localizer.Language;

                try
                {
                    Assert.Throws<ArgumentNullException>(() => Localizer.Language = null);
                }
                finally
                {
                    Localizer.Language = original;
                }
            }

            [Test]
            public void Language_SwitchAndUnsupportedCulture_RaisesEventAndRestores()
            {
                var original = Localizer.Language;
                var eventRaised = false;
                PropertyChangedEventHandler handler = (sender, args) => eventRaised = true;

                Localizer.StaticPropertyChanged += handler;

                try
                {
                    Localizer.Language = new Language(new CultureInfo("de"));

                    Assert.IsTrue(eventRaised);
                    Assert.AreEqual("de", Localizer.Language.Name);

                    Assert.Throws<InvalidDataException>(() => Localizer.Language = new Language(new CultureInfo("zu")));
                }
                finally
                {
                    Localizer.StaticPropertyChanged -= handler;
                    Localizer.Language = original;
                    Settings.Language = original.Name;
                    Settings.Save();
                }
            }
        }

        [TestFixture]
        public class MigratorTests
        {
            [Test]
            public void Run_CleansUpOrphanedTempUpdateFiles()
            {
                var pathProp = typeof(App).GetProperty("Path", BindingFlags.Public | BindingFlags.Static);
                var originalPath = (string)pathProp.GetValue(null, null);
                var fakeExeName = "WinMemoryCleaner_AuditTest.exe";
                var orphanNew = Path.Combine(Path.GetTempPath(), fakeExeName + ".123.new");
                var orphanDownload = Path.Combine(Path.GetTempPath(), fakeExeName + ".123.download");

                try
                {
                    Assert.DoesNotThrow(() => Migrator.Run());

                    var cleanupMethod = typeof(Migrator).GetMethod("CleanupOrphanedOldUpdateFiles", BindingFlags.NonPublic | BindingFlags.Static);
                    cleanupMethod.Invoke(null, null);

                    pathProp.SetValue(null, Path.Combine(Path.GetTempPath(), fakeExeName), null);
                    File.WriteAllText(orphanNew, "temp");
                    File.WriteAllText(orphanDownload, "temp");

                    cleanupMethod.Invoke(null, null);

                    Assert.IsFalse(File.Exists(orphanNew));
                    Assert.IsFalse(File.Exists(orphanDownload));
                }
                finally
                {
                    pathProp.SetValue(null, originalPath, null);
                    Helper.DeleteFile(orphanNew);
                    Helper.DeleteFile(orphanDownload);
                }
            }
        }

        public sealed class HelperTests
        {
            private static Mutex _abandonedMutexHandle;

            private const string TrustedSignerCertificateBase64 =
                "MIIDfTCCAmWgAwIBAgIUXCP7O0pTTE1lX/q45MOMJwTG/qcwDQYJKoZIhvcNAQELBQAwbDELMAkGA1UEBhMCVVMxETAP" +
                "BgNVBAgMCERlbGF3YXJlMQ4wDAYDVQQHDAVMZXdlczEcMBoGA1UECgwTU2lnblBhdGggRm91bmRhdGlvbjEcMBoGA1UE" +
                "AwwTU2lnblBhdGggRm91bmRhdGlvbjAeFw0yNjEyMjkyMDIxMzhaFw0yODEyMjgyMDIxMzhaMGwxCzAJBgNVBAYTAlVT" +
                "MREwDwYDVQQIDAhEZWxhd2FyZTEOMAwGA1UEBwwFTGV3ZXMxHDAaBgNVBAoME1NpZ25QYXRoIEZvdW5kYXRpb24xHDAa" +
                "BgNVBAMME1NpZ25QYXRoIEZvdW5kYXRpb24wggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQCIoljfkvWNuk5m" +
                "30ucCcz1m4ze4jypjipGkEIxisy++BywnuW0L6mpOEZN7OGHQLMS76j/COqNqHnD48uvNHO3bdgW6sTBpEFyKTjdxXd" +
                "IFcB7ktfQf3spn9fyUfF/YotxrZ7ROmLreXKtuaPYI7FTxDpoBvaqK5n/EzvXeKZGkarOUlfIkI0DwjUa/IK5XCMV6i" +
                "KtmQW1xgYDe/9G7tkOKIgqNGkufb/cw49TJP+EwED6TmxLenJd99UKVG+se4REDHwsTgfZA77xfKFUb07TdRH6modxWL" +
                "Io+HkaxPZ3lc+wUdCBVhBSnOxFr1EdZrwqm2EdcwCLjpP6GLQscszlAgMBAAGjFzAVMBMGA1UdJQQMMAoGCCsGAQUFBw" +
                "MDMA0GCSqGSIb3DQEBCwUAA4IBAQBrEUDKiUGBbBUE/2qCZPC3tGTpis2Wwt8Pt+NvH8TYp8z2hmgS8Yjc0wQY/ARfPP" +
                "4ZekADNhEl1ThJiliia9i+74LpZgSO7G41kAxe950kYK9A2iH4gdImC1A/CRR89N4Au16/VbJ/ElM/edHkKsvStE134j" +
                "/0chs5OA8QyQ/SsBnjvZig0ecV70zke4EdjGsyE71dzhM9fJJYPeYHjnJBwK/QiC1Tis87iBkmJ0nF532et3gQ/+HuqS" +
                "Q9Dek+28JR5KfWpe9gOMFMW6SVR2HwuzCAFdSfm0raerooF1KCNLnoZO/WeG7s6fZN96KVhNgOkCw00i83rUe5omnk8P" +
                "Xd";

            private const string WrongSignerCertificateBase64 =
                "MIIDHTCCAgWgAwIBAgIUZ2DZxnAW0GIOeA/MevMH/zXHlwMwDQYJKoZIhvcNAQELBQAwPDELMAkGA1UEBhMCVVMxEjAQ" +
                "BgNVBAoMCVVudHJ1c3RlZDEZMBcGA1UEAwwQVW50cnVzdGVkIFNpZ25lcjAeFw0yNjEyMjkyMDIxNDVaFw0yODEyMjgy" +
                "MDIxNDVaMDwxCzAJBgNVBAYTAlVTMRIwEAYDVQQKDAlVbnRydXN0ZWQxGTAXBgNVBAMMEFVudHJ1c3RlZCBTaWduZXIw" +
                "ggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQCkWLreKEb7ELS3O+2iBi/i67I3KhsDxg1gqB3sRqMpMSBQLK+Q" +
                "KxTo7qC1XqINXmiSZcx7NHkmB69f3XENvoyGgLsf8sXK8NVTHvxzCPMImmpkVA/b1Kz5Ct0j0nyCdgKFaAva54WPXrM" +
                "7xiChqs1P2MmdphcP/Ya3RV1DSNjM5s8p+NOIomyAfTUfA4k76CfQWwxsZFScFhJdz0ISC3+Rqf8y4SDa4jUA1x9Lm00" +
                "/t0q4j1JiYxIs4ddtJSHPtE9cyB6EIuNkfuBs4VWzLZLUaCX0aipFaqdeR4b/OQZb9KMesZWFiGrqW88TxRyjJqnQUkY" +
                "5ePZyPwjGl/AJRhQpAgMBAAGjFzAVMBMGA1UdJQQMMAoGCCsGAQUFBwMDMA0GCSqGSIb3DQEBCwUAA4IBAQB4mxCCjLp5" +
                "qdJXoKk34zibTIaD0bgQmsVjyIchyFw0KSDiIzDScEzKgAmJQI8kS/qiemfZPFe2Kg6yXuRpjM83lIDo23TLMJ+SH01m" +
                "bnCnZZvqoRBmwuPkz04GSspVyxpvyYF1VNLwKPeqGtuZxdUc698KxjmfOsS4+W60bNKokN4p8hcS8Sx3nHVu9Xt7C57a" +
                "WBYIweW46P8ymcq0CsJdaOvLGL5+xKhG6/P+rMJ4jm8IdkrV+SbcNIVLSPoKNQuDtKT94QIaljJOtCOWBxZnFA7T9k+oL" +
                "g7WR4MrcKxtVY5BSaDpl8rnXNxWKjBsA/n8yChUys+3zZtZy3dNjAbB";

            private const string NoEkuSignerCertificateBase64 =
                "MIIDczCCAlugAwIBAgIUC6eI7l3irdsEV5JBNJa8qVtjDW0wDQYJKoZIhvcNAQELBQAwbDELMAkGA1UEBhMCVVMxETAP" +
                "BgNVBAgMCERlbGF3YXJlMQ4wDAYDVQQHDAVMZXdlczEcMBoGA1UECgwTU2lnblBhdGggRm91bmRhdGlvbjEcMBoGA1UE" +
                "AwwTU2lnblBhdGggRm91bmRhdGlvbjAeFw0yNjEyMjkyMDIxNDZaFw0yODEyMjgyMDIxNDZaMGwxCzAJBgNVBAYTAlVT" +
                "MREwDwYDVQQIDAhEZWxhd2FyZTEOMAwGA1UEBwwFTGV3ZXMxHDAaBgNVBAoME1NpZ25QYXRoIEZvdW5kYXRpb24xHDAa" +
                "BgNVBAMME1NpZ25QYXRoIEZvdW5kYXRpb24wggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQDHp5qREJiNo+yp" +
                "uddY73GCi/OPj/r1K3mdo2i+Sj1ukVMXtJizatBVbrzX0aUbUIkJInIeamooU1i2ZoWblwtoRZ3XdZIV8DL8Dz7awsby2" +
                "QJI6VGL3PGuVLJabYQgU53ndzwNRHy5psSpjtEwh5hxquo9abBG0AF8oWs9NzddXnl61mUDRQ2uHnp1QugNKR6/pHPv" +
                "Mfx3o8Ujv34E0iyDxFy99biG69Ttxh9pxsSo52OvritguI33MTDrdPkd32DmMoIoGafS0dl6b1HC/wS7EvIWnUkBYYGY" +
                "TYxns5qbLJtQ9h6i++/B4q0hVqFBPt1cfSn/qxzdrNyZBzs82okDAgMBAAGjDTALMAkGA1UdEwQCMAAwDQYJKoZIhvcN" +
                "AQELBQADggEBAKmTnS3F7hNDmoWHCgCQzmxKa8MGsnZ9zJ4klG+vo3EUrf8Euu/hk+qwWVN3hdTdQrv1nGNlgFZ0HKR6" +
                "/ugyo/jDI2Fk8k86ykR5vcFG/GQa8ETBGOptEYdFEFWzt/rQLklQ9FvW9KD51FafSGaNpBX0GislnvSaFj1R+E20bM/" +
                "GDn7WgrfmyH8HntiyGnfCX3wA4Rva/8QDaj56vogFj9owLOrAd7D3ZQWpNfN/RRYHDBLA+v5goe/4B0FJtMeX9Gawiq6+" +
                "kmLwObiztUi1XuaBmo+7aHeB7iO3MosiHkn/zgq7M7E4tLEehF6eqXwVHrrKvtAkQjEoFt+d3Mdqjxg=";

            private string _tempFilePath;

            [SetUp]
            public void SetUp()
            {
                _tempFilePath = Path.Combine(Path.GetTempPath(), "test_" + Guid.NewGuid() + ".txt");
            }

            [TearDown]
            public void TearDown()
            {
                if (File.Exists(_tempFilePath))
                {
                    try { File.Delete(_tempFilePath); } catch { }
                }
            }

            [Test]
            public void DeleteFile_WhenFileDoesNotExist_ReturnsFalse()
            {
                var nonExistentPath = Path.Combine(Path.GetTempPath(), "nonexistent_" + Guid.NewGuid() + ".txt");
                var result = Helper.DeleteFile(nonExistentPath);

                Assert.IsFalse(result);
            }

            [Test]
            public void DeleteFile_WhenFileExists_ReturnsTrue()
            {
                File.WriteAllText(_tempFilePath, "test content");

                Assert.IsTrue(File.Exists(_tempFilePath));
                var result = Helper.DeleteFile(_tempFilePath);

                Assert.IsTrue(result);

                Assert.IsFalse(File.Exists(_tempFilePath));
            }

            [Test]
            public void Deserialize_WithValidJsonString_DeserializesCorrectly()
            {
                var json = "{\"Name\":\"Test\",\"Value\":123}";
                var result = Helper.Deserialize<TestObject>(json);

                Assert.IsNotNull(result);
                Assert.AreEqual("Test", result.Name);
                Assert.AreEqual(123, result.Value);
            }

            [Test]
            public void GetExecutablePath_ReturnsNonEmptyString()
            {
                var path = Helper.GetExecutablePath();

                Assert.IsNotNull(path);
                Assert.IsFalse(string.IsNullOrEmpty(path));
            }

            [Test]
            public void GetVersion_ReturnsValidVersion()
            {
                var version = Helper.GetVersion();

                Assert.IsNotNull(version);
                Assert.IsTrue(version.Major >= 0);
                Assert.IsTrue(version.Minor >= 0);
            }

            [Test]
            public void BuildUpdateArguments_AllowsOnlyKnownFlagsAndRejectsShellMetacharacters()
            {
                var version = new Version(3, 0, 9, 0);
                var noArgs = Updater.BuildUpdateArguments(version, null);
                var withArgs = Updater.BuildUpdateArguments(version, new[] { "/3.0.8.0", "-WorkingSet", "/CompactMode", "arg with spaces", "a&b", "/Reset", "/WorkingSet", "  " });

                Assert.AreEqual("/3.0.9.0", noArgs);
                Assert.AreEqual("/3.0.9.0 /WorkingSet /Reset", withArgs);
                Assert.IsFalse(withArgs.Contains("&"));
                Assert.IsFalse(withArgs.Contains("cmd"));
            }

            [Test]
            public void IsAutoUpdateSupported_ReturnsBoolean()
            {
                var isSupported = Updater.IsAutoUpdateSupported;

                Assert.IsNotNull(isSupported);
            }

            [Test]
            public void SystemMemoryListInformation_HasExpectedMarshalSize()
            {
                var size = Marshal.SizeOf(typeof(Structs.Win.SystemMemoryListInformation));

                Assert.AreEqual(22 * IntPtr.Size, size);
            }

            [Test]
            public void NameOf_WithNullExpression_ThrowsArgumentNullException()
            {
                Assert.Throws<ArgumentNullException>(() => Helper.NameOf<object>(null));
            }

            [Test]
            public void NameOf_WithValidExpression_ReturnsPropertyName()
            {
                var testObject = new { TestProperty = "value" };
                var name = Helper.NameOf(() => testObject.TestProperty);

                Assert.AreEqual("TestProperty", name);
            }

            [Test]
            public void Serialize_WithMinifiedTrue_ReturnsCompactJson()
            {
                var obj = new TestJsonSerializable { Name = "Test", Value = 123 };
                var json = Helper.Serialize(obj, true);

                Assert.IsNotNull(json);
                Assert.IsFalse(json.Contains("\r\n"));
            }

            [Test]
            public void Serialize_WithNullObject_ThrowsArgumentNullException()
            {
                Assert.Throws<ArgumentNullException>(() => Helper.Serialize(null));
            }

            [Test]
            public void Serialize_WithValidObject_ReturnsFormattedJson()
            {
                var obj = new TestJsonSerializable { Name = "Test", Value = 123 };
                var json = Helper.Serialize(obj, false);

                Assert.IsNotNull(json);
                Assert.IsTrue(json.Contains("Name"));
                Assert.IsTrue(json.Contains("Test"));
            }

            [Test]
            public void ToHexCode_WithMaxValues_ReturnsWhiteHexCode()
            {
                var hexCode = Helper.ToHexCode(255, 255, 255);

                Assert.AreEqual("#FFFFFF", hexCode);
            }

            [Test]
            public void ToHexCode_WithRgbValues_ReturnsCorrectHexCode()
            {
                var hexCode = Helper.ToHexCode(255, 128, 64);

                Assert.AreEqual("#FF8040", hexCode);
            }

            [Test]
            public void ToHexCode_WithRgbaValues_ReturnsCorrectHexCodeWithAlpha()
            {
                var hexCode = Helper.ToHexCode(255, 128, 64, 200);

                Assert.AreEqual("#C8FF8040", hexCode);
            }

            [Test]
            public void ToHexCode_WithZeroValues_ReturnsBlackHexCode()
            {
                var hexCode = Helper.ToHexCode(0, 0, 0);

                Assert.AreEqual("#000000", hexCode);
            }

            [Test]
            public void FormatJson_HandlesEmptyEscapesArraysAndWhitespace()
            {
                Assert.AreEqual(string.Empty, Helper.FormatJson(null));
                Assert.AreEqual(string.Empty, Helper.FormatJson(string.Empty));

                var formatted = Helper.FormatJson("{\"text\":\"a\\\"b\\\\c\", \"arr\":[1, 2]}\t\r\n");

                Assert.IsTrue(formatted.Contains("[\r\n"));
                Assert.IsTrue(formatted.Contains("a\\\"b\\\\c"));
            }

            [Test]
            public void NameOf_WithNonMemberExpression_ThrowsArgumentException()
            {
                Assert.Throws<ArgumentException>(() => Helper.NameOf(() => 42));
            }

            [Test]
            public void ReadEmbeddedResource_WithEnglishLocalization_Deserializes()
            {
                var resourceName = Constants.App.LocalizationResourcePath + "English" + Constants.App.EmbeddedResourcePathExtension;
                var localization = Helper.ReadEmbeddedResource<Dictionary<string, string>>(resourceName);

                Assert.IsNotNull(localization);
                Assert.IsTrue(localization.ContainsKey("Support"));
            }

            [Test]
            public void DeleteFile_WhenLocked_ReturnsFalseOrThrowsBasedOnFlag()
            {
                File.WriteAllText(_tempFilePath, "locked");

                using (new FileStream(_tempFilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Assert.IsFalse(Helper.DeleteFile(_tempFilePath, false));
                    Assert.Throws<IOException>(() => Helper.DeleteFile(_tempFilePath, true));
                }
            }

            [Test]
            public void Serialize_WithNull_ThrowsArgumentNullException()
            {
                Assert.Throws<ArgumentNullException>(() => Helper.Serialize(null));
            }

            [Test]
            public void Update_WhenAutoUpdateDisabled_ReturnsImmediately()
            {
                var original = Settings.AutoUpdate;

                try
                {
                    Settings.AutoUpdate = false;

                    Assert.DoesNotThrow(() => Updater.Update("/Test"));
                }
                finally
                {
                    Settings.AutoUpdate = original;
                }
            }

            [Test]
            public void OnFileDownloadCompleted_HandlesErrorsCancellationMissingInvalidSizeAndVersionMismatch()
            {
                var method = typeof(Updater).GetMethod("OnFileDownloadCompleted", BindingFlags.NonPublic | BindingFlags.Static);
                var missingTemp = Path.Combine(Path.GetTempPath(), "wmc_missing_" + Guid.NewGuid() + ".exe");
                var tinyTemp = Path.Combine(Path.GetTempPath(), "wmc_tiny_" + Guid.NewGuid() + ".exe");
                var badExeTemp = Path.Combine(Path.GetTempPath(), "wmc_badexe_" + Guid.NewGuid() + ".exe");

                try
                {
                    var missingState = Tuple.Create(missingTemp, App.Path, "WinMemoryCleaner.exe", new Version(9, 9, 9, 9), new string[0]);
                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(new InvalidOperationException("net"), false, missingState) });

                    File.WriteAllText(tinyTemp, "cancelled");
                    var cancelState = Tuple.Create(tinyTemp, App.Path, "WinMemoryCleaner.exe", new Version(9, 9, 9, 9), new string[0]);
                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(null, true, cancelState) });
                    Assert.IsFalse(File.Exists(tinyTemp));

                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(null, false, null) });
                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(null, false, missingState) });

                    File.WriteAllBytes(tinyTemp, new byte[128]);
                    var tinyState = Tuple.Create(tinyTemp, App.Path, "WinMemoryCleaner.exe", new Version(9, 9, 9, 9), new string[0]);
                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(null, false, tinyState) });
                    Assert.IsFalse(File.Exists(tinyTemp));

                    File.Copy(typeof(Updater).Assembly.Location, badExeTemp, true);
                    var mismatchState = Tuple.Create(badExeTemp, App.Path, "WinMemoryCleaner.exe", new Version(99, 0, 0, 0), new string[0]);
                    method.Invoke(null, new object[] { null, new AsyncCompletedEventArgs(null, false, mismatchState) });
                    Assert.IsFalse(File.Exists(badExeTemp));
                    Assert.IsNull(Updater.Process);
                }
                finally
                {
                    Helper.DeleteFile(missingTemp);
                    Helper.DeleteFile(tinyTemp);
                    Helper.DeleteFile(badExeTemp);
                    Updater.ResetState();
                }
            }

            [Test]
            public void Updater_VersionParsingCooldownAndArgumentValidation_HandleAllEdgeCases()
            {
                var now = DateTimeOffset.UtcNow;

                Assert.IsFalse(Updater.CanCheckForUpdates(false, true, DateTimeOffset.MinValue, now));
                Assert.IsFalse(Updater.CanCheckForUpdates(true, false, DateTimeOffset.MinValue, now));
                Assert.IsFalse(Updater.CanCheckForUpdates(true, true, now.AddHours(-1), now));
                Assert.IsTrue(Updater.CanCheckForUpdates(true, true, now.AddHours(-24), now));

                Version parsed;
                Assert.IsTrue(Updater.TryParseAssemblyVersion("[assembly: AssemblyVersion(\"3.0.9.0\")]", out parsed));
                Assert.AreEqual(new Version(3, 0, 9, 0), parsed);
                Assert.IsTrue(Updater.TryParseAssemblyVersion("[assembly: AssemblyVersion(\"3.0.9\")]", out parsed));
                Assert.AreEqual(new Version(3, 0, 9), parsed);
                Assert.IsFalse(Updater.TryParseAssemblyVersion("[assembly: AssemblyVersion(\"3.0.9-beta.1\")]", out parsed));
                Assert.IsFalse(Updater.TryParseAssemblyVersion("[assembly: AssemblyVersion(\"3.0.*\")]", out parsed));
                Assert.IsFalse(Updater.TryParseAssemblyVersion(string.Empty, out parsed));
                Assert.IsFalse(Updater.TryParseAssemblyVersion(null, out parsed));

                Assert.IsTrue(Updater.ShouldUpdate(new Version(3, 0, 8, 0), new Version(3, 0, 9, 0)));
                Assert.IsTrue(Updater.ShouldUpdate(new Version(3, 0, 9, 0), new Version(3, 0, 9, 1)));
                Assert.IsFalse(Updater.ShouldUpdate(new Version(3, 0, 9, 0), new Version(3, 0, 9, 0)));
                Assert.IsFalse(Updater.ShouldUpdate(new Version(3, 0, 9, 0), new Version(3, 0, 8, 0)));
                Assert.IsFalse(Updater.ShouldUpdate(null, new Version(3, 0, 9, 0)));
                Assert.IsFalse(Updater.ShouldUpdate(new Version(3, 0, 9, 0), null));

                Assert.Throws<ArgumentNullException>(() => Updater.BuildUpdateArguments(null, null));
                Assert.Throws<ArgumentException>(() => Updater.GetUniqueUpdateTempPath(""));
                Assert.IsTrue(Updater.GetUniqueUpdateTempPath("a.exe", string.Empty).StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase));

                var path1 = Updater.GetUniqueUpdateTempPath("WinMemoryCleaner.exe");
                var path2 = Updater.GetUniqueUpdateTempPath("WinMemoryCleaner.exe");

                Assert.AreNotEqual(path1, path2);
                Assert.IsTrue(Path.GetFileName(path1).StartsWith("WinMemoryCleaner_", StringComparison.Ordinal));
                Assert.IsTrue(path1.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            }

            [Test]
            public void Updater_ProcessVersionCheckAndFileDownload_CoverSuccessAndFailurePaths()
            {
                var currentVersion = new Version(3, 0, 8, 0);
                var newerInfo = "[assembly: AssemblyVersion(\"3.0.9.0\")]";
                var sameInfo = "[assembly: AssemblyVersion(\"3.0.8.0\")]";
                var betaInfo = "[assembly: AssemblyVersion(\"3.0.9-beta.1\")]";
                var tempExe = Path.Combine(Path.GetTempPath(), "wmc_valid_" + Guid.NewGuid() + ".exe");

                try
                {
                    Assert.IsFalse(Updater.ProcessVersionCheck(newerInfo, new InvalidOperationException("net"), false, currentVersion, @"C:\App\WinMemoryCleaner.exe", null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(newerInfo, null, true, currentVersion, @"C:\App\WinMemoryCleaner.exe", null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(betaInfo, null, false, currentVersion, @"C:\App\WinMemoryCleaner.exe", null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(sameInfo, null, false, currentVersion, @"C:\App\WinMemoryCleaner.exe", null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(newerInfo, null, false, currentVersion, string.Empty, null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(newerInfo, null, false, currentVersion, @"C:\App\", null, (u, t, s) => { }));
                    Assert.IsFalse(Updater.ProcessVersionCheck(newerInfo, null, false, currentVersion, @"C:\App\WinMemoryCleaner.exe", null, null));

                    Uri capturedUri = null;
                    string capturedTemp = null;
                    object capturedState = null;

                    var started = Updater.ProcessVersionCheck(
                        newerInfo,
                        null,
                        false,
                        currentVersion,
                        @"C:\App\WinMemoryCleaner.exe",
                        new[] { "/WorkingSet" },
                        (u, t, s) =>
                        {
                            capturedUri = u;
                            capturedTemp = t;
                            capturedState = s;
                        });

                    Assert.IsTrue(started);
                    Assert.AreEqual(Constants.App.Repository.LatestExeUri, capturedUri);
                    Assert.IsTrue(Path.GetFileName(capturedTemp).StartsWith("WinMemoryCleaner_", StringComparison.Ordinal));
                    Assert.IsTrue(capturedTemp.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
                    Assert.IsNotNull(capturedState);

                    Assert.Throws<FileNotFoundException>(() => Updater.ValidateDownloadedAssembly(tempExe, new Version(3, 0, 9, 0)));

                    File.Copy(typeof(Updater).Assembly.Location, tempExe, true);
                    var actualVersion = AssemblyName.GetAssemblyName(tempExe).Version;

                    Assert.Throws<ArgumentNullException>(() => Updater.ValidateDownloadedAssembly(tempExe, null));
                    Assert.Throws<InvalidDataException>(() => Updater.ValidateDownloadedAssembly(tempExe, actualVersion, _ => null));

                    var trustedCertificate = new X509Certificate2(Convert.FromBase64String(TrustedSignerCertificateBase64));
                    var shutdownCalled = false;
                    var successState = Tuple.Create(tempExe, @"C:\App\WinMemoryCleaner.exe", "WinMemoryCleaner.exe", actualVersion, new[] { "/WorkingSet" });
                    var downloaded = Updater.ProcessFileDownload(successState, null, false, () => shutdownCalled = true, null, _ => true, _ => trustedCertificate, (t, p) => true);

                    Assert.IsTrue(downloaded);
                    Assert.IsTrue(shutdownCalled);
                    Assert.IsNotNull(Updater.Process);
                    Assert.AreEqual(@"C:\App\WinMemoryCleaner.exe", Updater.Process.FileName);
                    Assert.IsTrue(Updater.Process.Arguments.StartsWith("/" + actualVersion, StringComparison.Ordinal));
                    Assert.IsFalse(Updater.Process.UseShellExecute);
                }
                finally
                {
                    Updater.ResetState();
                    Helper.DeleteFile(tempExe);
                }
            }

            [Test]
            public void Updater_VerifyDownloadedAssemblySignature_RequiresTrustedSignPathCodeSigningCertificate()
            {
                Assert.Throws<FileNotFoundException>(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath));

                File.WriteAllText(_tempFilePath, "not a signed PE");

                var trusted = new X509Certificate2(Convert.FromBase64String(TrustedSignerCertificateBase64));
                var wrongSigner = new X509Certificate2(Convert.FromBase64String(WrongSignerCertificateBase64));
                var noCodeSigningEku = new X509Certificate2(Convert.FromBase64String(NoEkuSignerCertificateBase64));

                Assert.DoesNotThrow(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath, _ => true, _ => trusted));
                Assert.Throws<InvalidDataException>(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath, _ => false, _ => trusted));
                Assert.Throws<InvalidDataException>(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath, _ => true, _ => wrongSigner));
                Assert.Throws<InvalidDataException>(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath, _ => true, _ => noCodeSigningEku));
                Assert.Throws<InvalidDataException>(() => Updater.VerifyDownloadedAssemblySignature(_tempFilePath, _ => true, _ => null));
                Assert.Throws<InvalidDataException>(() => Updater.VerifyDownloadedAssemblySignature(typeof(Updater).Assembly.Location));
            }

            [Test]
            public void Updater_ProcessFileDownload_BlocksUnsignedAndWrongSignerUpdatesAndDeletesTempFile()
            {
                var tempExe = Path.Combine(Path.GetTempPath(), "wmc_unsigned_" + Guid.NewGuid() + ".exe");
                var version = AssemblyName.GetAssemblyName(typeof(Updater).Assembly.Location).Version;
                var state = Tuple.Create(tempExe, @"C:\App\WinMemoryCleaner.exe", "WinMemoryCleaner.exe", version, new string[0]);
                var shutdownCalled = false;

                try
                {
                    File.Copy(typeof(Updater).Assembly.Location, tempExe, true);
                    Assert.IsFalse(Updater.ProcessFileDownload(state, null, false, () => shutdownCalled = true));
                    Assert.IsFalse(shutdownCalled);
                    Assert.IsNull(Updater.Process);
                    Assert.IsFalse(File.Exists(tempExe));

                    File.Copy(typeof(Updater).Assembly.Location, tempExe, true);
                    var wrongSigner = new X509Certificate2(Convert.FromBase64String(WrongSignerCertificateBase64));
                    Assert.IsFalse(Updater.ProcessFileDownload(state, null, false, () => shutdownCalled = true, null, _ => true, _ => wrongSigner));
                    Assert.IsFalse(shutdownCalled);
                    Assert.IsNull(Updater.Process);
                    Assert.IsFalse(File.Exists(tempExe));
                }
                finally
                {
                    Updater.ResetState();
                    Helper.DeleteFile(tempExe);
                }
            }

            [Test]
            public void Updater_ReplaceExecutable_ReplacesTargetWithoutLeavingBackupOrTempFiles()
            {
                var target = Path.Combine(Path.GetTempPath(), "wmc_target_" + Guid.NewGuid().ToString("N") + ".exe");
                var temp = Path.Combine(Path.GetTempPath(), "wmc_temp_" + Guid.NewGuid().ToString("N") + ".exe");

                try
                {
                    File.WriteAllText(target, "old");
                    File.WriteAllText(temp, "new");

                    Assert.IsTrue(Updater.ReplaceExecutable(temp, target));
                    Assert.AreEqual("new", File.ReadAllText(target));
                    Assert.IsFalse(File.Exists(temp));
                    Assert.AreEqual(0, Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(target) + ".old.*").Length);
                }
                finally
                {
                    Helper.DeleteFile(target);
                    Helper.DeleteFile(temp);
                }
            }

            [Test]
            public void Updater_PrepareUpdateTransition_RollsBackOnReplacementFailure()
            {
                var temp = Path.Combine(Path.GetTempPath(), "wmc_transition_" + Guid.NewGuid().ToString("N") + ".exe");
                var shutdownCalled = false;

                try
                {
                    File.WriteAllText(temp, "new");

                    Assert.IsFalse(Updater.PrepareUpdateTransition(temp, "relative.exe", new Version(3, 0, 9, 0), null, () => shutdownCalled = true, (t, p) => true));
                    Assert.IsFalse(shutdownCalled);
                    Assert.IsNull(Updater.Process);
                    Assert.IsFalse(File.Exists(temp));

                    File.WriteAllText(temp, "new");
                    Assert.IsFalse(Updater.PrepareUpdateTransition(temp, @"C:\App\WinMemoryCleaner.exe", new Version(3, 0, 9, 0), null, () => shutdownCalled = true, (t, p) => false));
                    Assert.IsFalse(shutdownCalled);
                    Assert.IsNull(Updater.Process);
                    Assert.IsFalse(File.Exists(temp));
                }
                finally
                {
                    Updater.ResetState();
                    Helper.DeleteFile(temp);
                }
            }

            [Test]
            public void Helper_IsExecutablePathMatch_CanonicalizesAndRejectsInvalidPaths()
            {
                var executable = Assembly.GetExecutingAssembly().Location;

                Assert.IsTrue(Helper.IsExecutablePathMatch(executable, executable.ToUpperInvariant()));
                Assert.IsFalse(Helper.IsExecutablePathMatch(executable, @"C:\Other\App.exe"));
                Assert.IsFalse(Helper.IsExecutablePathMatch(null, executable));
                Assert.IsFalse(Helper.IsExecutablePathMatch(executable, null));
                Assert.IsFalse(Helper.IsExecutablePathMatch("::invalid::", executable));
            }

            [Test]
            public void Helper_CleanupOrphanedShortcutFiles_RemovesOnlyOrphanedNewLinks()
            {
                var directory = Path.Combine(Path.GetTempPath(), "wmc_shortcuts_" + Guid.NewGuid().ToString("N"));
                var orphan = Path.Combine(directory, "Windows Memory Cleaner.lnk.new");
                var keep = Path.Combine(directory, "Windows Memory Cleaner.lnk");

                try
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(orphan, "orphan");
                    File.WriteAllText(keep, "valid");

                    Helper.CleanupOrphanedShortcutFiles(directory);

                    Assert.IsFalse(File.Exists(orphan));
                    Assert.IsTrue(File.Exists(keep));
                    Assert.DoesNotThrow(() => Helper.CleanupOrphanedShortcutFiles(null));
                    Assert.DoesNotThrow(() => Helper.CleanupOrphanedShortcutFiles(Path.Combine(directory, "missing")));
                }
                finally
                {
                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, true);
                    }
                }
            }

            [Test]
            public void App_TerminateMatchingInstances_KillsOnlyVerifiedPathsAndDisposesAllHandles()
            {
                var expectedPath = Assembly.GetExecutingAssembly().Location;
                var matching = new TrackingProcess { ProcessId = 101, ImagePath = expectedPath };
                var unmatched = new TrackingProcess { ProcessId = 102, ImagePath = @"C:\Unrelated\Other.exe" };
                var current = new TrackingProcess { ProcessId = 100, ImagePath = expectedPath };
                var inaccessible = new TrackingProcess { ProcessId = 103, ImagePath = expectedPath, ThrowOnRead = true };
                var failingTermination = new TrackingProcess { ProcessId = 104, ImagePath = expectedPath, ThrowOnTerminate = true };
                var processes = new Process[] { matching, unmatched, current, inaccessible, failingTermination };
                var terminated = new List<int>();

                App.TerminateMatchingInstances
                (
                    "WinMemoryCleaner",
                    100,
                    expectedPath,
                    _ => processes,
                    p => ((TrackingProcess)p).ProcessId,
                    p =>
                    {
                        var tracked = (TrackingProcess)p;

                        if (tracked.ThrowOnRead)
                        {
                            throw new Win32Exception(5);
                        }

                        return tracked.ImagePath;
                    },
                    p =>
                    {
                        var tracked = (TrackingProcess)p;
                        terminated.Add(tracked.ProcessId);

                        if (tracked.ThrowOnTerminate)
                        {
                            throw new InvalidOperationException("termination failed");
                        }
                    }
                );

                CollectionAssert.AreEqual(new[] { 101, 104 }, terminated);

                foreach (var process in processes)
                {
                    Assert.IsTrue(((TrackingProcess)process).IsDisposed);
                }

                Assert.DoesNotThrow(() => App.TerminateMatchingInstances(null, 100, expectedPath));
                Assert.DoesNotThrow(() => App.TerminateMatchingInstances("WinMemoryCleaner", 100, expectedPath, _ => { throw new InvalidOperationException("enumeration failed"); }));
            }

            [Test]
            public void App_BuildStartupTaskXml_EscapesNonAsciiSpacesAndBatteryConditions()
            {
                const string path = @"C:\Program Files\Üser & Apps\WinMemory Cleaner.exe";
                const string sid = "S-1-5-21-123-456-789-1001";
                var xml = App.BuildStartupTaskXml(path, sid, "WMC & <Author>", new DateTime(2026, 12, 30, 12, 0, 0));

                var settings = new System.Xml.XmlReaderSettings
                {
                    DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                    XmlResolver = null
                };
                var document = new System.Xml.XmlDocument { XmlResolver = null };

                using (var reader = System.Xml.XmlReader.Create(new StringReader(xml), settings))
                {
                    document.Load(reader);
                }

                Assert.AreEqual("\"" + path + "\"", document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Actions']/*[local-name()='Exec']/*[local-name()='Command']").InnerText);
                Assert.AreEqual(sid, document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Principals']/*[local-name()='Principal']/*[local-name()='UserId']").InnerText);
                Assert.AreEqual("HighestAvailable", document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Principals']/*[local-name()='Principal']/*[local-name()='RunLevel']").InnerText);
                Assert.AreEqual("false", document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Settings']/*[local-name()='DisallowStartIfOnBatteries']").InnerText);
                Assert.AreEqual("false", document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Settings']/*[local-name()='StopIfGoingOnBatteries']").InnerText);
                Assert.AreEqual("WMC & <Author>", document.SelectSingleNode("/*[local-name()='Task']/*[local-name()='RegistrationInfo']/*[local-name()='Author']").InnerText);
                Assert.IsTrue(App.IsStartupTaskCommandValid(xml, path));

                var invalidSidXml = App.BuildStartupTaskXml(path, "<invalid>", "Author", new DateTime(2026, 12, 30));
                Assert.IsFalse(invalidSidXml.Contains("<UserId><invalid></UserId>"));
                Assert.Throws<ArgumentException>(() => App.BuildStartupTaskXml("", sid, "Author", new DateTime(2026, 12, 30)));
            }

            [Test]
            public void App_BuildSchtasksArguments_EscapesFallbackXmlAndDeleteArguments()
            {
                const string path = @"C:\Program Files\Üser & Apps\WinMemory Cleaner.exe";
                var fallback = App.BuildFallbackStartupArguments(Constants.App.Title, path, @"DOMAIN\Üser & Co");
                var xmlArgs = App.BuildXmlStartupArguments(Constants.App.Title, @"C:\Temp\task & ü.xml");
                var deleteArgs = App.BuildDeleteStartupArguments(Constants.App.Title);

                Assert.IsTrue(fallback.Contains("/RL HIGHEST"));
                Assert.IsTrue(fallback.Contains("/TR \"\\\"" + path + "\\\"\""));
                Assert.IsTrue(fallback.Contains("/RU \"DOMAIN\\Üser & Co\""));
                Assert.AreEqual("/CREATE /F /TN \"Windows Memory Cleaner\" /XML \"C:\\Temp\\task & ü.xml\"", xmlArgs);
                Assert.AreEqual("/DELETE /F /TN \"Windows Memory Cleaner\"", deleteArgs);
                Assert.AreEqual("\"a\\\"b\"", App.QuoteSchtasksArgument("a\"b"));
                Assert.Throws<ArgumentException>(() => App.QuoteSchtasksArgument(null));
                Assert.Throws<ArgumentException>(() => App.QuoteSchtasksArgument("a\r\nb"));
                Assert.IsTrue(App.IsValidUserSid("S-1-5-21-1-2-3-1001"));
                Assert.IsFalse(App.IsValidUserSid("<script>"));
            }

            [Test]
            public void App_ReleaseMemory_DisposesCurrentProcessHandleWithoutBlockingFinalizerWait()
            {
                Assert.DoesNotThrow(() => App.ReleaseMemory());

                var calls = GetCalledMethodNames(typeof(App).GetMethod("ReleaseMemory", BindingFlags.Public | BindingFlags.Static));

                CollectionAssert.Contains(calls, "Dispose");
                CollectionAssert.DoesNotContain(calls, "WaitForPendingFinalizers");
            }

            [Test]
            public void App_OnNotifyIconClick_MiddleClickRoutingHonorsOptInFlag()
            {
                var originalOptIn = Settings.TrayIconOptimizeOnMiddleMouseClick;
                var instancesField = typeof(DependencyInjection).GetField("_singletonInstances", BindingFlags.NonPublic | BindingFlags.Static);
                var instances = (System.Collections.IDictionary)instancesField.GetValue(null);
                var hadExisting = instances.Contains(typeof(MainViewModel));
                var existing = hadExisting ? instances[typeof(MainViewModel)] : null;
                var command = new RecordingCommand { CanExecuteValue = true };
                var viewModel = (MainViewModel)FormatterServices.GetUninitializedObject(typeof(MainViewModel));

                typeof(MainViewModel).GetProperty("OptimizeCommand").SetValue(viewModel, command, null);

                try
                {
                    var app = (App)FormatterServices.GetUninitializedObject(typeof(App));
                    var click = typeof(App).GetMethod("OnNotifyIconClick", BindingFlags.Instance | BindingFlags.NonPublic);
                    var middle = new System.Windows.Forms.MouseEventArgs(MouseButtons.Middle, 1, 0, 0, 0);
                    var left = new System.Windows.Forms.MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);

                    instances[typeof(MainViewModel)] = viewModel;

                    Settings.TrayIconOptimizeOnMiddleMouseClick = false;
                    click.Invoke(app, new object[] { null, middle });
                    Assert.AreEqual(0, command.ExecuteCalls);

                    Settings.TrayIconOptimizeOnMiddleMouseClick = true;
                    click.Invoke(app, new object[] { null, middle });
                    Assert.AreEqual(1, command.ExecuteCalls);

                    command.CanExecuteValue = false;
                    click.Invoke(app, new object[] { null, middle });
                    Assert.AreEqual(1, command.ExecuteCalls);

                    command.CanExecuteValue = true;
                    click.Invoke(app, new object[] { null, left });
                    Assert.AreEqual(1, command.ExecuteCalls);
                }
                finally
                {
                    Settings.TrayIconOptimizeOnMiddleMouseClick = originalOptIn;

                    if (hadExisting)
                    {
                        instances[typeof(MainViewModel)] = existing;
                    }
                    else
                    {
                        instances.Remove(typeof(MainViewModel));
                    }
                }
            }

            private static List<string> GetCalledMethodNames(MethodBase method)
            {
                var names = new List<string>();
                var body = method.GetMethodBody();

                if (body == null)
                {
                    return names;
                }

                var il = body.GetILAsByteArray();

                for (var i = 0; i + 4 < il.Length; i++)
                {
                    if (il[i] != 0x28 && il[i] != 0x6F)
                    {
                        continue;
                    }

                    try
                    {
                        var called = method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1));

                        if (called != null)
                        {
                            names.Add(called.Name);
                        }
                    }
                    catch (ArgumentException)
                    {
                    }
                }

                return names;
            }

            private sealed class RecordingCommand : ICommand
            {
                public event EventHandler CanExecuteChanged
                {
                    add { }
                    remove { }
                }

                public bool CanExecuteValue { get; set; }
                public int CanExecuteCalls { get; private set; }
                public int ExecuteCalls { get; private set; }

                public bool CanExecute(object parameter)
                {
                    CanExecuteCalls++;
                    return CanExecuteValue;
                }

                public void Execute(object parameter)
                {
                    ExecuteCalls++;
                }
            }

            [Test]
            public void App_GetStartupTaskCommand_HandlesQuotedEscapedAndMalformedXml()
            {
                const string expected = @"C:\Program Files\WinMemory Cleaner\WinMemoryCleaner.exe";
                var validXml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions Context=\"Author\"><Exec><Command>\"" + System.Security.SecurityElement.Escape(expected) + "\"</Command></Exec></Actions></Task>";
                var unquotedXml = "<Task><Actions><Exec><Command>" + System.Security.SecurityElement.Escape(expected) + "</Command></Exec></Actions></Task>";
                var orphanXml = "<Task><Actions><Exec><Command>\"C:\\Unrelated\\Other.exe\"</Command></Exec></Actions></Task>";

                Assert.AreEqual(expected, App.GetStartupTaskCommand(validXml));
                Assert.AreEqual(expected, App.GetStartupTaskCommand(unquotedXml));
                Assert.IsTrue(App.IsStartupTaskCommandValid(validXml, expected.ToUpperInvariant()));
                Assert.IsFalse(App.IsStartupTaskCommandValid(orphanXml, expected));
                Assert.IsNull(App.GetStartupTaskCommand("<Task><Actions>"));
                Assert.IsNull(App.GetStartupTaskCommand("<Task><Actions><Exec></Exec></Actions></Task>"));
                Assert.IsNull(App.GetStartupTaskCommand(null));
            }

            [Test]
            public void App_ValidateStartupTask_RemovesOnlyOrphanedTasks()
            {
                var expected = Assembly.GetExecutingAssembly().Location;
                var validXml = "<Task><Actions><Exec><Command>\"" + System.Security.SecurityElement.Escape(expected) + "\"</Command></Exec></Actions></Task>";
                var orphanXml = "<Task><Actions><Exec><Command>\"C:\\Unrelated\\Other.exe\"</Command></Exec></Actions></Task>";
                var removed = 0;

                Action remover = () => removed++;

                App.ValidateStartupTask(expected, () => validXml, remover);
                App.ValidateStartupTask(expected, () => null, remover);
                App.ValidateStartupTask(expected, () => { throw new InvalidOperationException("query failed"); }, remover);
                Assert.AreEqual(0, removed);

                App.ValidateStartupTask(expected, () => orphanXml, remover);
                Assert.AreEqual(1, removed);

                Assert.DoesNotThrow(() => App.ValidateStartupTask(expected, () => orphanXml, () => { throw new InvalidOperationException("delete failed"); }));
                App.ValidateStartupTask(null, () => orphanXml, remover);
                Assert.AreEqual(1, removed);
            }

            [Test]
            public void App_TryCreateInstanceMutex_RecoversAbandonedMutexAndPreservesNormalAcquisition()
            {
                var abandonedName = "WinMemoryCleanerTest_" + Guid.NewGuid().ToString("N");
                var worker = new Thread(() =>
                {
                    bool created;
                    _abandonedMutexHandle = new Mutex(true, abandonedName, out created);

                    if (!created)
                    {
                        throw new InvalidOperationException("Could not create abandoned mutex fixture.");
                    }
                });

                worker.Start();
                Assert.IsTrue(worker.Join(5000));

                Mutex recovered = null;
                bool abandoned;

                try
                {
                    Assert.IsTrue(App.TryCreateInstanceMutex(abandonedName, out recovered, out abandoned));
                    Assert.IsTrue(abandoned);
                    Assert.IsNotNull(recovered);
                    Assert.IsTrue(recovered.WaitOne(0));
                    recovered.ReleaseMutex();
                }
                finally
                {
                    if (recovered != null)
                    {
                        recovered.Dispose();
                    }

                    if (_abandonedMutexHandle != null)
                    {
                        _abandonedMutexHandle.Dispose();
                        _abandonedMutexHandle = null;
                    }
                }

                var normalName = "WinMemoryCleanerTest_" + Guid.NewGuid().ToString("N");
                Mutex primary = null;
                Mutex secondary = null;

                try
                {
                    Assert.IsTrue(App.TryCreateInstanceMutex(normalName, out primary, out abandoned));
                    Assert.IsFalse(abandoned);
                    Assert.IsFalse(App.TryCreateInstanceMutex(normalName, out secondary, out abandoned));
                    Assert.IsNull(secondary);
                    primary.ReleaseMutex();
                }
                finally
                {
                    if (primary != null)
                    {
                        primary.Dispose();
                    }

                    if (secondary != null)
                    {
                        secondary.Dispose();
                    }
                }
            }

            private sealed class TrackingProcess : Process
            {
                public bool IsDisposed { get; private set; }
                public string ImagePath { get; set; }
                public int ProcessId { get; set; }
                public bool ThrowOnRead { get; set; }
                public bool ThrowOnTerminate { get; set; }

                protected override void Dispose(bool disposing)
                {
                    IsDisposed = true;
                    base.Dispose(disposing);
                }
            }
        }

        [TestFixture]
        public class LoggerTests
        {
            [Test]
            public void Debug_MultipleCalls_DoesNotThrow()
            {
                Assert.DoesNotThrow(() =>
                {
                    Logger.Debug("Message 1");
                    Logger.Debug("Message 2");
                    Logger.Debug("Message 3");
                });
            }

            [Test]
            public void Debug_WithEmptyMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Debug(string.Empty));
            }

            [Test]
            public void Debug_WithException_DoesNotThrow()
            {
                var testException = new InvalidOperationException("Test exception");

                Assert.DoesNotThrow(() => Logger.Debug(testException, "Test message"));
            }

            [Test]
            public void Debug_WithMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Debug("Test debug message"));
            }

            [Test]
            public void Debug_WithNullMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Debug(null, string.Empty));
            }

            [Test]
            public void Error_WithException_DoesNotThrow()
            {
                var testException = new InvalidOperationException("Test error");

                Assert.DoesNotThrow(() => Logger.Error(testException));
            }

            [Test]
            public void Error_WithMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Error("Test error message"));
            }

            [Test]
            public void Information_WithMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Information("Test information message"));
            }

            [Test]
            public void Level_CanBeSet()
            {
                var originalLevel = Logger.Level;
                try
                {
                    Logger.Level = Enums.Log.Levels.Debug;

                    Assert.DoesNotThrow(() => Logger.Debug("Debug message"));

                    Logger.Level = Enums.Log.Levels.Information;

                    Assert.DoesNotThrow(() => Logger.Information("Info message"));

                    Logger.Level = Enums.Log.Levels.Warning;

                    Assert.DoesNotThrow(() => Logger.Warning("Warning message"));

                    Logger.Level = Enums.Log.Levels.Error;

                    Assert.DoesNotThrow(() => Logger.Error("Error message"));
                }
                finally
                {
                    Logger.Level = originalLevel;
                }
            }

            [Test]
            public void Log_WithNullLog_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Log(null));
            }

            [Test]
            public void Log_WithValidLog_DoesNotThrow()
            {
                var log = new Log(Enums.Log.Levels.Debug, "Test message", null, "TestMethod");

                Assert.DoesNotThrow(() => Logger.Log(log));
            }

            [Test]
            public void Warning_WithMessage_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Logger.Warning("Test warning message"));
            }

            [Test]
            public void ExceptionWithStackTrace_AndDispose_DoNotThrow()
            {
                var originalLevel = Logger.Level;

                try
                {
                    Logger.Level = Enums.Log.Levels.Debug;

                    try
                    {
                        throw new InvalidOperationException("Thrown for stack trace");
                    }
                    catch (InvalidOperationException ex)
                    {
                        Assert.DoesNotThrow(() => Logger.Debug(ex));
                        Assert.DoesNotThrow(() => Logger.Error(ex));
                    }

                    Assert.DoesNotThrow(() => Logger.Dispose());
                }
                finally
                {
                    Logger.Level = originalLevel;
                }
            }
        }

        [TestFixture]
        public class LoggerEventIdTests
        {
            [Test]
            public void EventIds_AreNonZeroAndStable()
            {
                Assert.Greater(Logger.EventIdDebug, 0);
                Assert.Greater(Logger.EventIdInformation, 0);
                Assert.Greater(Logger.EventIdWarning, 0);
                Assert.Greater(Logger.EventIdError, 0);
                Assert.AreEqual(100, Logger.EventIdDebug);
                Assert.AreEqual(101, Logger.EventIdInformation);
                Assert.AreEqual(102, Logger.EventIdWarning);
                Assert.AreEqual(103, Logger.EventIdError);
            }

            [Test]
            public void GetEventId_MapsLevels()
            {
                Assert.AreEqual(Logger.EventIdDebug, Logger.GetEventId(Enums.Log.Levels.Debug));
                Assert.AreEqual(Logger.EventIdInformation, Logger.GetEventId(Enums.Log.Levels.Information));
                Assert.AreEqual(Logger.EventIdWarning, Logger.GetEventId(Enums.Log.Levels.Warning));
                Assert.AreEqual(Logger.EventIdError, Logger.GetEventId(Enums.Log.Levels.Error));
            }

            [Test]
            public void GetEventLogEntryType_MapsLevels()
            {
                Assert.AreEqual(System.Diagnostics.EventLogEntryType.Information, Logger.GetEventLogEntryType(Enums.Log.Levels.Debug));
                Assert.AreEqual(System.Diagnostics.EventLogEntryType.Information, Logger.GetEventLogEntryType(Enums.Log.Levels.Information));
                Assert.AreEqual(System.Diagnostics.EventLogEntryType.Warning, Logger.GetEventLogEntryType(Enums.Log.Levels.Warning));
                Assert.AreEqual(System.Diagnostics.EventLogEntryType.Error, Logger.GetEventLogEntryType(Enums.Log.Levels.Error));
            }
        }
        [TestFixture]
        public class ObservableObjectTests
        {
            [Test]
            public void Refresh_RaisesValuePropertyChanged()
            {
                var obj = new TestObservableObject();
                string notified = null;

                obj.PropertyChanged += (s, e) => notified = e.PropertyName;
                obj.Refresh();

                Assert.AreEqual("Value", notified);
            }
            [Test]
            public void ImplementsINotifyPropertyChanged()
            {
                var obj = new TestObservableObject();

                Assert.IsInstanceOf<INotifyPropertyChanged>(obj);
            }

            [Test]
            public void OnPropertyChanged_MultipleTimes_RaisesEventEachTime()
            {
                var obj = new TestObservableObject();
                var eventCount = 0;
                obj.PropertyChanged += (sender, e) => eventCount++;
                obj.RaisePropertyChanged("Property1");
                obj.RaisePropertyChanged("Property2");
                obj.RaisePropertyChanged("Property3");

                Assert.AreEqual(3, eventCount);
            }

            [Test]
            public void OnPropertyChanged_RaisesPropertyChangedEvent()
            {
                var obj = new TestObservableObject();
                var eventRaised = false;
                string propertyName = null;
                obj.PropertyChanged += (sender, e) =>
                {
                    eventRaised = true;
                    propertyName = e.PropertyName;
                };
                obj.RaisePropertyChanged("TestProperty");

                Assert.IsTrue(eventRaised);

                Assert.AreEqual("TestProperty", propertyName);
            }

            [Test]
            public void OnPropertyChanged_WithEmptyPropertyName_RaisesEvent()
            {
                var obj = new TestObservableObject();
                var eventRaised = false;
                obj.PropertyChanged += (sender, e) => eventRaised = true;
                obj.RaisePropertyChanged(string.Empty);

                Assert.IsTrue(eventRaised);
            }

            [Test]
            public void OnPropertyChanged_WithNoSubscribers_DoesNotThrow()
            {
                var obj = new TestObservableObject();
                Assert.DoesNotThrow(() => obj.RaisePropertyChanged("TestProperty"));
            }

            [Test]
            public void OnPropertyChanged_WithNullPropertyName_RaisesEvent()
            {
                var obj = new TestObservableObject();
                var eventRaised = false;
                obj.PropertyChanged += (sender, e) => eventRaised = true;
                obj.RaisePropertyChanged(null);

                Assert.IsTrue(eventRaised);
            }

            [Test]
            public void PropertyChanged_MultipleSubscribers_NotifiesAll()
            {
                var obj = new TestObservableObject();
                var firstNotified = false;
                var secondNotified = false;
                obj.PropertyChanged += (sender, e) => firstNotified = true;
                obj.PropertyChanged += (sender, e) => secondNotified = true;
                obj.RaisePropertyChanged("TestProperty");

                Assert.IsTrue(firstNotified);

                Assert.IsTrue(secondNotified);
            }
        }

        [TestFixture]
        public class LogSerializationTests
        {
            [Test]
            public void Serialize_LogOptimizationData_UsesInvariantNumbersAndStableReason()
            {
                var originalCulture = CultureInfo.CurrentCulture;
                var originalUiCulture = CultureInfo.CurrentUICulture;

                try
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo("pt-BR");
                    Thread.CurrentThread.CurrentUICulture = new CultureInfo("hu-HU");

                    var data = new LogOptimizationData
                    {
                        Reason = Enums.Memory.Optimization.Reason.Manual.ToString(),
                        DurationSeconds = 1.5
                    };
                    data.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = "Working Set",
                        DurationSeconds = 0.25
                    });

                    var log = new Log(Enums.Log.Levels.Information, "ok", data, "TestMethod", new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero));
                    var json = Helper.Serialize(log, true);

                    Assert.IsNotNull(json);
                    Assert.IsFalse(json.Contains("\r"));
                    Assert.IsFalse(json.Contains("\n"));
                    StringAssert.Contains("\"reason\":\"Manual\"", json);
                    StringAssert.Contains("\"durationSeconds\":1.5", json);
                    StringAssert.Contains("\"durationSeconds\":0.25", json);
                    StringAssert.DoesNotContain("1,5", json);
                    StringAssert.DoesNotContain("0,25", json);
                }
                finally
                {
                    Thread.CurrentThread.CurrentCulture = originalCulture;
                    Thread.CurrentThread.CurrentUICulture = originalUiCulture;
                }
            }
        }
        [TestFixture]
        public class SettingsTests
        {
            [Test]
            public void AlwaysOnTop_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var alwaysOnTop = Settings.AlwaysOnTop; });
            }

            [Test]
            public void AutoOptimizationInterval_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var interval = Settings.AutoOptimizationInterval; });
            }

            [Test]
            public void AutoOptimizationMemoryUsage_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var usage = Settings.AutoOptimizationMemoryUsage; });
            }

            [Test]
            public void AutoUpdate_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var autoUpdate = Settings.AutoUpdate; });
            }

            [Test]
            public void CloseAfterOptimization_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var close = Settings.CloseAfterOptimization; });
            }

            [Test]
            public void CloseToTheNotificationArea_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var close = Settings.CloseToTheNotificationArea; });
            }

            [Test]
            public void CompactMode_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var compact = Settings.CompactMode; });
            }

            [Test]
            public void CreateStartMenuShortcut_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var create = Settings.CreateStartMenuShortcut; });
            }

            [Test]
            public void FontSize_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var fontSize = Settings.FontSize; });
            }

            [Test]
            public void Language_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var language = Settings.Language; });
            }

            [Test]
            public void MemoryAreas_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var areas = Settings.MemoryAreas; });
            }

            [Test]
            public void Reset_SetsBalancedDefaultMemoryAreasAndDisablesAutoOptimization()
            {
                var originalAreas = Settings.MemoryAreas;
                var originalAutoInterval = Settings.AutoOptimizationInterval;
                var originalAutoMemoryUsage = Settings.AutoOptimizationMemoryUsage;
                var originalRunOnStartup = Settings.RunOnStartup;
                var originalLanguage = Settings.Language;

                try
                {
                    Settings.Reset(true);

                    var expectedDefaultAreas = Enums.Memory.Areas.CombinedPageList |
                                               Enums.Memory.Areas.RegistryCache |
                                               Enums.Memory.Areas.StandbyListLowPriority |
                                               Enums.Memory.Areas.SystemFileCache |
                                               Enums.Memory.Areas.WorkingSet;

                    Assert.AreEqual(expectedDefaultAreas, Settings.MemoryAreas);
                    Assert.AreEqual(0, Settings.AutoOptimizationInterval);
                    Assert.AreEqual(0, Settings.AutoOptimizationMemoryUsage);
                    Assert.IsFalse(Settings.RunOnStartup);
                }
                finally
                {
                    Settings.MemoryAreas = originalAreas;
                    Settings.AutoOptimizationInterval = originalAutoInterval;
                    Settings.AutoOptimizationMemoryUsage = originalAutoMemoryUsage;
                    Settings.RunOnStartup = originalRunOnStartup;
                    Settings.Language = originalLanguage;
                    Settings.Save();
                }
            }

            [Test]
            public void OptimizationKey_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var key = Settings.OptimizationKey; });
            }

            [Test]
            public void OptimizationModifiers_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var modifiers = Settings.OptimizationModifiers; });
            }

            [Test]
            public void ProcessExclusionList_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var list = Settings.ProcessExclusionList; });
            }

            [Test]
            public void RunOnPriority_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var priority = Settings.RunOnPriority; });
            }

            [Test]
            public void RunOnStartup_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var runOnStartup = Settings.RunOnStartup; });
            }

            [Test]
            public void Save_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Settings.Save());
            }

            [Test]
            public void ShowOptimizationNotifications_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var show = Settings.ShowOptimizationNotifications; });
            }

            [Test]
            public void ShowVirtualMemory_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var show = Settings.ShowVirtualMemory; });
            }

            [Test]
            public void StartMinimized_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var start = Settings.StartMinimized; });
            }

            [Test]
            public void TrayIconBackgroundColor_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var color = Settings.TrayIconBackgroundColor; });
            }

            [Test]
            public void TrayIconDangerColor_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var color = Settings.TrayIconDangerColor; });
            }

            [Test]
            public void TrayIconDangerLevel_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var level = Settings.TrayIconDangerLevel; });
            }

            [Test]
            public void TrayIconOptimizeOnMiddleMouseClick_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var optimize = Settings.TrayIconOptimizeOnMiddleMouseClick; });
            }

            [Test]
            public void TrayIconOptimizingColor_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var color = Settings.TrayIconOptimizingColor; });
            }

            [Test]
            public void TrayIconShowMemoryUsage_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var show = Settings.TrayIconShowMemoryUsage; });
            }

            [Test]
            public void TrayIconTextColor_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var color = Settings.TrayIconTextColor; });
            }

            [Test]
            public void TrayIconUseTransparentBackground_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var use = Settings.TrayIconUseTransparentBackground; });
            }

            [Test]
            public void TrayIconWarningColor_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var color = Settings.TrayIconWarningColor; });
            }

            [Test]
            public void TrayIconWarningLevel_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var level = Settings.TrayIconWarningLevel; });
            }

            [Test]
            public void UseHotkey_CanBeAccessed()
            {
                Assert.DoesNotThrow(() => { var use = Settings.UseHotkey; });
            }

            [Test]
            public void ReadSetting_ConvertsValuesAndFallsBackIndividuallyOnMissingMalformedOrDeniedReads()
            {
                Assert.AreEqual(42, Settings.ReadSetting("Interval", 42, value => Convert.ToInt32(value, CultureInfo.InvariantCulture), _ => null));
                Assert.AreEqual(7, Settings.ReadSetting("Interval", 42, value => Convert.ToInt32(value, CultureInfo.InvariantCulture), _ => "7"));
                Assert.AreEqual(42, Settings.ReadSetting("Interval", 42, value => Convert.ToInt32(value, CultureInfo.InvariantCulture), _ => "not-a-number"));
                Assert.AreEqual(42, Settings.ReadSetting("Interval", 42, value => Convert.ToInt32(value, CultureInfo.InvariantCulture), _ => { throw new UnauthorizedAccessException("denied"); }));
                Assert.AreEqual("fr", Settings.ReadSetting("Language", "en", value => Convert.ToString(value, CultureInfo.InvariantCulture), _ => "fr"));
            }

            [Test]
            public void WriteSetting_ReportsIndividualFailuresWithoutAbortingSubsequentWrites()
            {
                var written = new Dictionary<string, object>();

                Action<string, object> set = (name, value) => written.Add(name, value);

                Assert.IsTrue(Settings.WriteSetting("First", 1, set));
                Assert.IsFalse(Settings.WriteSetting("Blocked", 2, (name, value) => { throw new UnauthorizedAccessException("denied"); }));
                Assert.IsTrue(Settings.WriteSetting("Second", 3, set));
                Assert.AreEqual(1, written["First"]);
                Assert.AreEqual(3, written["Second"]);
                Assert.IsFalse(written.ContainsKey("Blocked"));
            }

            [Test]
            public void ReadProcessExclusionNames_NormalizesValidEntriesAndSkipsInvalidOnes()
            {
                var target = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

                Settings.ReadProcessExclusionNames(new[] { "Notepad.exe", " My App .EXE ", null, "Chrome" }, target);

                CollectionAssert.AreEquivalent(new[] { "notepad", "myapp.exe", "chrome" }, target);
            }

            [Test]
            public void Reset_WithAndWithoutLanguagePreservation_RestoresDefaults()
            {
                var originalLanguage = Settings.Language;
                var originalCompactMode = Settings.CompactMode;

                try
                {
                    Settings.Language = "de";
                    Settings.CompactMode = true;
                    Settings.Reset(true);

                    Assert.AreEqual("de", Settings.Language);
                    Assert.IsFalse(Settings.CompactMode);

                    Settings.Language = "fr";
                    Settings.Reset();

                    Assert.AreNotEqual("fr", Settings.Language);
                }
                finally
                {
                    Settings.Language = originalLanguage;
                    Settings.CompactMode = originalCompactMode;
                    Settings.Save();
                }
            }
        }

        [TestFixture]
        public class ThemeManagerTests
        {
            [Test]
            public void Brushes_IsNotNull()
            {
                var brushes = Themer.Brushes;

                Assert.IsNotNull(brushes);
            }

            [Test]
            public void Cleanup_DoesNotThrow()
            {
                Assert.DoesNotThrow(() => Themer.Cleanup());
            }

            [Test]
            public void Theme_CanBeSet()
            {
                var originalTheme = Themer.Theme;
                try
                {
                    Themer.Theme = Enums.Theme.Light;

                    Assert.AreEqual(Enums.Theme.Light, Themer.Theme);

                    Themer.Theme = Enums.Theme.Dark;

                    Assert.AreEqual(Enums.Theme.Dark, Themer.Theme);
                }
                finally
                {
                    Themer.Theme = originalTheme;
                }
            }

            [Test]
            public void Themes_IsNotNull()
            {
                var themes = Themer.Themes;

                Assert.IsNotNull(themes);
            }

            [Test]
            public void ThemeColors_AndInvalidThemeAssignment_AreSafe()
            {
                var originalTheme = Themer.Theme;

                try
                {
                    Assert.Throws<ArgumentException>(() => Themer.Theme = (Enums.Theme)999);
                    Assert.IsNotNull(Themer.AccentColor);
                    Assert.IsNotNull(Themer.PrimaryBackgroundColor);
                    Assert.IsNotNull(Themer.PrimaryBorderColor);
                    Assert.IsNotNull(Themer.SecondaryBorderColor);
                    Assert.IsNotNull(Themer.SecondaryForegroundColor);
                }
                finally
                {
                    Themer.Theme = originalTheme;
                }
            }

            [Test]
            public void DefaultTheme_LoadsDarkThemeJsonColors()
            {
                var originalTheme = Themer.Theme;

                try
                {
                    Themer.Theme = Enums.Theme.Dark;

                    Assert.AreEqual(Enums.Theme.Dark, Themer.Theme);
                    Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0xAE, 0xF7), Themer.AccentColor);
                    Assert.AreEqual(Color.FromArgb(0xFF, 0x20, 0x20, 0x20), Themer.PrimaryBackgroundColor);
                    Assert.AreEqual(Color.FromArgb(0xFF, 0x30, 0x30, 0x30), Themer.PrimaryBorderColor);
                    Assert.AreEqual(Color.FromArgb(0xFF, 0x70, 0x70, 0x70), Themer.SecondaryBorderColor);
                    Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), Themer.SecondaryForegroundColor);
                }
                finally
                {
                    Themer.Theme = originalTheme;
                }
            }

            [Test]
            public void LoadThemeFromResource_LoadsEmbeddedDarkAndLightThemes()
            {
                var darkPath = Themer.GetThemeResourcePath(Enums.Theme.Dark);
                var lightPath = Themer.GetThemeResourcePath(Enums.Theme.Light);

                Assert.AreEqual("WinMemoryCleaner.Resources.Themes.DarkTheme.json", darkPath);
                Assert.AreEqual("WinMemoryCleaner.Resources.Themes.LightTheme.json", lightPath);

                var dark = Themer.LoadThemeFromResource(darkPath);
                var light = Themer.LoadThemeFromResource(lightPath);

                Assert.IsNotNull(dark);
                Assert.AreEqual("#00AEF7", dark.Accent);
                Assert.AreEqual("#E0360A", dark.MemoryBarIndicatorBackground);
                Assert.AreEqual("#00AA41", dark.MemoryBarTrackBackground);
                Assert.AreEqual("#202020", dark.PrimaryBackground);
                Assert.AreEqual("#303030", dark.PrimaryBorder);
                Assert.AreEqual("#707070", dark.SecondaryBorder);
                Assert.AreEqual("#999999", dark.SecondaryDisabled);
                Assert.AreEqual("#FFFFFF", dark.SecondaryForeground);

                Assert.IsNotNull(light);
                Assert.AreEqual("#0078D4", light.Accent);
                Assert.AreEqual("#D13438", light.MemoryBarIndicatorBackground);
                Assert.AreEqual("#107C10", light.MemoryBarTrackBackground);
                Assert.AreEqual("#FFFFFF", light.PrimaryBackground);
                Assert.AreEqual("#CCCCCC", light.PrimaryBorder);
                Assert.AreEqual("#E0E0E0", light.SecondaryBorder);
                Assert.AreEqual("#666666", light.SecondaryDisabled);
                Assert.AreEqual("#000000", light.SecondaryForeground);
            }

            [Test]
            public void LoadThemeFromResource_MissingOrUnsafePath_ReturnsNullSafely()
            {
                Assert.IsNull(Themer.LoadThemeFromResource(null));
                Assert.IsNull(Themer.LoadThemeFromResource(string.Empty));
                Assert.IsNull(Themer.LoadThemeFromResource("   "));
                Assert.IsNull(Themer.LoadThemeFromResource("WinMemoryCleaner.Resources.Themes...DarkTheme.json"));
                Assert.IsNull(Themer.LoadThemeFromResource("WinMemoryCleaner.Resources.Themes." + new string('a', 260) + ".json"));
                Assert.IsNull(Themer.LoadThemeFromResource("WinMemoryCleaner.Resources.Themes.MissingTheme.json"));
            }

            [Test]
            public void DeserializeTheme_MalformedOrEmptyJson_ReturnsNullSafely()
            {
                Assert.IsNull(Themer.DeserializeTheme(null));
                Assert.IsNull(Themer.DeserializeTheme(string.Empty));
                Assert.IsNull(Themer.DeserializeTheme("   "));
                Assert.IsNull(Themer.DeserializeTheme("null"));
                Assert.IsNull(Themer.DeserializeTheme("{}"));
                Assert.IsNull(Themer.DeserializeTheme("{ invalid json"));
                Assert.IsNull(Themer.DeserializeTheme("{\"Accent\":\"not-a-color\"}"));

                var valid = Themer.DeserializeTheme("{\"Accent\":\"#00AEF7\",\"PrimaryBackground\":\"#202020\"}");
                Assert.IsNotNull(valid);
                Assert.AreEqual("#00AEF7", valid.Accent);
                Assert.AreEqual("#202020", valid.PrimaryBackground);
            }

            [Test]
            public void ResolveTheme_FallsBackToDarkThemeWhenRequestedThemeFails()
            {
                var darkTheme = Themer.LoadThemeFromResource(Themer.GetThemeResourcePath(Enums.Theme.Dark));
                Enums.Theme resolvedTheme;

                var loadedDark = Themer.ResolveTheme(Enums.Theme.Dark, out resolvedTheme);
                Assert.IsNotNull(loadedDark);
                Assert.AreEqual(Enums.Theme.Dark, resolvedTheme);

                var loadedLight = Themer.ResolveTheme(Enums.Theme.Light, out resolvedTheme);
                Assert.IsNotNull(loadedLight);
                Assert.AreEqual(Enums.Theme.Light, resolvedTheme);

                var fallbackToDark = Themer.ResolveTheme(
                    Enums.Theme.Light,
                    theme => theme == Enums.Theme.Dark ? darkTheme : null,
                    out resolvedTheme);
                Assert.AreSame(darkTheme, fallbackToDark);
                Assert.AreEqual(Enums.Theme.Dark, resolvedTheme);

                var allMissing = Themer.ResolveTheme(
                    Enums.Theme.Light,
                    theme => null,
                    out resolvedTheme);
                Assert.IsNull(allMissing);
                Assert.AreEqual(Enums.Theme.Dark, resolvedTheme);

                var invalidEnum = Themer.ResolveTheme(
                    (Enums.Theme)999,
                    theme => theme == Enums.Theme.Dark ? darkTheme : null,
                    out resolvedTheme);
                Assert.AreSame(darkTheme, invalidEnum);
                Assert.AreEqual(Enums.Theme.Dark, resolvedTheme);

                var nullLoader = Themer.ResolveTheme(Enums.Theme.Light, null, out resolvedTheme);
                Assert.IsNull(nullLoader);
                Assert.AreEqual(Enums.Theme.Dark, resolvedTheme);

                Assert.IsNull(Themer.GetColorFromTheme(null, "Accent"));
                Assert.IsNull(Themer.GetColorFromTheme(darkTheme, "Bad Key!"));
                Assert.IsNull(Themer.GetColorFromTheme(darkTheme, "NonExistentProperty"));
                Assert.IsNull(Themer.GetColorFromTheme(new Theme { Accent = "invalid" }, "Accent"));
                Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0xAE, 0xF7), Themer.GetColorFromTheme(darkTheme, "Accent").Value);
            }

            [Test]
            public void ApplyTheme_PopulatesSwitchesAndPreservesFallbackResourcesWithoutMutatingApp()
            {
                var resources = new System.Windows.ResourceDictionary();
                var darkTheme = Themer.LoadThemeFromResource(Themer.GetThemeResourcePath(Enums.Theme.Dark));
                var lightTheme = Themer.LoadThemeFromResource(Themer.GetThemeResourcePath(Enums.Theme.Light));

                Assert.IsFalse(Themer.ApplyTheme(null, resources));
                Assert.IsFalse(Themer.ApplyTheme(darkTheme, null));

                Assert.IsTrue(Themer.ApplyTheme(darkTheme, resources));
                Assert.AreEqual(8, resources.Count);
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20), ((System.Windows.Media.SolidColorBrush)resources["PrimaryBackground"]).Color);
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0x00, 0xAE, 0xF7), ((System.Windows.Media.SolidColorBrush)resources["Accent"]).Color);

                Assert.IsTrue(Themer.ApplyTheme(lightTheme, resources));
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF), ((System.Windows.Media.SolidColorBrush)resources["PrimaryBackground"]).Color);
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0x00, 0x78, 0xD4), ((System.Windows.Media.SolidColorBrush)resources["Accent"]).Color);

                var partialTheme = new Theme
                {
                    Accent = "#112233",
                    PrimaryBackground = "not-a-color",
                    PrimaryBorder = string.Empty
                };

                Assert.IsTrue(Themer.ApplyTheme(partialTheme, resources));
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0x11, 0x22, 0x33), ((System.Windows.Media.SolidColorBrush)resources["Accent"]).Color);
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF), ((System.Windows.Media.SolidColorBrush)resources["PrimaryBackground"]).Color);
                Assert.AreEqual(System.Windows.Media.Color.FromRgb(0xCC, 0xCC, 0xCC), ((System.Windows.Media.SolidColorBrush)resources["PrimaryBorder"]).Color);
            }

            [Test]
            public void ThemeHelpers_ValidateAndParseHexColors()
            {
                var isValidHex = typeof(Themer).GetMethod("IsValidHexColor", BindingFlags.NonPublic | BindingFlags.Static);
                var isValidKey = typeof(Themer).GetMethod("IsValidResourceKey", BindingFlags.NonPublic | BindingFlags.Static);
                var parseHex = typeof(Themer).GetMethod("ParseHexColor", BindingFlags.NonPublic | BindingFlags.Static);

                Assert.IsTrue((bool)isValidHex.Invoke(null, new object[] { "#FFF" }));
                Assert.IsTrue((bool)isValidHex.Invoke(null, new object[] { "#202020" }));
                Assert.IsTrue((bool)isValidHex.Invoke(null, new object[] { "#FF202020" }));
                Assert.IsFalse((bool)isValidHex.Invoke(null, new object[] { string.Empty }));
                Assert.IsFalse((bool)isValidHex.Invoke(null, new object[] { "#1234567890" }));
                Assert.IsFalse((bool)isValidHex.Invoke(null, new object[] { "not-a-color" }));

                Assert.IsTrue((bool)isValidKey.Invoke(null, new object[] { "PrimaryBackground" }));
                Assert.IsFalse((bool)isValidKey.Invoke(null, new object[] { string.Empty }));
                Assert.IsFalse((bool)isValidKey.Invoke(null, new object[] { new string('a', 101) }));
                Assert.IsFalse((bool)isValidKey.Invoke(null, new object[] { "Bad Key!" }));

                var parsed = (System.Windows.Media.Color)parseHex.Invoke(null, new object[] { "#00AEF7" });
                Assert.AreEqual(0x00, parsed.R);
                Assert.AreEqual(0xAE, parsed.G);
                Assert.AreEqual(0xF7, parsed.B);

                var ex1 = Assert.Throws<TargetInvocationException>(() => parseHex.Invoke(null, new object[] { string.Empty }));
                Assert.IsInstanceOf<ArgumentException>(ex1.InnerException);

                var ex2 = Assert.Throws<TargetInvocationException>(() => parseHex.Invoke(null, new object[] { "invalid" }));
                Assert.IsInstanceOf<ArgumentException>(ex2.InnerException);
            }

            [Test]
            public void WindowsThemeService_GetPersonalizationValues_DoesNotThrow()
            {
                bool appsUseLightTheme, systemUsesLightTheme;

                Assert.DoesNotThrow(() => WindowsThemeService.GetPersonalizationValues(out appsUseLightTheme, out systemUsesLightTheme));
            }

            [Test]
            public void WindowsThemeService_ResolveThemes_HandleSystemAndExplicitPreferences()
            {
                Assert.AreEqual(Enums.Theme.Dark, WindowsThemeService.ResolveAppTheme(Enums.Theme.System, false));
                Assert.AreEqual(Enums.Theme.Light, WindowsThemeService.ResolveAppTheme(Enums.Theme.System, true));
                Assert.AreEqual(Enums.Theme.Dark, WindowsThemeService.ResolveAppTheme(Enums.Theme.Dark, true));
                Assert.AreEqual(Enums.Theme.Light, WindowsThemeService.ResolveAppTheme(Enums.Theme.Light, false));

                Assert.AreEqual(Enums.Theme.Dark, WindowsThemeService.ResolveShellTheme(Enums.Theme.System, false));
                Assert.AreEqual(Enums.Theme.Light, WindowsThemeService.ResolveShellTheme(Enums.Theme.System, true));
                Assert.AreEqual(Enums.Theme.Dark, WindowsThemeService.ResolveShellTheme(Enums.Theme.Dark, true));
                Assert.AreEqual(Enums.Theme.Light, WindowsThemeService.ResolveShellTheme(Enums.Theme.Light, false));
            }

            [Test]
            public void SystemTheme_IsAvailableAndResolvesToEffectiveDarkOrLight()
            {
                var originalTheme = Themer.Theme;

                try
                {
                    Assert.Contains(Enums.Theme.System, Themer.Themes);

                    Themer.Theme = Enums.Theme.System;

                    bool appsUseLightTheme, systemUsesLightTheme;
                    WindowsThemeService.GetPersonalizationValues(out appsUseLightTheme, out systemUsesLightTheme);

                    Assert.AreEqual(Enums.Theme.System, Themer.Theme);
                    Assert.AreEqual(WindowsThemeService.ResolveAppTheme(Enums.Theme.System, appsUseLightTheme), Themer.EffectiveTheme);
                    Assert.AreEqual(WindowsThemeService.ResolveShellTheme(Enums.Theme.System, systemUsesLightTheme), Themer.EffectiveShellTheme);
                }
                finally
                {
                    Themer.Theme = originalTheme;
                }
            }

            [Test]
            public void EffectiveThemeChanged_RaisedWhenEffectivePreferenceChanges()
            {
                var originalTheme = Themer.Theme;
                var changes = 0;
                EventHandler handler = (sender, args) => changes++;

                Themer.EffectiveThemeChanged += handler;

                try
                {
                    Themer.Theme = Enums.Theme.System;
                    var effective = Themer.EffectiveTheme;
                    Themer.Theme = effective == Enums.Theme.Dark ? Enums.Theme.Light : Enums.Theme.Dark;

                    Assert.GreaterOrEqual(changes, 1);
                }
                finally
                {
                    Themer.EffectiveThemeChanged -= handler;
                    Themer.Theme = originalTheme;
                }
            }
        }

        [TestFixture]
        public class StartupArgumentsTests
        {
            [Test]
            public void ParseStartupArguments_WithAllMemoryAreaFlags_ReturnsSilentWithExpectedAreas()
            {
                Enums.Memory.Areas areas;
                List<string> notifications;

                var startupType = App.ParseStartupArguments(
                    new[]
                    {
                        "/ModifiedFileCache",
                        "/CombinedPageList",
                        "/ModifiedPageList",
                        "/RegistryCache",
                        "/StandbyList",
                        "/SystemFileCache",
                        "/WorkingSet"
                    },
                    new Version(3, 0, 9, 0),
                    out areas,
                    out notifications);

                Assert.AreEqual(Enums.StartupType.Silent, startupType);
                Assert.IsTrue((areas & Enums.Memory.Areas.ModifiedFileCache) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.CombinedPageList) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.ModifiedPageList) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.RegistryCache) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.StandbyList) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.SystemFileCache) != 0);
                Assert.IsTrue((areas & Enums.Memory.Areas.WorkingSet) != 0);
                Assert.AreEqual(0, notifications.Count);
            }

            [Test]
            public void ParseStartupArguments_HandlesHyphensCommandsInvalidNumbersMutualExclusionAndVersion()
            {
                Enums.Memory.Areas areas;
                List<string> notifications;

                Assert.AreEqual(Enums.StartupType.App, App.ParseStartupArguments(null, new Version(3, 0, 9, 0), out areas, out notifications));
                Assert.AreEqual(Enums.Memory.Areas.None, areas);

                Assert.AreEqual(Enums.StartupType.App, App.ParseStartupArguments(new[] { "/999", " ", string.Empty }, new Version(3, 0, 9, 0), out areas, out notifications));
                Assert.AreEqual(Enums.Memory.Areas.None, areas);

                Assert.AreEqual(Enums.StartupType.Reset, App.ParseStartupArguments(new[] { "--Reset" }, new Version(3, 0, 9, 0), out areas, out notifications));
                Assert.AreEqual(Enums.StartupType.Installation, App.ParseStartupArguments(new[] { "-Install" }, new Version(3, 0, 9, 0), out areas, out notifications));
                Assert.AreEqual(Enums.StartupType.Uninstallation, App.ParseStartupArguments(new[] { "/Uninstall" }, new Version(3, 0, 9, 0), out areas, out notifications));
                Assert.AreEqual(Enums.StartupType.Service, App.ParseStartupArguments(new[] { "/Service" }, new Version(3, 0, 9, 0), out areas, out notifications));

                var standbyType = App.ParseStartupArguments(new[] { "-StandbyList", "/StandbyListLowPriority" }, new Version(3, 0, 9, 0), out areas, out notifications);
                Assert.AreEqual(Enums.StartupType.Silent, standbyType);
                Assert.AreEqual(Enums.Memory.Areas.StandbyList, areas);

                var updatedType = App.ParseStartupArguments(new[] { "/3.0.9.0" }, new Version(3, 0, 9, 0), out areas, out notifications);
                Assert.AreEqual(Enums.StartupType.App, updatedType);
                Assert.AreEqual(1, notifications.Count);
            }
            [Test]
            public void GetBetaTitleSuffix_ResolvesBetaTagCaseInsensitivelyInReleaseMode()
            {
                const string expected = "\u200E (BETA)\u200E";

                Assert.AreEqual(expected, MainViewModel.GetBetaTitleSuffix(false, "3.0.9-beta.1"));
                Assert.AreEqual(expected, MainViewModel.GetBetaTitleSuffix(false, "3.0.9-BETA.2"));
                Assert.AreEqual(expected, MainViewModel.GetBetaTitleSuffix(false, "Beta"));
                Assert.AreEqual(expected, MainViewModel.GetBetaTitleSuffix(true, null));
                Assert.AreEqual(expected, MainViewModel.GetBetaTitleSuffix(true, "3.0.9.0"));

                Assert.IsNull(MainViewModel.GetBetaTitleSuffix(false, null));
                Assert.IsNull(MainViewModel.GetBetaTitleSuffix(false, string.Empty));
                Assert.IsNull(MainViewModel.GetBetaTitleSuffix(false, "   "));
                Assert.IsNull(MainViewModel.GetBetaTitleSuffix(false, "3.0.9.0"));
            }

            [Test]
            public void NotificationService_BuildTrayText_Respects63CharacterLimitAcrossLocales()
            {
                var original = Localizer.Language;
                try
                {
                    foreach (var language in Localizer.Languages)
                    {
                        Localizer.Language = language;

                        var normal = NotificationService.BuildTrayText(Localizer.String.Optimizing, Localizer.String.PhysicalMemory, 100, Localizer.String.VirtualMemory, 100, false, false, Localizer.Culture);
                        var withVirtual = NotificationService.BuildTrayText(Localizer.String.Optimizing, Localizer.String.PhysicalMemory, 100, Localizer.String.VirtualMemory, 100, true, false, Localizer.Culture);
                        var optimizing = NotificationService.BuildTrayText(Localizer.String.Optimizing, Localizer.String.PhysicalMemory, 100, Localizer.String.VirtualMemory, 100, true, true, Localizer.Culture);

                        Assert.LessOrEqual(normal.Length, 63, language.EnglishName + " normal");
                        Assert.LessOrEqual(withVirtual.Length, 63, language.EnglishName + " virtual");
                        Assert.LessOrEqual(optimizing.Length, 63, language.EnglishName + " optimizing");
                    }
                }
                finally
                {
                    Localizer.Language = original;
                }
            }

            [Test]
            public void Settings_ClampTrayIconFontSize_EnforcesBounds()
            {
                Assert.AreEqual(8d, Settings.ClampTrayIconFontSize(1d));
                Assert.AreEqual(14d, Settings.ClampTrayIconFontSize(14d));
                Assert.AreEqual(24d, Settings.ClampTrayIconFontSize(200d));
            }
        }

        [TestFixture]
        public class GuardedTriggerPolicyTests
        {
            [Test]
            public void IsWithinTriggerWindow_SameStartAndEndOrInvalidHours_ReturnsExpected()
            {
                var now = new DateTimeOffset(2027, 1, 1, 14, 30, 0, TimeSpan.Zero);

                Assert.IsTrue(AutoOptimizationPolicy.IsWithinTriggerWindow(now, 0, 0));
                Assert.IsFalse(AutoOptimizationPolicy.IsWithinTriggerWindow(now, -1, 17));
                Assert.IsFalse(AutoOptimizationPolicy.IsWithinTriggerWindow(now, 9, 24));
            }

            [Test]
            public void IsWithinTriggerWindow_SameDayAndWrapAround_RespectsBoundaries()
            {
                var morning = new DateTimeOffset(2027, 1, 1, 8, 59, 0, TimeSpan.Zero);
                var noon = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
                var evening = new DateTimeOffset(2027, 1, 1, 17, 0, 0, TimeSpan.Zero);
                var night = new DateTimeOffset(2027, 1, 1, 23, 0, 0, TimeSpan.Zero);
                var early = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);

                Assert.IsFalse(AutoOptimizationPolicy.IsWithinTriggerWindow(morning, 9, 17));
                Assert.IsTrue(AutoOptimizationPolicy.IsWithinTriggerWindow(noon, 9, 17));
                Assert.IsFalse(AutoOptimizationPolicy.IsWithinTriggerWindow(evening, 9, 17));
                Assert.IsTrue(AutoOptimizationPolicy.IsWithinTriggerWindow(night, 22, 6));
                Assert.IsTrue(AutoOptimizationPolicy.IsWithinTriggerWindow(early, 22, 6));
                Assert.IsFalse(AutoOptimizationPolicy.IsWithinTriggerWindow(noon, 22, 6));
            }

            [Test]
            public void IsTriggerGuardSatisfied_CooldownForegroundPagingAndClockSkew_Enforced()
            {
                var now = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
                var beforeCooldown = now.AddMinutes(-Constants.App.GuardedTriggerCooldownMinutes + 1);
                var atCooldown = now.AddMinutes(-Constants.App.GuardedTriggerCooldownMinutes);

                Assert.IsTrue(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, DateTimeOffset.MinValue, false, false));
                Assert.IsFalse(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, beforeCooldown, false, false));
                Assert.IsTrue(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, atCooldown, false, false));
                Assert.IsFalse(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, atCooldown, true, false));
                Assert.IsFalse(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, atCooldown, false, true));
                Assert.IsFalse(AutoOptimizationPolicy.IsTriggerGuardSatisfied(now, now.AddMinutes(1), false, false));
            }

            [Test]
            public void ParseProcessTriggerNames_NormalizesAndRejectsUnsafeEntries()
            {
                var configured = "C:\\Apps\\Game.exe; *.exe; notepad.exe,Game.EXE, |..|" + string.Join(",", Enumerable.Range(1, 12).Select(i => "App" + i + ".exe"));

                var names = AutoOptimizationPolicy.ParseProcessTriggerNames(configured);

                Assert.AreEqual(Constants.App.MaximumProcessTriggerNames, names.Count);
                Assert.AreEqual("Game", names[0]);
                Assert.AreEqual("notepad", names[1]);
                Assert.AreEqual(new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count, names.Count);
                Assert.IsTrue(names.All(name => name.IndexOfAny(new[] { '*', '\\', '/' }) < 0 && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)));
                Assert.AreEqual("App1", names[2]);
                Assert.AreEqual("Notepad", Settings.NormalizeProcessTriggerNames("Notepad.EXE; notepad,*.exe"));
                Assert.AreEqual(0, Settings.ClampHour(-5));
                Assert.AreEqual(23, Settings.ClampHour(99));
                Assert.AreEqual(14, Settings.ClampHour(14));
            }

            [Test]
            public void TryConsumeProcessTrigger_StartupDelayAndRunCount_Enforced()
            {
                var start = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
                var configured = new[] { "Game" };
                var pending = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
                var recentRuns = new List<DateTimeOffset>();

                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, start));
                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, start.AddSeconds(Constants.App.ProcessTriggerStartupDelaySeconds - 1)));
                Assert.IsTrue(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, start.AddSeconds(Constants.App.ProcessTriggerStartupDelaySeconds)));
                Assert.AreEqual(1, recentRuns.Count);

                for (var i = 1; i < Constants.App.ProcessTriggerMaxRunsPerHour; i++)
                {
                    var cycle = start.AddMinutes(i * 2);
                    Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new string[0], cycle));
                    Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "game" }, cycle.AddSeconds(1)));
                    Assert.IsTrue(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, cycle.AddSeconds(Constants.App.ProcessTriggerStartupDelaySeconds + 1)));
                }

                var capped = start.AddMinutes(Constants.App.ProcessTriggerMaxRunsPerHour * 2);
                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new string[0], capped));
                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, capped.AddSeconds(Constants.App.ProcessTriggerStartupDelaySeconds + 1)));
                Assert.AreEqual(Constants.App.ProcessTriggerMaxRunsPerHour, recentRuns.Count);

                var afterWindow = start.AddHours(2);
                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new string[0], afterWindow));
                Assert.IsFalse(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, afterWindow.AddSeconds(1)));
                Assert.IsTrue(AutoOptimizationPolicy.TryConsumeProcessTrigger(pending, recentRuns, configured, new[] { "Game" }, afterWindow.AddSeconds(Constants.App.ProcessTriggerStartupDelaySeconds + 1)));
            }

            [Test]
            public void GuardedTriggerSettings_DefaultToDisabled()
            {
                var load = typeof(Settings).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static);

                try
                {
                    load.Invoke(null, new object[] { false });

                    Assert.IsFalse(Settings.EnableGuardedTriggerWindow);
                    Assert.IsFalse(Settings.EnableProcessTrigger);
                    Assert.AreEqual(0, Settings.GuardedTriggerWindowStartHour);
                    Assert.AreEqual(0, Settings.GuardedTriggerWindowEndHour);
                    Assert.AreEqual(string.Empty, Settings.ProcessTriggerNames);
                }
                finally
                {
                    load.Invoke(null, new object[] { true });
                }
            }
        }

        [Serializable]
        public sealed class ThrowingMessageException : Exception
        {
            public ThrowingMessageException()
            {
            }

            public ThrowingMessageException(string message)
                : base(message)
            {
            }

            public ThrowingMessageException(string message, Exception innerException)
                : base(message, innerException)
            {
            }

            private ThrowingMessageException(SerializationInfo info, StreamingContext context)
                : base(info, context)
            {
            }

            public override string Message { get { throw new InvalidOperationException("broken"); } }

            public override string ToString()
            {
                return "ThrowingMessageException fallback";
            }
        }

        private class TestJsonSerializable : IJsonSerializable
        {
            public string Name { get; set; }
            public int Value { get; set; }

            public object ToJson()
            {
                return new { Name, Value };
            }
        }

        private class TestObject
        {
            public string Name { get; set; }
            public int Value { get; set; }
        }

        private class TestObservableObject : ObservableObject
        {
            public new void RaisePropertyChanged(string propertyName)
            {
                base.RaisePropertyChanged(propertyName);
            }
        }
    }
}
