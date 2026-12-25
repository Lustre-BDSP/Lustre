// Lustre's declaration of the attribute by which IL2CPP is told to leave out its own safety checks in a class or method. IL2CPP finds it
// by its full name, so the names and numbers are given. Used in the phone conversion's hot loops (Etc2Enc, Bc, Lz4), whose
// entry points check their buffers themselves.
using System;

namespace Unity.IL2CPP.CompilerServices
{
    /// <summary>The checks that can be switched off.</summary>
    public enum Option
    {
        NullChecks = 1,
        ArrayBoundsChecks = 2,
        DivideByZeroChecks = 3,
    }

    /// <summary>Switches one check on or off for what it stands on.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = true)]
    public sealed class Il2CppSetOptionAttribute : Attribute
    {
        public Il2CppSetOptionAttribute(Option option, object value) => (Option, Value) = (option, value);

        public Option Option { get; }
        public object Value { get; }
    }
}
