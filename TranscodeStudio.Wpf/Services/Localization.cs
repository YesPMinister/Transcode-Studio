using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace TranscodeStudio.Services
{
    /// <summary>
    /// 界面文案全外置：i18n\zh-CN.json / en-US.json，扁平 key → 文本。
    /// 只认简体中文和英语，其它语言设置一律回落到中文。
    /// </summary>
    public static class Localization
    {
        public const string FallbackLanguage = "zh-CN";

        public static readonly string[] AvailableLanguages = { "zh-CN", "en-US" };

        /// <summary>语言变了要重新刷一遍界面。</summary>
        public static event EventHandler LanguageChanged;

        private static readonly Dictionary<string, string> Table =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> FallbackTable =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string Language { get; private set; } = FallbackLanguage;

        public static string SettingsDir
        {
            get
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranscodeStudio");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        public static void Initialize()
        {
            LoadInto(FallbackTable, FallbackLanguage);

            var wanted = ReadLanguage();
            Language = Normalize(wanted);
            LoadInto(Table, Language);
        }

        public static string Normalize(string language)
        {
            if (string.IsNullOrWhiteSpace(language))
                return FallbackLanguage;

            foreach (var item in AvailableLanguages)
            {
                if (string.Equals(item, language, StringComparison.OrdinalIgnoreCase))
                    return item;
            }

            return FallbackLanguage;
        }

        public static void SetLanguage(string language)
        {
            var normalized = Normalize(language);

            if (string.Equals(normalized, Language, StringComparison.Ordinal))
            {
                var handler0 = LanguageChanged;
                if (handler0 != null)
                    handler0(null, EventArgs.Empty);
                return;
            }

            Language = normalized;
            Table.Clear();
            LoadInto(Table, normalized);
            WriteLanguage(normalized);

            var handler = LanguageChanged;
            if (handler != null)
                handler(null, EventArgs.Empty);
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            string value;
            if (Table.TryGetValue(key, out value))
                return value;

            if (FallbackTable.TryGetValue(key, out value))
                return value;

            return key;
        }

        public static string F(string key, params object[] args)
        {
            var template = T(key);

            try
            {
                return string.Format(CultureInfo.CurrentCulture, template, args);
            }
            catch
            {
                return template;
            }
        }

        public static bool Has(string key)
        {
            return Table.ContainsKey(key) || FallbackTable.ContainsKey(key);
        }

        // ---------------- 文件读写 ----------------

        private static void LoadInto(Dictionary<string, string> target, string language)
        {
            target.Clear();

            foreach (var pair in ReadLanguageFile(language))
                target[pair.Key] = pair.Value;
        }

        private static IEnumerable<KeyValuePair<string, string>> ReadLanguageFile(string language)
        {
            var text = ReadTextFile(language) ?? ReadEmbedded(language);

            if (string.IsNullOrWhiteSpace(text))
                yield break;

            Dictionary<string, object> map;

            try
            {
                map = Json.ParseObject(text);
            }
            catch
            {
                yield break;
            }

            foreach (var pair in map)
            {
                var value = pair.Value as string;
                if (value != null)
                    yield return new KeyValuePair<string, string>(pair.Key, value);
            }
        }

        private static string ReadTextFile(string language)
        {
            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "i18n", language + ".json");
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            }
            catch
            {
                return null;
            }
        }

        private static string ReadEmbedded(string language)
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var suffix = ".i18n." + language + ".json";

                foreach (var name in assembly.GetManifestResourceNames())
                {
                    if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    using (var stream = assembly.GetManifestResourceStream(name))
                    {
                        if (stream == null)
                            continue;

                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                            return reader.ReadToEnd();
                    }
                }
            }
            catch
            {
                // 资源没了就靠 key 名顶上
            }

            return null;
        }

        public static string ReadLanguage()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                    return FallbackLanguage;

                var map = Json.ParseObject(File.ReadAllText(SettingsPath, Encoding.UTF8));
                object raw;

                if (map.TryGetValue("language", out raw))
                    return raw as string ?? FallbackLanguage;
            }
            catch
            {
                // 配置坏了就当中文
            }

            return FallbackLanguage;
        }

        public static void WriteLanguage(string language)
        {
            try
            {
                var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                {
                    { "language", Normalize(language) }
                };

                File.WriteAllText(SettingsPath, Json.Serialize(map), new UTF8Encoding(false));
            }
            catch
            {
                // 写不进去不影响本次使用
            }
        }
    }
}
