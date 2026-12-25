// check_game_code_compiles.py's program: the runtime compiles every method of one assembly, and the ones it refuses are printed.
// Arguments: the assembly, then the folders its references are in. Exit 1 = a type did not load: its methods were not tried.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

static class GameCodeCompiles
{
    static int Main(string[] args)
    {
        var context = new AssemblyLoadContext("game");
        context.Resolving += (c, name) => args.Skip(1).Select(d => Path.Combine(d, name.Name + ".dll")).Where(File.Exists)
            .Select(p => c.LoadFromAssemblyPath(Path.GetFullPath(p))).FirstOrDefault();
        Type[] types;
        int missing = 0, compiled = 0, invalid = 0, generic = 0;
        try { types = context.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetTypes(); }
        catch (ReflectionTypeLoadException e)
        {
            types = e.Types.Where(t => t != null).ToArray();
            missing = e.Types.Length - types.Length;
            foreach (var reason in e.LoaderExceptions.Where(x => x != null).Select(x => x.Message.Replace('\n', ' ').Replace('\r', ' ')).Distinct())
                Console.WriteLine("NOT LOADED\t" + reason);
        }
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var type in types)
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                try
                {
                    if (method.IsAbstract || method.GetMethodBody() == null) continue;
                    if (type.ContainsGenericParameters || method.ContainsGenericParameters) { generic++; continue; }
                    compiled++;
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
                catch (InvalidProgramException) { invalid++; Console.WriteLine("INVALID\t" + type.FullName + "::" + method.Name); }
                catch (Exception e) { invalid++; Console.WriteLine("REFUSED " + e.GetType().Name + "\t" + type.FullName + "::" + method.Name); }
            }
        Console.WriteLine($"DONE\t.NET {Environment.Version}: {compiled} methods compiled, {invalid} refused, {generic} generic ones not tried, {missing} types not loaded");
        return missing == 0 ? 0 : 1;
    }
}
