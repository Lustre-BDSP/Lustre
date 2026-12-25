// PC platform layer: compatible names for player environment options.
using System;

namespace PcPlatform
{
    public static class PcEnvironment
    {
        // Prefer the Lustre spelling, including an explicitly empty value. Existing launchers and Android args.txt files
        // still use UDPR_ names, so retaining a fallback keeps their settings without migrating or rewriting those files.
        public static string Get(string suffix) =>
            Environment.GetEnvironmentVariable("LUSTRE_" + suffix) ?? Environment.GetEnvironmentVariable("UDPR_" + suffix);
    }
}
