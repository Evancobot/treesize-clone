using System.IO;
using System.Text.Json;

namespace TreeSizeClone.App.Settings;

/// <summary>
/// 设置服务：单例持有当前设置，负责从 %AppData%\TreeSizeClone\settings.json 加载与保存。
/// 文件损坏/缺失/IO 异常一律回退默认值，保证应用始终可启动。
/// </summary>
public sealed class AppSettingsService
{
    private static readonly Lazy<AppSettingsService> _instance = new(() => new AppSettingsService());
    public static AppSettingsService Instance => _instance.Value;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // 枚举存字符串，可读性更好，后续调整枚举顺序也不破坏旧配置。
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private AppSettings _current;

    private AppSettingsService()
    {
        FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TreeSizeClone",
            "settings.json");
        _current = Load();
    }

    /// <summary>设置文件绝对路径。</summary>
    public string FilePath { get; }

    /// <summary>当前生效的设置（只读引用；修改后请调用 <see cref="Save"/>）。</summary>
    public AppSettings Current => _current;

    /// <summary>设置保存后触发，供 ViewModel/窗口刷新单位与列。</summary>
    public event Action? Changed;

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return AppSettings.Default();

            using var stream = File.OpenRead(FilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(stream, JsonOptions);
            // 缺字段由对象初始化器补默认；整体为 null 时回退。
            return loaded ?? AppSettings.Default();
        }
        catch (JsonException)
        {
            // 配置损坏：回退默认，不弹窗阻断启动。
            return AppSettings.Default();
        }
        catch (IOException)
        {
            return AppSettings.Default();
        }
        catch (UnauthorizedAccessException)
        {
            return AppSettings.Default();
        }
    }

    public void Save(AppSettings settings)
    {
        _current = settings;
        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            using var stream = File.Create(FilePath);
            JsonSerializer.Serialize(stream, _current, JsonOptions);
        }
        catch (IOException)
        {
            // 持久化失败不应拖垮应用：内存中的新设置仍生效，仅静默放弃落盘。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上
        }
        Changed?.Invoke();
    }
}
