using System.Text.Json;

namespace NBA2K23ShotTrainer;

public sealed class AutoDetectConfig
{
    public int BaseReg { get; set; } = 0;         // 0 = RAX ([rdi+0x990]), 1 = RDI (player)
    public int Offset { get; set; } = 0;
    public uint LayupId { get; set; } = 0;
    public uint MidId { get; set; } = 1;
    public uint ThreeId { get; set; } = 2;
    public float LayupMaxDist { get; set; } = 8.0f;
    public float ThreeMinDist { get; set; } = 22.0f;
}

public sealed class TrainerConfig
{
    public int LayupPercent { get; set; } = 85;
    public int MidRangePercent { get; set; } = 70;
    public int ThreePointPercent { get; set; } = 55;
    public bool LayupEnabled { get; set; } = true;
    public bool MidRangeEnabled { get; set; } = true;
    public bool ThreePointEnabled { get; set; } = true;
    public bool StrictMode { get; set; } = false;
    public bool BeepOnHotkey { get; set; } = true;
    public bool AutoAttach { get; set; } = true;
    public DetectMode DetectMode { get; set; } = DetectMode.AutoBuiltIn;
    public ShotCategory ManualCategory { get; set; } = ShotCategory.ThreePoint;
    public AutoDetectConfig AutoDetect { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public static string DefaultPath =>
        Path.Combine(AppContext.BaseDirectory, "trainer_config.json");

    public static TrainerConfig Load()
    {
        try
        {
            if (File.Exists(DefaultPath))
            {
                string json = File.ReadAllText(DefaultPath);
                var cfg = JsonSerializer.Deserialize<TrainerConfig>(json, JsonOpts);
                if (cfg != null)
                {
                    cfg.LayupPercent = Math.Clamp(cfg.LayupPercent, 0, 100);
                    cfg.MidRangePercent = Math.Clamp(cfg.MidRangePercent, 0, 100);
                    cfg.ThreePointPercent = Math.Clamp(cfg.ThreePointPercent, 0, 100);
                    cfg.AutoDetect ??= new AutoDetectConfig();
                    // Upgrade older configs saved in Manual mode to AutoBuiltIn when no custom offset was configured
                    if (cfg.DetectMode == DetectMode.Manual && !json.Contains("LayupEnabled", StringComparison.Ordinal))
                    {
                        cfg.DetectMode = DetectMode.AutoBuiltIn;
                        cfg.LayupEnabled = true;
                        cfg.MidRangeEnabled = true;
                        cfg.ThreePointEnabled = true;
                    }
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall back to defaults if config file is corrupted.
        }

        return new TrainerConfig();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(DefaultPath, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch
        {
            // Non-fatal if folder is read-only.
        }
    }
}
