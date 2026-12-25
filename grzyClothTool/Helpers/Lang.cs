using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Xml.Linq;

namespace grzyClothTool.Helpers
{
    /// <summary>
    /// Minimal XML-based i18n. Language files live in the "Languages" folder next to the exe
    /// (also searches ../Languages for running from build output) as simple XML files:
    ///   <Language Name="English" Culture="en-US">
    ///     <String Key="Settings" Value="Settings" />
    ///   </Language>
    /// Add a new language by dropping a new XML file into the folder - no code changes needed.
    /// </summary>
    public static class Lang
    {
        public class LanguageInfo
        {
            public string File { get; set; }
            public string Name { get; set; }
            public string Culture { get; set; }

            public override string ToString() => Name;
        }

        private static Dictionary<string, string> _strings = new();
        private static Dictionary<string, string> _english = new();
        private static LanguageInfo _current;

        public static event Action LanguageChanged;

        public static IReadOnlyList<LanguageInfo> Languages { get; private set; } = new List<LanguageInfo>();

        public static LanguageInfo Current => _current;

        public static string LanguagesFolder
        {
            get
            {
                var exeDir = AppDomain.CurrentDomain.BaseDirectory;
                var primary = Path.Combine(exeDir, "Languages");
                if (Directory.Exists(primary)) return primary;
                var alt = Path.GetFullPath(Path.Combine(exeDir, "..", "Languages"));
                return Directory.Exists(alt) ? alt : primary;
            }
        }

        public static void Load()
        {
            var folder = LanguagesFolder;
            var list = new List<LanguageInfo>();
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder, "*.xml").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var root = XDocument.Load(file).Root;
                        if (root?.Name.LocalName != "Language") continue;

                        list.Add(new LanguageInfo
                        {
                            File = file,
                            Name = root.Attribute("Name")?.Value ?? Path.GetFileNameWithoutExtension(file),
                            Culture = root.Attribute("Culture")?.Value ?? ""
                        });
                    }
                    catch
                    {
                        // skip invalid language files
                    }
                }
            }
            Languages = list;

            // restore saved language or fall back to English, otherwise first available
            var saved = Properties.Settings.Default.Language;
            _current = Languages.FirstOrDefault(l => l.Name == saved)
                       ?? Languages.FirstOrDefault(l => l.Name == "English")
                       ?? Languages.FirstOrDefault();

            ApplyCurrent();
        }

        public static void SetLanguage(LanguageInfo language)
        {
            _current = language ?? Languages.FirstOrDefault();
            if (_current != null)
            {
                Properties.Settings.Default.Language = _current.Name;
                Properties.Settings.Default.Save();
            }
            ApplyCurrent();
        }

        private static void ApplyCurrent()
        {
            _strings = ParseStrings(_current?.File);
            if (!string.Equals(_current?.Name, "English", StringComparison.OrdinalIgnoreCase))
            {
                var english = Languages.FirstOrDefault(l => string.Equals(l.Name, "English", StringComparison.OrdinalIgnoreCase));
                _english = ParseStrings(english?.File);
            }
            else
            {
                _english = _strings;
            }

            try
            {
                if (!string.IsNullOrEmpty(_current?.Culture))
                {
                    var culture = CultureInfo.GetCultureInfo(_current.Culture);
                    CultureInfo.CurrentUICulture = culture;
                }
            }
            catch
            {
                // unknown culture name - leave default
            }

            //bridge Pv_* keys into the CodeWalker 3D preview form
            CodeWalker.PvLang.Strings.Clear();
            foreach (var kv in _strings)
            {
                if (kv.Key.StartsWith("Pv_", StringComparison.OrdinalIgnoreCase))
                {
                    CodeWalker.PvLang.Strings[kv.Key] = kv.Value;
                }
            }

            LanguageChanged?.Invoke();
        }

        /// <summary>Translate a key. Falls back to English, then to the key itself.</summary>
        public static string T(string key, string fallback = null)
        {
            if (_strings.TryGetValue(key, out var value) && value.Length > 0) return value;
            if (_english.TryGetValue(key, out var englishValue) && englishValue.Length > 0) return englishValue;
            return fallback ?? key;
        }

        private static Dictionary<string, string> ParseStrings(string file)
        {
            var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (file != null && File.Exists(file))
            {
                try
                {
                    foreach (var s in XDocument.Load(file).Root.Elements("String"))
                    {
                        var key = s.Attribute("Key")?.Value;
                        if (!string.IsNullOrEmpty(key))
                        {
                            strings[key] = s.Attribute("Value")?.Value ?? "";
                        }
                    }
                }
                catch
                {
                    // broken file - keep whatever was parsed so far
                }
            }
            return strings;
        }
    }
}
