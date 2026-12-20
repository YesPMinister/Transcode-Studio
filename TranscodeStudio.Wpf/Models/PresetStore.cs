using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TranscodeStudio.Services;

namespace TranscodeStudio.Models
{
    public sealed class SavedPreset
    {
        public string Name { get; set; }

        public EncodeProfile Settings { get; set; }

        public SavedPreset()
        {
            Name = string.Empty;
            Settings = new EncodeProfile();
        }
    }

    /// <summary>用户预设的 JSON 持久化。位置：%LOCALAPPDATA%\TranscodeStudio\presets.json</summary>
    public static class PresetStore
    {
        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TranscodeStudio",
                    "presets.json");
            }
        }

        public static List<SavedPreset> Load()
        {
            var list = new List<SavedPreset>();

            try
            {
                if (!File.Exists(FilePath))
                    return list;

                var parsed = Json.Parse(File.ReadAllText(FilePath, Encoding.UTF8));
                var array = parsed as List<object>;

                if (array == null)
                    return list;

                foreach (var item in array)
                {
                    var map = item as Dictionary<string, object>;
                    if (map == null)
                        continue;

                    var preset = new SavedPreset();

                    object rawName;
                    if (map.TryGetValue("name", out rawName))
                        preset.Name = rawName as string ?? string.Empty;

                    object rawSettings;
                    if (map.TryGetValue("settings", out rawSettings))
                    {
                        var settings = rawSettings as Dictionary<string, object>;
                        if (settings != null)
                            Json.Populate(preset.Settings, settings);
                    }

                    if (!string.IsNullOrWhiteSpace(preset.Name))
                        list.Add(preset);
                }
            }
            catch
            {
                // 文件损坏时不要让启动失败
                return new List<SavedPreset>();
            }

            return list;
        }

        public static void Save(IEnumerable<SavedPreset> presets)
        {
            var dir = Path.GetDirectoryName(FilePath);
            Directory.CreateDirectory(dir);

            var json = Json.Serialize(new List<SavedPreset>(presets));

            // 先写临时文件再替换，避免写一半崩溃把旧预设毁掉
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));

            if (File.Exists(FilePath))
                File.Replace(tmp, FilePath, null);
            else
                File.Move(tmp, FilePath);
        }
    }
}
