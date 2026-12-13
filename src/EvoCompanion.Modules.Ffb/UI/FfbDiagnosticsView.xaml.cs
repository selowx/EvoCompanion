using System.Windows.Controls;
using EvoCompanion.Modules.Ffb.Logic;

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

        HistogramPlot.Plot.Axes.SetLimitsX(0, RobustHistogram.MaxValue);
        var scatter = HistogramPlot.Plot.Add.ScatterLine(_xs, _ys);
        scatter.FillY = true;
        HistogramPlot.Plot.Add.VerticalLine(0.95);
        HistogramPlot.Plot.Title("Clean FFB Amplitude Distribution (0..1.2, Clip @ 0.95)");
        HistogramPlot.Plot.XLabel("|finalFF|");
        HistogramPlot.Plot.YLabel("Share");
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
