using System.Text.Json.Serialization;

namespace EvoCompanion.Core.Actions;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(KeyOutput), "Key")]
[JsonDerivedType(typeof(VJoyButtonOutput), "VJoyButton")]
[JsonDerivedType(typeof(VJoyAxisOutput), "VJoyAxis")]
[JsonDerivedType(typeof(PassthroughOutput), "Passthrough")]
public abstract record OutputBinding;
