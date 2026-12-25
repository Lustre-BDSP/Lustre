// Developer host only: stands in for the player's environment reader that the converter sources call.
namespace PcPlatform
{
    static class PcEnvironment
    {
        public static string Get(string name) => System.Environment.GetEnvironmentVariable("LUSTRE_" + name);
    }
}
