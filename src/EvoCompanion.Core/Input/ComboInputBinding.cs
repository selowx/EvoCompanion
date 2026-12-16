namespace EvoCompanion.Core.Input;

public sealed record ComboInputBinding(IReadOnlyList<InputBinding> Parts) : InputBinding;
