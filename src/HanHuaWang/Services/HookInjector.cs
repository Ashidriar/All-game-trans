using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace HanHuaWang.Services;

public enum GameEngine
{
    Unknown,
    UnityMono,
    UnityIL2CPP,
    VisualNovel,
}

public class GameInfo
{
    public string ExePath { get; set; } = "";
    public string Dir { get; set; } = "";
    public string Name => Path.GetFileNameWithoutExtension(ExePath);
    public GameEngine Engine { get; set; }
    public string EngineLabel { get; set; } = "";
    public string VnName { get; set; } = "";
    public bool IsInjected { get; set; }
    public bool Is64Bit { get; set; } = true;
    public bool HasIl2CppSupport { get; set; }
}

public static class HookInjector
{
    private const string IniRelativePath = @"BepInEx\config\AutoTranslatorConfig.ini";
    private const string ManifestRelativePath = @"BepInEx\汉化王注入记录.json";

    public static GameInfo Inspect(string exePath)
    {
        var info = new GameInfo
        {
            ExePath = exePath,
            Dir = Path.GetDirectoryName(exePath) ?? "",
            Is64Bit = IsPe64(exePath),
        };
        var dir = info.Dir;
        if (!Directory.Exists(dir))
        {
            info.EngineLabel = "路径无效";
            return info;
        }

        bool unityPlayer = File.Exists(Path.Combine(dir, "UnityPlayer.dll"));
        bool gameAssembly = File.Exists(Path.Combine(dir, "GameAssembly.dll"));
        bool crashHandler = File.Exists(Path.Combine(dir, "UnityCrashHandler64.exe")) || File.Exists(Path.Combine(dir, "UnityCrashHandler32.exe"));
        bool dataDir = SafeAnyDir(dir, "*_Data");

        var arch = info.Is64Bit ? "64 位" : "32 位";
        if (unityPlayer || gameAssembly || crashHandler || dataDir)
        {
            if (gameAssembly)
            {
                info.Engine = GameEngine.UnityIL2CPP;
                info.EngineLabel = "Unity · IL2CPP · " + arch;
                info.HasIl2CppSupport = HasResource(info.Is64Bit ? "BepInEx6_IL2CPP.zip" : "BepInEx6_IL2CPP_x86.zip");
            }
            else
            {
                info.Engine = GameEngine.UnityMono;
                info.EngineLabel = "Unity · Mono · " + arch;
            }
        }
        else
        {
            var vn = DetectVn(dir);
            if (vn != null)
            {
                info.Engine = GameEngine.VisualNovel;
                info.VnName = vn;
                info.EngineLabel = "视觉小说 · " + vn;
            }
            else
            {
                info.Engine = GameEngine.Unknown;
                info.EngineLabel = "未知引擎";
            }
        }

        info.IsInjected = File.Exists(Path.Combine(dir, ManifestRelativePath))
                          || Directory.Exists(Path.Combine(dir, @"BepInEx\plugins\XUnity.AutoTranslator"));
        return info;
    }

    /// <summary>注入成功返回 null，失败返回错误信息。</summary>
    public static string? Inject(GameInfo info)
    {
        var dir = info.Dir;
        if (info.Engine != GameEngine.UnityMono && info.Engine != GameEngine.UnityIL2CPP)
            return "该游戏不是 Unity 引擎，无法使用 Hook 注入，请使用 OCR 实时翻译。";

        string bepZip, xuZip;
        if (info.Engine == GameEngine.UnityMono)
        {
            bepZip = info.Is64Bit ? "BepInEx5_Mono.zip" : "BepInEx5_Mono_x86.zip";
            xuZip = "XUnity_Mono.zip";
            if (!HasResource(bepZip))
                return info.Is64Bit ? "内置 64 位 BepInEx 组件缺失，无法注入。" : "内置 32 位 BepInEx 组件缺失，无法注入。";
        }
        else
        {
            bepZip = info.Is64Bit ? "BepInEx6_IL2CPP.zip" : "BepInEx6_IL2CPP_x86.zip";
            xuZip = "XUnity_IL2CPP.zip";
            if (!HasResource(bepZip))
                return info.Is64Bit
                    ? "该游戏是 IL2CPP 构建，需要 BepInEx 6 (IL2CPP) 组件，当前程序未内置。"
                    : "该游戏是 32 位 IL2CPP 构建，需要 BepInEx 6 (IL2CPP) x86 组件，当前程序未内置。";
        }

        if (!HasResource(xuZip))
            return "内置 Hook 组件缺失，无法注入。";

        try
        {
            var created = new List<string>();
            ExtractZip(bepZip, dir, created);
            ExtractZip(xuZip, dir, created);

            var iniPath = Path.Combine(dir, IniRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath)!);
            if (!File.Exists(iniPath)) created.Add(IniRelativePath);
            File.WriteAllText(iniPath, BuildIni(), new UTF8Encoding(false));

            var manifest = new Dictionary<string, object>
            {
                ["engine"] = info.Engine.ToString(),
                ["created"] = created,
                ["time"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            var manifestPath = Path.Combine(dir, ManifestRelativePath);
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }), new UTF8Encoding(false));

            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return "没有写入权限：请把游戏放在可写目录，或以管理员身份运行本程序。";
        }
        catch (Exception ex)
        {
            return "注入失败：" + ex.Message;
        }
    }

    public static string Restore(string dir)
    {
        var manifestPath = Path.Combine(dir, ManifestRelativePath);
        if (!File.Exists(manifestPath))
            return "未找到注入记录（可能不是本程序注入的），未做任何改动。";

        int removed = 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (doc.RootElement.TryGetProperty("created", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var rel = item.GetString();
                    if (string.IsNullOrWhiteSpace(rel)) continue;
                    try
                    {
                        var p = Path.Combine(dir, rel);
                        if (File.Exists(p))
                        {
                            File.Delete(p);
                            removed++;
                        }
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            return "读取注入记录失败：" + ex.Message;
        }

        try
        {
            File.Delete(manifestPath);
            removed++;
        }
        catch { }

        try
        {
            RemoveEmptyDirs(Path.Combine(dir, "BepInEx"));
        }
        catch { }

        return $"已还原注入，删除 {removed} 个文件。";
    }

    private static void ExtractZip(string resourceName, string targetDir, List<string> created)
    {
        using var s = FindResource(resourceName) ?? throw new InvalidOperationException("缺少内置资源 " + resourceName);
        using var zip = new ZipArchive(s, ZipArchiveMode.Read);
        var fullTarget = Path.GetFullPath(targetDir);
        if (!fullTarget.EndsWith(Path.DirectorySeparatorChar)) fullTarget += Path.DirectorySeparatorChar;

        foreach (var e in zip.Entries)
        {
            if (string.IsNullOrEmpty(e.Name)) continue;
            var rel = e.FullName.Replace('/', '\\').TrimStart('\\');
            var dest = Path.GetFullPath(Path.Combine(fullTarget, rel));
            if (!dest.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            if (!File.Exists(dest)) created.Add(rel);
            using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None);
            using var es = e.Open();
            es.CopyTo(fs);
        }
    }

    private static bool HasResource(string fileName)
    {
        using var s = FindResource(fileName);
        return s != null;
    }

    private static Stream? FindResource(string fileName)
    {
        try
        {
            var external = Path.Combine(AppContext.BaseDirectory, "assets", fileName);
            if (File.Exists(external))
                return new FileStream(external, FileMode.Open, FileAccess.Read, FileShare.Read);
            // 组件超过 25 MB 时分包存放（xxx.zip.001 / .002 …），这里顺序拼回
            var split = OpenSplitParts(external);
            if (split != null) return split;
        }
        catch { }

        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase));
        return name == null ? null : asm.GetManifestResourceStream(name);
    }

    private static Stream? OpenSplitParts(string basePath)
    {
        var parts = new List<string>();
        for (int i = 1; i <= 999; i++)
        {
            var part = basePath + "." + i.ToString("D3");
            if (!File.Exists(part)) break;
            parts.Add(part);
        }
        return parts.Count == 0 ? null : new SplitPartsStream(parts);
    }

    /// <summary>把多个分包当成一个只读、可 Seek 的流，ZipArchive 可直接读。</summary>
    private sealed class SplitPartsStream : Stream
    {
        private readonly FileStream[] _parts;
        private readonly long[] _offsets;
        private readonly long _length;
        private long _position;

        public SplitPartsStream(IReadOnlyList<string> paths)
        {
            _parts = new FileStream[paths.Count];
            _offsets = new long[paths.Count];
            for (int i = 0; i < paths.Count; i++)
            {
                _parts[i] = new FileStream(paths[i], FileMode.Open, FileAccess.Read, FileShare.Read);
                _offsets[i] = _length;
                _length += _parts[i].Length;
            }
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => _position = Math.Clamp(value, 0, _length);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => _length + offset,
            };
            return _position;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int total = 0;
            while (buffer.Length > 0 && _position < _length)
            {
                int idx = PartIndex(_position);
                var fs = _parts[idx];
                long local = _position - _offsets[idx];
                long want = Math.Min(Math.Min(buffer.Length, fs.Length - local), _length - _position);
                if (want <= 0) break;

                fs.Position = local;
                int read = fs.Read(buffer[..(int)want]);
                if (read <= 0) break;

                _position += read;
                total += read;
                buffer = buffer[read..];
            }
            return total;
        }

        private int PartIndex(long pos)
        {
            int i = _offsets.Length - 1;
            while (i > 0 && _offsets[i] > pos) i--;
            return i;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                foreach (var fs in _parts) fs.Dispose();
            base.Dispose(disposing);
        }
    }

    private static bool SafeAnyDir(string dir, string pattern)
    {
        try { return Directory.GetDirectories(dir, pattern).Length > 0; }
        catch { return false; }
    }

    /// <summary>读取 PE 头判断是 64 位还是 32 位可执行文件；无法判断时按 64 位处理。</summary>
    private static bool IsPe64(string exePath)
    {
        try
        {
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);
            if (fs.Length < 0x40) return true;
            fs.Seek(0x3C, SeekOrigin.Begin);
            int pe = br.ReadInt32();
            if (pe <= 0 || pe + 6 > fs.Length) return true;
            fs.Seek(pe, SeekOrigin.Begin);
            uint sig = br.ReadUInt32();
            if (sig != 0x00004550) return true; // "PE\0\0"
            ushort machine = br.ReadUInt16();
            return machine == 0x8664 || machine == 0xAA64;
        }
        catch
        {
            return true;
        }
    }

    private static string? DetectVn(string dir)
    {
        try
        {
            if (Directory.GetFiles(dir, "*.xp3").Length > 0) return "Kirikiri";
            if (Directory.GetFiles(dir, "*.rpa").Length > 0) return "Ren'Py";

            var gameDir = Path.Combine(dir, "game");
            if (Directory.Exists(gameDir) &&
                (Directory.GetFiles(gameDir, "*.rpa").Length > 0 ||
                 Directory.GetFiles(gameDir, "*.rpyc").Length > 0 ||
                 Directory.GetFiles(gameDir, "*.rpy").Length > 0))
                return "Ren'Py";

            var libDir = Path.Combine(dir, "lib");
            if (Directory.Exists(libDir) && Directory.GetFiles(libDir, "librenpython.dll", SearchOption.AllDirectories).Length > 0)
                return "Ren'Py";

            if (Directory.GetFiles(dir, "RGSS*.dll").Length > 0) return "RPG Maker";
            if (File.Exists(Path.Combine(dir, "nscript.dat")) || Directory.GetFiles(dir, "*.nsa").Length > 0 || Directory.GetFiles(dir, "*.ns2").Length > 0)
                return "ONScripter";
            var www = Path.Combine(dir, "www");
            if (Directory.Exists(www) && File.Exists(Path.Combine(www, "js", "plugins.js"))) return "RPG Maker MV/MZ";
        }
        catch { }
        return null;
    }

    private static void RemoveEmptyDirs(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var sub in Directory.GetDirectories(dir))
            RemoveEmptyDirs(sub);
        if (Directory.GetFileSystemEntries(dir).Length == 0)
            Directory.Delete(dir);
    }

    private static string BuildIni() => """
[Service]
Endpoint=CustomTranslate
FallbackEndpoint=

[General]
Language=zh-CN
FromLanguage=auto

[Files]
Directory=Translation\{Lang}\Text
OutputFile=Translation\{Lang}\Text\_AutoGeneratedTranslations.txt
SubstitutionFile=Translation\{Lang}\Text\_Substitutions.txt
PreprocessorsFile=Translation\{Lang}\Text\_Preprocessors.txt
PostprocessorsFile=Translation\{Lang}\Text\_Postprocessors.txt

[TextFrameworks]
EnableUGUI=True
EnableUIElements=True
EnableNGUI=True
EnableTextMeshPro=True
EnableTextMesh=True
EnableIMGUI=False

[Behaviour]
MaxCharactersPerTranslation=250
IgnoreWhitespaceInDialogue=True
IgnoreWhitespaceInNGUI=True
MinDialogueChars=20
ForceSplitTextAfterCharacters=0
CopyToClipboard=False
EnableUIResizing=True
EnableBatching=True
UseStaticTranslations=True
OverrideFont=Microsoft YaHei
OverrideFontTextMeshPro=
FallbackFontTextMeshPro=
ForceUIResizing=True
CacheRegexLookups=False
CacheWhitespaceDifferences=False
CacheRegexPatternResults=False
EnableSilentMode=False
HandleRichText=True
PersistRichTextMode=Final
MaxTextParserRecursion=1
HtmlEntityPreprocessing=True

[Texture]
EnableTextureTranslation=False
EnableTextureDumping=False
EnableTextureToggling=False
EnableTextureScanOnSceneLoad=False

[Http]
UserAgent=

[Custom]
Url=http://127.0.0.1:17365/translate
EnableShortDelay=True
DisableSpamChecks=True
""";
}
