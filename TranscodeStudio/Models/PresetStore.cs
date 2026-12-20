using System.Text.Json;
using System.Text.Json.Serialization;

namespace TranscodeStudio.Models;

public sealed class SavedPreset
{
    public string Name { get; set; } = string.Empty;
    public EncodeProfile Settings { get; set; } = new();
}

/// <summary>用户预设的 JSON 持久化。位置：%LOCALAPPDATA%\TranscodeStudio\presets.json</summary>
public static class PresetStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TranscodeStudio",
        "presets.json");

    public static List<SavedPreset> Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new List<SavedPreset>();

            var json = File.ReadAllText(FilePath);
            var list = JsonSerializer.Deserialize<List<SavedPreset>>(json, Options);
            return list?.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name)).ToList()
                   ?? new List<SavedPreset>();
        }
        catch
        {
            // 文件损坏时不要让启动失败
            return new List<SavedPreset>();
        }
    }

    public static void Save(IEnumerable<SavedPreset> presets)
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(presets.ToList(), Options);

        // 先写临时文件再替换，避免写一半崩溃把旧预设毁掉
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, FilePath, overwrite: true);
    }
}
