using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Input;

namespace EvoCompanion.App.Shell;

public sealed partial class BindingRowViewModel : ObservableObject
{
    private readonly Action<BindingRowViewModel> _learnAction;
    private readonly Action<BindingRowViewModel> _clearAction;

    public BindingRowViewModel(
        string moduleGroup,
        LogicalInputDef definition,
        string summary,
        Action<BindingRowViewModel> learnAction,
        Action<BindingRowViewModel> clearAction)
    {
        ModuleGroup = moduleGroup;
        Definition = definition;
        _bindingSummary = summary;
        _learnAction = learnAction;
        _clearAction = clearAction;
    }

    public string ModuleGroup { get; }
    public string ModuleTag => ModuleGroup.ToUpperInvariant();
    public LogicalInputDef Definition { get; }
    public string InputId => Definition.Id;
    public string DisplayName => Definition.DisplayName;
    public InputKind Kind => Definition.Kind;

    [ObservableProperty]
    private string _bindingSummary;

    [ObservableProperty]
    private bool _isLearning;

    public bool IsBound => !IsLearning &&
        !string.IsNullOrWhiteSpace(BindingSummary) &&
        !string.Equals(BindingSummary, "Unbound", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(BindingSummary, "(Unbound)", StringComparison.OrdinalIgnoreCase);

    partial void OnBindingSummaryChanged(string value) => OnPropertyChanged(nameof(IsBound));
    partial void OnIsLearningChanged(bool value) => OnPropertyChanged(nameof(IsBound));

    [RelayCommand]
    private void Learn() => _learnAction(this);

    [RelayCommand]
    private void Clear() => _clearAction(this);
}
