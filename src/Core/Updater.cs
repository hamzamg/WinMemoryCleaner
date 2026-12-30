// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinMemoryCleaner
{
    public static class Updater
    {
        private const long MinDownloadedFileSizeBytes = 10240;
        private const long MaxDownloadedFileSizeBytes = 52428800;
        private static readonly Guid WinTrustActionGenericVerifyV2 = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

        private static readonly object _syncLock = new object();
        private static readonly System.OperatingSystem _operatingSystem = Environment.OSVersion;
        private static WebClient _client;
        private static DateTimeOffset _lastCheck = DateTimeOffset.MinValue;

        /// <summary>Determines if the current Windows version supports updates via GitHub TLS/SNI. Returns false for legacy Windows versions (XP/2003) that cannot reach GitHub.</summary>
        /// <returns>True if updates are supported; otherwise, false.</returns>
        internal static bool IsAutoUpdateSupported
        {
            get
            {
                // Windows Vista/Server 2008+ required for TLS 1.2 support. Vista/2008 require KB4019276 or later patches
                if (_operatingSystem.Version.Major < 6)
                {
                    return false;
                }

                // Try to enable TLS 1.2 and verify it's supported
                try
                {
                    ServicePointManager.SecurityProtocol |= Constants.Win.Protocol.Tls12;

                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>Provides the process start information used to configure and launch the update process.</summary>
        internal static ProcessStartInfo Process;

        internal static bool CanCheckForUpdates(bool isSupported, bool autoUpdateEnabled, DateTimeOffset lastCheck, DateTimeOffset now)
        {
            return isSupported
                && autoUpdateEnabled
                && now.Subtract(lastCheck).TotalHours >= Constants.App.AutoUpdateInterval;
        }

        internal static bool TryParseAssemblyVersion(string assemblyInfo, out Version version)
        {
            version = null;

            if (string.IsNullOrWhiteSpace(assemblyInfo))
            {
                return false;
            }

            var match = Regex.Match(assemblyInfo, @"AssemblyVersion\(""(\d+\.\d+\.\d+(?:\.\d+)?)""\)");

            if (!match.Success)
            {
                return false;
            }

            return Version.TryParse(match.Groups[1].Value, out version);
        }

        internal static bool ShouldUpdate(Version currentVersion, Version newestVersion)
        {
            return currentVersion != null && newestVersion != null && newestVersion > currentVersion;
        }

        internal static string[] GetAllowedUpdateArguments(Version newestVersion, string[] args)
        {
            if (newestVersion == null)
            {
                throw new ArgumentNullException("newestVersion");
            }

            var allowlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                Constants.App.CommandLineArgument.Install,
                Constants.App.CommandLineArgument.Reset,
                Constants.App.CommandLineArgument.Service,
                Constants.App.CommandLineArgument.Uninstall,
                newestVersion.ToString()
            };

            foreach (var name in Enum.GetNames(typeof(Enums.Memory.Areas)))
            {
                if (!string.Equals(name, Enums.Memory.Areas.None.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    allowlist.Add(name);
                }
            }

            var allowed = new List<string> { "/" + newestVersion.ToString() };

            if (args != null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { newestVersion.ToString() };

                foreach (var rawArg in args)
                {
                    if (string.IsNullOrWhiteSpace(rawArg))
                    {
                        continue;
                    }

                    var candidate = rawArg.Trim().Trim('"').Replace("-", "/").Replace("/", string.Empty).Trim();

                    if (allowlist.Contains(candidate) && seen.Add(candidate))
                    {
                        allowed.Add("/" + candidate);
                    }
                }
            }

            return allowed.ToArray();
        }

        internal static string BuildUpdateArguments(Version newestVersion, string[] args)
        {
            return string.Join(" ", GetAllowedUpdateArguments(newestVersion, args));
        }

        internal static string GetUniqueUpdateTempPath(string exe, string tempDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(exe))
            {
                throw new ArgumentException("Executable name cannot be null or empty.", "exe");
            }

            var fileName = Path.GetFileName(exe);

            if (string.IsNullOrWhiteSpace(fileName))
            {
                throw new ArgumentException("Executable filename is invalid.", "exe");
            }

            var directory = string.IsNullOrWhiteSpace(tempDirectory) ? Path.GetTempPath() : tempDirectory;
            var name = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);

            for (var i = 0; i < 16; i++)
            {
                var candidate = Path.Combine(directory, name + "_" + Guid.NewGuid().ToString("N") + extension);

                if (!File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new IOException("Could not allocate a unique update temporary path.");
        }

        internal static void ValidateDownloadedAssembly(
            string filePath,
            Version expectedVersion,
            Func<string, Version> assemblyVersionReader = null,
            Func<string, bool> trustVerifier = null,
            Func<string, X509Certificate2> signerCertificateReader = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("Downloaded file does not exist.", filePath);
            }

            if (expectedVersion == null)
            {
                throw new ArgumentNullException("expectedVersion");
            }

            VerifyDownloadedAssemblySignature(filePath, trustVerifier, signerCertificateReader);

            // Verify file size is reasonable (> 10KB, < 50MB)
            var fileInfo = new FileInfo(filePath);

            if (fileInfo.Length < MinDownloadedFileSizeBytes || fileInfo.Length > MaxDownloadedFileSizeBytes)
            {
                throw new InvalidDataException("Downloaded file size is invalid.");
            }

            // Verify assembly version matches expected version
            var actualVersion = assemblyVersionReader != null
                ? assemblyVersionReader(filePath)
                : AssemblyName.GetAssemblyName(filePath).Version;

            if (actualVersion == null || !actualVersion.Equals(expectedVersion))
            {
                throw new InvalidDataException("Downloaded assembly version mismatch.");
            }
        }

        internal static void VerifyDownloadedAssemblySignature(
            string filePath,
            Func<string, bool> trustVerifier = null,
            Func<string, X509Certificate2> signerCertificateReader = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("Downloaded file does not exist.", filePath);
            }

            var isTrusted = trustVerifier != null
                ? trustVerifier(filePath)
                : VerifyWinTrustSignature(filePath);

            if (!isTrusted)
            {
                throw new InvalidDataException("Downloaded assembly does not have a valid trusted Authenticode signature.");
            }

            X509Certificate2 certificate;

            try
            {
                certificate = signerCertificateReader != null
                    ? signerCertificateReader(filePath)
                    : new X509Certificate2(filePath);
            }
            catch (CryptographicException ex)
            {
                throw new InvalidDataException("Downloaded assembly signer certificate could not be read.", ex);
            }

            try
            {
                if (certificate == null || !string.Equals(certificate.Subject, Constants.App.SignerSubject, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Downloaded assembly signature is not from the official SignPath Foundation signer.");
                }

                var hasCodeSigningEku = false;

                foreach (X509Extension extension in certificate.Extensions)
                {
                    var enhancedKeyUsage = extension as X509EnhancedKeyUsageExtension;

                    if (enhancedKeyUsage == null)
                    {
                        continue;
                    }

                    foreach (var eku in enhancedKeyUsage.EnhancedKeyUsages)
                    {
                        if (string.Equals(eku.Value, Constants.App.CodeSigningEku, StringComparison.Ordinal))
                        {
                            hasCodeSigningEku = true;
                            break;
                        }
                    }
                }

                if (!hasCodeSigningEku)
                {
                    throw new InvalidDataException("Downloaded assembly signer certificate lacks the Code Signing EKU.");
                }
            }
            finally
            {
                if (certificate != null)
                {
                    certificate.Reset();
                }
            }
        }

        private static bool VerifyWinTrustSignature(string filePath)
        {
            var actionId = WinTrustActionGenericVerifyV2;
            var fileInfo = new NativeMethods.WinTrustFileInfo
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(NativeMethods.WinTrustFileInfo)),
                pcwszFilePath = filePath
            };

            var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeMethods.WinTrustFileInfo)));
            var data = new NativeMethods.WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(NativeMethods.WinTrustData)),
                dwUIChoice = 2,
                fdwRevocationChecks = 1,
                dwUnionChoice = 1,
                dwStateAction = 1
            };

            try
            {
                Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
                data.pFile = fileInfoPtr;

                return NativeMethods.WinVerifyTrust(IntPtr.Zero, ref actionId, ref data) == 0;
            }
            finally
            {
                data.dwStateAction = 2;
                var closeResult = NativeMethods.WinVerifyTrust(IntPtr.Zero, ref actionId, ref data);

                if (closeResult != 0)
                {
                    Logger.Debug("WinVerifyTrust cleanup returned " + closeResult.ToString(CultureInfo.InvariantCulture));
                }

                Marshal.FreeHGlobal(fileInfoPtr);
            }
        }

        internal static bool ProcessFileDownload(
            object userState,
            Exception error,
            bool cancelled,
            Action shutdownAction = null,
            Func<string, Version> assemblyVersionReader = null,
            Func<string, bool> trustVerifier = null,
            Func<string, X509Certificate2> signerCertificateReader = null,
            Func<string, string, bool> replaceFile = null)
        {
            string temp = null;

            try
            {
                var updateInfo = userState as Tuple<string, string, string, Version, string[]>;

                if (updateInfo != null)
                {
                    temp = updateInfo.Item1;
                }

                if (error != null)
                {
                    throw new InvalidOperationException("File download failed.", error);
                }

                if (cancelled)
                {
                    if (temp != null)
                    {
                        Helper.DeleteFile(temp);
                    }

                    Reset();
                    return false;
                }

                if (updateInfo == null)
                {
                    throw new InvalidOperationException("Update metadata is missing.");
                }

                var path = updateInfo.Item2;
                var newestVersion = updateInfo.Item4;
                var args = updateInfo.Item5;

                ValidateDownloadedAssembly(temp, newestVersion, assemblyVersionReader, trustVerifier, signerCertificateReader);

                return PrepareUpdateTransition(temp, path, newestVersion, args, shutdownAction, replaceFile);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);

                if (temp != null)
                {
                    Helper.DeleteFile(temp);
                }

                Reset();
                return false;
            }
        }

        internal static bool PrepareUpdateTransition(
            string tempPath,
            string targetPath,
            Version newestVersion,
            string[] args,
            Action shutdownAction = null,
            Func<string, string, bool> replaceFile = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(tempPath) || !File.Exists(tempPath))
                {
                    throw new FileNotFoundException("Downloaded update file does not exist.", tempPath);
                }

                if (string.IsNullOrWhiteSpace(targetPath) || !Path.IsPathRooted(targetPath))
                {
                    throw new ArgumentException("Target executable path must be rooted.", "targetPath");
                }

                if (newestVersion == null)
                {
                    throw new ArgumentNullException("newestVersion");
                }

                var replaced = replaceFile != null
                    ? replaceFile(tempPath, targetPath)
                    : ReplaceExecutable(tempPath, targetPath);

                if (!replaced)
                {
                    throw new IOException("Could not replace the target executable after bounded retries.");
                }

                Process = new ProcessStartInfo
                {
                    Arguments = BuildUpdateArguments(newestVersion, args),
                    CreateNoWindow = false,
                    FileName = targetPath,
                    RedirectStandardError = false,
                    RedirectStandardInput = false,
                    RedirectStandardOutput = false,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Normal
                };

                if (shutdownAction != null)
                {
                    shutdownAction();
                }
                else
                {
                    App.Shutdown();
                }

                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);

                if (!string.IsNullOrWhiteSpace(tempPath))
                {
                    Helper.DeleteFile(tempPath);
                }

                Reset();
                return false;
            }
        }

        internal static bool ReplaceExecutable(string tempPath, string targetPath)
        {
            var backupPath = targetPath + ".old." + Guid.NewGuid().ToString("N");

            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(backupPath))
                    {
                        Helper.DeleteFile(backupPath);
                    }

                    File.Move(targetPath, backupPath);

                    try
                    {
                        File.Copy(tempPath, targetPath, false);
                        Helper.DeleteFile(backupPath);
                        Helper.DeleteFile(tempPath);
                        return true;
                    }
                    catch
                    {
                        if (File.Exists(backupPath) && !File.Exists(targetPath))
                        {
                            File.Move(backupPath, targetPath);
                        }

                        throw;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug("Updating executable attempt " + (attempt + 1).ToString(CultureInfo.InvariantCulture) + " failed: " + ex.GetMessage());
                    Thread.Sleep(400);
                }
            }

            Helper.DeleteFile(backupPath);
            return false;
        }

        internal static bool ProcessVersionCheck(string assemblyInfo, Exception error, bool cancelled, Version currentVersion, string currentAppPath, string[] args, Action<Uri, string, object> startDownload)
        {
            try
            {
                if (error != null)
                {
                    throw new InvalidOperationException("Version check failed.", error);
                }

                if (cancelled)
                {
                    Reset();
                    return false;
                }

                Version newestVersion;
                if (!TryParseAssemblyVersion(assemblyInfo, out newestVersion))
                {
                    Reset();
                    return false;
                }

                if (!ShouldUpdate(currentVersion, newestVersion))
                {
                    Reset();
                    return false;
                }

                if (string.IsNullOrWhiteSpace(currentAppPath))
                {
                    throw new InvalidOperationException("Current executable path is missing.");
                }

                var exe = Path.GetFileName(currentAppPath);

                if (string.IsNullOrWhiteSpace(exe))
                {
                    throw new InvalidOperationException("Current executable filename is invalid.");
                }

                var temp = GetUniqueUpdateTempPath(exe);
                var updateInfo = Tuple.Create(temp, currentAppPath, exe, newestVersion, args);

                if (startDownload == null)
                {
                    throw new InvalidOperationException("Download handler is missing.");
                }

                startDownload(Constants.App.Repository.LatestExeUri, temp, updateInfo);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);

                Reset();
                return false;
            }
        }

        private static void OnFileDownloadCompleted(object sender, AsyncCompletedEventArgs e)
        {
            ProcessFileDownload(e.UserState, e.Error, e.Cancelled);
        }

        private static void OnVersionCheckCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            ProcessVersionCheck(
                e.Error == null && !e.Cancelled ? e.Result : null,
                e.Error,
                e.Cancelled,
                App.Version,
                App.Path,
                e.UserState as string[],
                (uri, tempPath, state) =>
                {
                    lock (_syncLock)
                    {
                        if (_client == null)
                        {
                            throw new InvalidOperationException("Update client is not initialized.");
                        }

                        _client.DownloadFileAsync(uri, tempPath, state);
                    }
                });
        }

        internal static void ResetState()
        {
            lock (_syncLock)
            {
                _lastCheck = DateTimeOffset.MinValue;
            }

            Reset();
        }

        private static void Reset()
        {
            lock (_syncLock)
            {
                try
                {
                    if (_client != null)
                    {
                        _client.Dispose();
                    }
                }
                finally
                {
                    _client = null;
                }

                Process = null;
            }
        }

        public static void Update(params string[] args)
        {
            try
            {
                lock (_syncLock)
                {
                    var now = DateTimeOffset.Now;

                    if (!CanCheckForUpdates(IsAutoUpdateSupported, Settings.AutoUpdate, _lastCheck, now))
                    {
                        return;
                    }

                    _lastCheck = now;

                    Reset();

                    _client = new WebClient();
                    _client.DownloadFileCompleted += new AsyncCompletedEventHandler(OnFileDownloadCompleted);
                    _client.DownloadStringCompleted += new DownloadStringCompletedEventHandler(OnVersionCheckCompleted);

                    ServicePointManager.DefaultConnectionLimit = 10;
                    ServicePointManager.Expect100Continue = true;
                    ServicePointManager.SecurityProtocol |= Constants.Win.Protocol.Tls12;

                    _client.DownloadStringAsync(Constants.App.Repository.AssemblyInfoUri, args);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);

                Reset();
            }
        }
    }
}
