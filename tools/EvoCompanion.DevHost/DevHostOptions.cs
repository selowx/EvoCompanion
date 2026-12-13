namespace EvoCompanion.DevHost;

public sealed class DevHostOptions
{
    public string Source { get; set; } = "mock";
    public string Scenario { get; set; } = "lap";
    public string? FilePath { get; set; }
    public List<string> Modules { get; } = [];
    public double Seconds { get; set; } = 30.0;
    public bool Fast { get; set; }
    public string? RecordPath { get; set; }
    public int TickHz { get; set; } = 120;

    public static DevHostOptions Parse(string[] args)
    {
        var opts = new DevHostOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--source" when i + 1 < args.Length:
                    opts.Source = args[++i];
                    break;
                case "--scenario" when i + 1 < args.Length:
                    opts.Scenario = args[++i];
                    break;
                case "--file" when i + 1 < args.Length:
                    opts.FilePath = args[++i];
                    break;
                case "--modules" when i + 1 < args.Length:
                    var parts = args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    opts.Modules.AddRange(parts);
                    break;
                case "--seconds" when i + 1 < args.Length && double.TryParse(args[++i], out var s):
                    opts.Seconds = s;
                    break;
                case "--fast":
                    opts.Fast = true;
                    break;
                case "--record" when i + 1 < args.Length:
                    opts.RecordPath = args[++i];
                    break;
                case "--hz" when i + 1 < args.Length && int.TryParse(args[++i], out var hz):
                    opts.TickHz = Math.Clamp(hz, 30, 240);
                    break;
            }
        }

        if (opts.Modules.Count == 0)
        {
            opts.Modules.Add("echo");
        }

        return opts;
    }
}
