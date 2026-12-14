using System.Windows.Controls;
using EvoCompanion.Modules.Ffb.Logic;
using ScottPlot;

namespace EvoCompanion.Modules.Ffb.UI;

public partial class FfbDiagnosticsView : UserControl
{
    private const int DisplayBins = 60;
    private readonly double[] _xs = new double[DisplayBins];
    private readonly double[] _ys = new double[DisplayBins];

    public FfbDiagnosticsView()
    {
        InitializeComponent();

        for (var i = 0; i < DisplayBins; i++)
        {
            _xs[i] = (i + 0.5) * (RobustHistogram.MaxValue / DisplayBins);
        }

        var plot = HistogramPlot.Plot;
        plot.FigureBackground.Color = Color.FromHex("#12151C");
        plot.DataBackground.Color = Color.FromHex("#0B0D11");
        plot.Axes.Color(Color.FromHex("#8B94A6"));
        plot.Grid.MajorLineColor = Color.FromHex("#1E2330");
        plot.Axes.SetLimitsX(0, RobustHistogram.MaxValue);

        var scatter = plot.Add.ScatterLine(_xs, _ys);
        scatter.Color = Color.FromHex("#38BDF8");
        scatter.LineWidth = 2;
        scatter.FillY = true;
        scatter.FillYColor = Color.FromHex("#38BDF8").WithAlpha(0.22);

        var clipLine = plot.Add.VerticalLine(0.95);
        clipLine.Color = Color.FromHex("#E10600");
        clipLine.LineWidth = 1.5f;

        plot.Title("Clean FFB Amplitude Distribution (0..1.2, Clip @ 0.95)");
        plot.XLabel("|finalFF|");
        plot.YLabel("Share");
    }

    public void Attach(FfbViewModel viewModel)
    {
        DataContext = viewModel;
        viewModel.DiagnosticsUpdated += OnDiagnosticsUpdated;
    }

    private void OnDiagnosticsUpdated(FfbDiagnostics diag)
    {
        if (diag.Histogram60.Length == DisplayBins)
        {
            for (var i = 0; i < DisplayBins; i++)
            {
                _ys[i] = diag.Histogram60[i];
            }

            HistogramPlot.Plot.Axes.AutoScaleY();
            HistogramPlot.Refresh();
        }
    }
}
