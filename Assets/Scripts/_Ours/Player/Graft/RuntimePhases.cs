// PC platform layer: reviewed startup phases on generated metadata.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;

namespace Lustre.Graft;

public static class RuntimePhases
{
    const string AttributeName = "UnityEngine.RuntimeInitializeOnLoadMethodAttribute";

    // The native install registry and the Editor must see the same reviewed phases. Metadata only: never load game code.
    public static int Apply(ModuleDefinition module, string recordsPath)
    {
        var records = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(recordsPath))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
            var fields = line.Split('\t');
            if (fields.Length != 3 || fields.Take(2).Any(f => f.Length == 0 || f.Any(char.IsWhiteSpace)) ||
                !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int phase) ||
                phase < 0 || phase > 4 || !records.TryAdd(fields[0] + "::" + fields[1], phase))
                throw new InvalidDataException("Invalid edit-layer startup phase record");
        }

        var edits = new List<(MethodDefinition Method, CustomAttribute Before, CustomAttribute After)>();
        foreach (var record in records)
        {
            var methods = module.GetAllTypes().SelectMany(t => t.Methods)
                .Where(m => m.DeclaringType.FullName.Replace('+', '/') + "::" + m.Name == record.Key).ToArray();
            var callbacks = methods.Where(m => m.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.FullName == AttributeName)).ToArray();
            if (callbacks.Length != 1)
                throw new InvalidDataException("Missing or ambiguous runtime startup method: " + record.Key);
            var method = callbacks[0];
            if (!method.IsStatic || method.Signature == null || method.Signature.ParameterTypes.Count != 0 ||
                method.Signature.ReturnType.FullName != "System.Void" || method.GenericParameters.Count != 0 ||
                GenericOwner(method.DeclaringType))
                throw new InvalidDataException("Invalid runtime startup method: " + record.Key);
            var attributes = method.CustomAttributes.Where(a => a.Constructor?.DeclaringType?.FullName == AttributeName).ToArray();
            if (attributes.Length != 1)
                throw new InvalidDataException("Duplicate runtime startup attribute: " + record.Key);
            var original = attributes[0];
            var signature = original.Signature ?? throw new InvalidDataException("Unreadable runtime startup attribute");
            var parameters = original.Constructor.Signature?.ParameterTypes;
            if (parameters == null || parameters.Count != signature.FixedArguments.Count || parameters.Count > 1 ||
                parameters.Count == 1 && parameters[0].FullName != "UnityEngine.RuntimeInitializeLoadType")
                throw new InvalidDataException("Unknown runtime startup attribute constructor");
            int oldPhase = signature.FixedArguments.Count switch
            {
                0 => 0,
                1 => Convert.ToInt32(signature.FixedArguments[0].Elements.Single(), CultureInfo.InvariantCulture),
                _ => throw new InvalidDataException("Unknown runtime startup attribute constructor")
            };
            if (oldPhase < 0 || oldPhase > 4) throw new InvalidDataException("Unknown runtime startup phase");
            if (oldPhase == record.Value) continue;

            var attributeType = original.Constructor.DeclaringType;
            var enumType = new TypeReference(module, attributeType.Scope, "UnityEngine", "RuntimeInitializeLoadType").ToTypeSignature(true);
            var constructor = new MemberReference(attributeType, ".ctor", MethodSignature.CreateInstance(module.CorLibTypeFactory.Void, new[] { enumType }));
            var replacement = new CustomAttribute(constructor,
                new CustomAttributeSignature(new CustomAttributeArgument(enumType, record.Value)));
            foreach (var argument in signature.NamedArguments) replacement.Signature.NamedArguments.Add(argument);
            edits.Add((method, original, replacement));
        }
        // Resolve and validate every row before mutating the module, including a missing final row.
        foreach (var edit in edits)
            edit.Method.CustomAttributes[edit.Method.CustomAttributes.IndexOf(edit.Before)] = edit.After;
        return edits.Count;
    }

    static bool GenericOwner(TypeDefinition type)
    {
        for (; type != null; type = type.DeclaringType)
            if (type.GenericParameters.Count != 0) return true;
        return false;
    }
}
