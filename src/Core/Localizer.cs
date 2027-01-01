// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace WinMemoryCleaner
{
    public static class Localizer
    {
        public static event PropertyChangedEventHandler StaticPropertyChanged;

        private const long MaxExternalResourceBytes = 262144;
        private const int MaxValueLength = 4096;

        private static CultureInfo _culture;
        private static Language _language;

        static Localizer()
        {
            String = new Localization();

            try
            {
                Culture = new CultureInfo(ResolveCultureName(Settings.Language));
                Language = new Language(Culture);
            }
            catch
            {
                Culture = new CultureInfo(Constants.Win.Locale.Name.English);
                Language = new Language(Culture);
            }
        }

        public static CultureInfo Culture
        {
            get { return _culture; }
            private set
            {
                _culture = value;
                RaiseStaticPropertyChanged();
            }
        }

        public static Language Language
        {
            get { return _language; }
            set
            {
                if (_language != null && _language.Equals(value))
                {
                    return;
                }

                try
                {
                    if (value == null)
                    {
                        throw new ArgumentNullException("value");
                    }

                    Load(value);

                    Settings.Language = value.Name;
                    Settings.Save();
                }
                catch
                {
                    Settings.Language = Constants.Win.Locale.Name.English;
                    Settings.Save();

                    throw;
                }

                var hadLanguage = _language != null;

                _language = value;

                RaiseStaticPropertyChanged(string.Empty);

                if (hadLanguage)
                {
                    App.ReleaseMemory();
                }
            }
        }

        public static List<Language> Languages
        {
            get
            {
                try
                {
                    var resourceNames = Assembly.GetExecutingAssembly().GetManifestResourceNames()
                        .Where(file => file.StartsWith(Constants.App.LocalizationResourcePath, StringComparison.OrdinalIgnoreCase) && file.EndsWith(Constants.App.EmbeddedResourcePathExtension, StringComparison.OrdinalIgnoreCase))
                        .Select(file => file.Replace(Constants.App.LocalizationResourcePath, string.Empty).Replace(Constants.App.EmbeddedResourcePathExtension, string.Empty))
                        .OrderBy(file => file)
                        .ToList();

                    if (AllowExternalLocalization)
                    {
                        try
                        {
                            var localResources = Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, string.Format(Culture, "*{0}", Constants.App.EmbeddedResourcePathExtension), SearchOption.TopDirectoryOnly)
                                .Where(file => IsValidExternalLocalization(file))
                                .Select(Path.GetFileNameWithoutExtension)
                                .ToList();

                            if (localResources.Any())
                            {
                                resourceNames.AddRange(localResources);
                            }
                        }
                        catch
                        {
                        }
                    }

                    return CultureInfo.GetCultures(CultureTypes.AllCultures)
                        .Where(culture => resourceNames.Contains(culture.EnglishName, StringComparer.OrdinalIgnoreCase))
                        .OrderBy(culture => culture.EnglishName, StringComparer.InvariantCultureIgnoreCase)
                        .Select(culture => new Language(culture))
                        .ToList();
                }
                catch (Exception e)
                {
                    Logger.Error(e);

                    return new List<Language> { new Language(new CultureInfo(Constants.Win.Locale.Name.English)) };
                }
            }
        }

        public static Localization String { get; private set; }

        internal static bool AllowExternalLocalization
        {
            get { return string.Equals(Environment.GetEnvironmentVariable("WMC_ALLOW_EXTERNAL_LOCALIZATION"), "1", StringComparison.Ordinal); }
        }

        internal static string ResolveCultureName(string languageName)
        {
            if (string.IsNullOrWhiteSpace(languageName))
            {
                return Constants.Win.Locale.Name.English;
            }

            if (string.Equals(languageName, Constants.Win.Locale.Name.Serbian, StringComparison.OrdinalIgnoreCase))
            {
                return Constants.Win.Locale.Name.SerbianCyrillic;
            }

            return languageName;
        }

        internal static bool IsValidExternalLocalization(string path)
        {
            Localization localization;

            return TryReadValidatedExternalLocalization(path, out localization);
        }

        internal static bool TryReadValidatedExternalLocalization(string path, out Localization localization)
        {
            localization = null;

            try
            {
                var info = new FileInfo(path);

                if (!info.Exists || info.Length == 0 || info.Length > MaxExternalResourceBytes)
                {
                    return false;
                }

                var bytes = File.ReadAllBytes(path);

                if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                {
                    return false;
                }

                var text = new UTF8Encoding(false, true).GetString(bytes);

                if (!text.EndsWith("\r\n", StringComparison.Ordinal))
                {
                    return false;
                }

                var withoutCrlf = text.Replace("\r\n", string.Empty);

                if (withoutCrlf.IndexOf('\n') >= 0 || withoutCrlf.IndexOf('\r') >= 0)
                {
                    return false;
                }

                var lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);

                foreach (var line in lines)
                {
                    if (line.Length > 0 && char.IsWhiteSpace(line[line.Length - 1]))
                    {
                        return false;
                    }
                }

                if (text.IndexOfAny(new[] { '\u00C3', '\u00C2', '\u00C4', '\u00C5', '\u00D0', '\u00D1', '\u00D8', '\uFFFD' }) >= 0
                    || Regex.IsMatch(text, "(?i)<\\s*/?\\s*(?:script|iframe|img|a|style|object|embed|svg|div|span|br)\\b|javascript\\s*:|https?://|www\\."))
                {
                    return false;
                }

                var keys = Regex.Matches(text, "(?m)^  \"((?:[^\"\\\\]|\\\\.)+)\"\\s*:")
                    .Cast<Match>()
                    .Select(match => match.Groups[1].Value)
                    .ToList();

                var baseline = ReadEmbeddedLocalization(string.Format(Culture, "{0}{1}{2}", Constants.App.LocalizationResourcePath, new CultureInfo(Constants.Win.Locale.Name.English).EnglishName, Constants.App.EmbeddedResourcePathExtension));
                var baselineKeys = typeof(Localization).GetProperties().Select(property => property.Name).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();

                if (!keys.SequenceEqual(baselineKeys, StringComparer.OrdinalIgnoreCase))
                {
                    return false;
                }

                using (var stream = new MemoryStream(bytes, false))
                {
                    localization = (Localization)new DataContractJsonSerializer(typeof(Localization)).ReadObject(stream);
                }

                var baselineFormatTokens = GetFormatTokens(baseline);

                foreach (var property in typeof(Localization).GetProperties())
                {
                    var value = (string)property.GetValue(localization, null);

                    if (string.IsNullOrWhiteSpace(value) || value.Length > MaxValueLength)
                    {
                        return false;
                    }

                    if (!GetFormatTokens(value).SequenceEqual(baselineFormatTokens[property.Name], StringComparer.Ordinal))
                    {
                        return false;
                    }
                }

                return true;
            }
            catch
            {
                localization = null;
                return false;
            }
        }

        private static Localization ReadEmbeddedLocalization(string resource)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (stream == null)
                {
                    throw new FileNotFoundException("Language resource not found.");
                }

                return (Localization)new DataContractJsonSerializer(typeof(Localization)).ReadObject(stream);
            }
        }

        private static Dictionary<string, List<string>> GetFormatTokens(Localization localization)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (var property in typeof(Localization).GetProperties())
            {
                result[property.Name] = Regex.Matches((string)property.GetValue(localization, null) ?? string.Empty, @"\{[0-9]+(?:[^}]*)\}", RegexOptions.CultureInvariant)
                    .Cast<Match>()
                    .Select(match => match.Value)
                    .OrderBy(token => token, StringComparer.Ordinal)
                    .ToList();
            }

            return result;
        }

        private static List<string> GetFormatTokens(string text)
        {
            return Regex.Matches(text, @"\{[0-9]+(?:[^}]*)\}", RegexOptions.CultureInvariant)
                .Cast<Match>()
                .Select(match => match.Value)
                .OrderBy(token => token, StringComparer.Ordinal)
                .ToList();
        }

        private static void Load(Language language)
        {
            Localization localization;

            var localResource = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, string.Format(Culture, "{0}{1}", language.EnglishName, Constants.App.EmbeddedResourcePathExtension));
            var resource = string.Format(Culture, "{0}{1}{2}", Constants.App.LocalizationResourcePath, language.EnglishName, Constants.App.EmbeddedResourcePathExtension);

            try
            {
                if (AllowExternalLocalization && File.Exists(localResource))
                {
                    if (!TryReadValidatedExternalLocalization(localResource, out localization))
                    {
                        throw new InvalidDataException("External language file failed validation.");
                    }
                }
                else
                {
                    localization = ReadEmbeddedLocalization(resource);
                }
            }
            catch
            {
                throw new InvalidDataException(string.Format(Culture, "The {0} language file is missing or invalid.", language.EnglishName));
            }

            var nullOrEmptyStrings = localization
                .GetType()
                .GetProperties()
                .Where(pi => pi.PropertyType == typeof(string) && string.IsNullOrWhiteSpace((string)pi.GetValue(localization, null)))
                .Select(pi => pi.Name)
                .ToList();

            if (nullOrEmptyStrings.Any())
            {
                throw new InvalidDataException(string.Format(Culture, "The {0} language file is invalid. Missing Values: {1}", language.EnglishName, string.Join(", ", nullOrEmptyStrings)));
            }

            Culture = new CultureInfo(language.Name);
            String = localization;
        }

        private static void RaiseStaticPropertyChanged(string propertyName = null)
        {
            if (StaticPropertyChanged != null)
            {
                StaticPropertyChanged.Invoke(null, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
