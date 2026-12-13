using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Actions;

namespace EvoCompanion.App.Shell;

public sealed partial class ActionBindingRowViewModel : ObservableObject
{
    private readonly Action<ActionBindingRowViewModel> _learnKeyAction;
    private readonly Action<ActionBindingRowViewModel> _applyAction;
    private readonly Action<ActionBindingRowViewModel> _clearAction;

    public ActionBindingRowViewModel(
        string moduleGroup,
        LogicalActionDef definition,
        string outputKind,
        string outputArg,
        Action<ActionBindingRowViewModel> learnKeyAction,
        Action<ActionBindingRowViewModel> applyAction,
        Action<ActionBindingRowViewModel> clearAction)
    {
        ModuleGroup = moduleGroup;
        Definition = definition;
        _outputKind = outputKind;
        _outputArg = outputArg;
        _learnKeyAction = learnKeyAction;
        _applyAction = applyAction;
        _clearAction = clearAction;
    }

    public string ModuleGroup { get; }
    public LogicalActionDef Definition { get; }
    public string ActionId => Definition.Id;
    public string DisplayName => Definition.DisplayName;
    public ActionKind Kind => Definition.Kind;

    [ObservableProperty]
    private string _outputKind;

    [ObservableProperty]
    private string _outputArg;

    [ObservableProperty]
    private bool _isLearning;

    public string[] AvailableOutputKinds { get; } = ["Unbound", "Key", "VJoyButton", "VJoyAxis"];

    [RelayCommand]
    private void LearnKey() => _learnKeyAction(this);

    [RelayCommand]
    private void Apply() => _applyAction(this);

    [RelayCommand]
    private void Clear() => _clearAction(this);
}
