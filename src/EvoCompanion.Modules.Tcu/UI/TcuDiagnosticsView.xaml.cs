using System.Windows.Controls;
using EvoCompanion.Modules.Tcu.Logic;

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

        ShiftPlot.Plot.Axes.SetLimitsY(0, 1.05);
        ShiftPlot.Plot.Add.Signal(_rData);
        ShiftPlot.Plot.Add.Signal(_uData);
        ShiftPlot.Plot.Add.Signal(_dData);
        ShiftPlot.Plot.Title("RPM Ratio (r) vs U(L) / D(L) — 10s Window");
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
