// Authored Unity 7 Editor compatibility for locally purchased tools. No vendor implementation copied.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
namespace Lustre.EditorCompatibility {
 public static class TweenTools {
  public static string GetAssemblyFilePath(Assembly assembly) {
   string name=assembly.GetName().Name,filename=name+".dll";
   var paths=AssetDatabase.FindAssets(name).Select(AssetDatabase.GUIDToAssetPath).Where(p=>string.Equals(Path.GetFileName(p),filename,StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).ToArray();
   if(paths.Length==1)return Path.GetFullPath(paths[0]);
   return Path.GetFullPath(assembly.Location);
  }
  public static bool IsValidBuildTargetGroup(BuildTargetGroup group) {
   if(group==BuildTargetGroup.Unknown)return false;
   try {return !string.IsNullOrEmpty(NamedBuildTarget.FromBuildTargetGroup(group).TargetName);}
   catch(ArgumentException){return false;}
  }
 }
}
