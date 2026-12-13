namespace EvoCompanion.Core.Config;

public sealed record OverlayWidgetLayout
{
    public bool Enabled { get; init; }
    public double Left { get; init; } = 40;
    public double Top { get; init; } = 40;
    public double Width { get; init; } = 220;
    public double Height { get; init; } = 80;
    public double Opacity { get; init; } = 0.9;
    public double Scale { get; init; } = 1.0;
}
