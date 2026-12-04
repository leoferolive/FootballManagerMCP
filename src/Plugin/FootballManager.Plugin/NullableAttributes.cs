// Some BepInEx builds (6.0.0-be.785, for one) generate an interop UnityEngine.CoreModule.dll that makes the game's
// System.Runtime.CompilerServices.NullableAttribute public. The compiler then binds to that type instead of
// synthesizing its own, finds no usable constructor and fails with CS0656 on every nullable annotation. Declaring
// the attributes here, as the compiler would, takes precedence over the referenced ones on every BepInEx build.
#pragma warning disable CS0436 // Type conflicts with imported type: intended, the source one must win

namespace System.Runtime.CompilerServices;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Event | AttributeTargets.Field | AttributeTargets.GenericParameter
    | AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.ReturnValue, AllowMultiple = false, Inherited = false)]
internal sealed class NullableAttribute : Attribute
{
    public readonly byte[] NullableFlags;

    public NullableAttribute(byte flag)
    {
        NullableFlags = new[] { flag };
    }

    public NullableAttribute(byte[] flags)
    {
        NullableFlags = flags;
    }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Method
    | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
internal sealed class NullableContextAttribute : Attribute
{
    public readonly byte Flag;

    public NullableContextAttribute(byte flag)
    {
        Flag = flag;
    }
}
