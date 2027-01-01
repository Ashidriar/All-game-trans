using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using HanHuaWang.Models;

namespace HanHuaWang.Services;

public class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private string _path = "";

    public string FilePath => _path;

    public AppConfig Load()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "config.json"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HanHuaWang", "config.json"),
        };

        foreach (var p in candidates)
        {
            try
            {
                if (!File.Exists(p)) continue;
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(p, Encoding.UTF8));
                if (cfg != null)
                {
                    _path = p;
                    return cfg;
                }
            }
            catch
            {
                // ignore broken config, try next
            }
        }

        _path = candidates[0];
        return new AppConfig();
    }

    public void Save(AppConfig config)
    {
        foreach (var p in new[]
                 {
                     string.IsNullOrEmpty(_path) ? Path.Combine(AppContext.BaseDirectory, "config.json") : _path,
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HanHuaWang", "config.json"),
                 })
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, JsonSerializer.Serialize(config, JsonOpts), new UTF8Encoding(false));
                return;
            }
            catch
            {
                // try next
            }
        }
    }
}
