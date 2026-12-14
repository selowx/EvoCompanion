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
    public string ModuleTag => ModuleGroup.ToUpperInvariant();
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

    [ObservableProperty]
    private bool _isEditingVJoy;

    [ObservableProperty]
    private string _vJoyKind = "VJoyButton";

    [ObservableProperty]
    private string _vJoyArg = "1:1";

    public string[] AvailableOutputKinds { get; } = ["Unbound", "Key", "VJoyButton", "VJoyAxis"];
    public string[] VJoyKinds { get; } = ["VJoyButton", "VJoyAxis"];

    public bool IsBound => !IsLearning && !string.Equals(OutputKind, "Unbound", StringComparison.OrdinalIgnoreCase);

    public string DisplayAssignment
    {
        get
        {
            if (IsLearning)
            {
                return "Press any key (10s)...";
            }

            return OutputKind switch
            {
                "Key" when !string.IsNullOrWhiteSpace(OutputArg) => $"Key {OutputArg}",
                "VJoyButton" when !string.IsNullOrWhiteSpace(OutputArg) => $"vJoy Btn {OutputArg}",
                "VJoyAxis" when !string.IsNullOrWhiteSpace(OutputArg) => $"vJoy Axis {OutputArg}",
                _ => "Unbound"
            };
        }
    }

    partial void OnOutputKindChanged(string value)
    {
        OnPropertyChanged(nameof(IsBound));
        OnPropertyChanged(nameof(DisplayAssignment));
    }

    partial void OnOutputArgChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayAssignment));
    }

    partial void OnIsLearningChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBound));
        OnPropertyChanged(nameof(DisplayAssignment));
    }

    [RelayCommand]
    private void LearnKey()
    {
        IsEditingVJoy = false;
        _learnKeyAction(this);
    }

    [RelayCommand]
    private void ToggleVJoyEditor()
    {
        if (!IsEditingVJoy)
        {
            if (OutputKind is "VJoyButton" or "VJoyAxis")
            {
                VJoyKind = OutputKind;
                VJoyArg = string.IsNullOrWhiteSpace(OutputArg) ? "1:1" : OutputArg;
            }
            else
            {
                VJoyKind = Kind == ActionKind.Axis ? "VJoyAxis" : "VJoyButton";
                VJoyArg = "1:1";
            }
        }

        IsEditingVJoy = !IsEditingVJoy;
    }

    [RelayCommand]
    private void ApplyVJoy()
    {
        OutputKind = VJoyKind;
        OutputArg = VJoyArg;
        _applyAction(this);
    }

    [RelayCommand]
    private void Apply() => _applyAction(this);

    [RelayCommand]
    private void Clear()
    {
        IsEditingVJoy = false;
        _clearAction(this);
    }
}
