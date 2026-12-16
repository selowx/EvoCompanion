using System.Text.Json.Serialization;

namespace EvoCompanion.Core.Input;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DirectInputButtonBinding), "DirectInputButton")]
[JsonDerivedType(typeof(DirectInputAxisBinding), "DirectInputAxis")]
[JsonDerivedType(typeof(KeyInputBinding), "Key")]
[JsonDerivedType(typeof(ComboInputBinding), "Combo")]
public abstract record InputBinding;
