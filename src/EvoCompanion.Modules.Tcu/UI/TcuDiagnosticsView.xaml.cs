using System.Windows.Controls;
using EvoCompanion.Modules.Tcu.Logic;
using ScottPlot;

namespace EvoCompanion.Modules.Tcu.UI;

public partial class TcuDiagnosticsView : UserControl
{
    private const int WindowSamples = 300; // 10 s at 30 Hz
    private readonly double[] _rData = new double[WindowSamples];
    private readonly double[] _uData = new double[WindowSamples];
    private readonly double[] _dData = new double[WindowSamples];

    public TcuDiagnosticsView()
    {
        InitializeComponent();

        var plot = ShiftPlot.Plot;
        plot.FigureBackground.Color = Color.FromHex("#12151C");
        plot.DataBackground.Color = Color.FromHex("#0B0D11");
        plot.Axes.Color(Color.FromHex("#8B94A6"));
        plot.Grid.MajorLineColor = Color.FromHex("#1E2330");
        plot.Axes.SetLimitsY(0, 1.05);

        var sigR = plot.Add.Signal(_rData);
        sigR.Color = Color.FromHex("#38BDF8");
        sigR.LineWidth = 2;
        sigR.LegendText = "RPM Ratio (r)";

        var sigU = plot.Add.Signal(_uData);
        sigU.Color = Color.FromHex("#E10600");
        sigU.LineWidth = 1.5f;
        sigU.LegendText = "Upshift U(L)";

        var sigD = plot.Add.Signal(_dData);
        sigD.Color = Color.FromHex("#F5A623");
        sigD.LineWidth = 1.5f;
        sigD.LegendText = "Downshift D(L)";

        plot.Legend.IsVisible = true;
        plot.Legend.BackgroundColor = Color.FromHex("#161A23");
        plot.Legend.FontColor = Color.FromHex("#ECEFF4");
        plot.Legend.OutlineColor = Color.FromHex("#242934");

        plot.Title("RPM Ratio (r) vs Upshift U(L) / Downshift D(L) — 10s Window");
    }

    public void Attach(TcuViewModel viewModel)
    {
        DataContext = viewModel;
        viewModel.DiagnosticsUpdated += OnDiagnosticsUpdated;
    }

    private void OnDiagnosticsUpdated(TcuDiagnostics diag)
    {
        Array.Copy(_rData, 1, _rData, 0, WindowSamples - 1);
        Array.Copy(_uData, 1, _uData, 0, WindowSamples - 1);
        Array.Copy(_dData, 1, _dData, 0, WindowSamples - 1);

        _rData[^1] = diag.RpmRatio;
        _uData[^1] = diag.UpThreshold;
        _dData[^1] = diag.DownThreshold;

        ShiftPlot.Refresh();
    }
}
