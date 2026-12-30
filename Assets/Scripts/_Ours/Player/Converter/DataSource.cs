// What a prepared game was made for: the data file's fact "source". Owned code.
namespace PcConvert
{
    public static class DataSource
    {
        /// <summary>"format 9, platform 24, rgba": the data version, Unity's number of the system, and whether the graphics card shows ASTC textures as they
        /// are and BC ones (without: made into ETC2).</summary>
        public static string Of(int format, int platform, bool astc, bool bc) =>
            "format " + format + ", platform " + platform + ", " + (astc ? "astc" : "rgba") + (bc ? "" : ", etc2");

        /// <summary>The system a file was prepared for, when it is another one ("Windows"); else null.</summary>
        public static string OtherSystem(string source, int platform)
        {
            foreach (var (number, name) in new[] { (19, "Windows"), (24, "Linux"), (2, "a Mac"), (13, "Android"), (9, "an iPhone") })
                if (number != platform && Has(source, "platform " + number)) return name;
            return null;
        }

        /// <summary>The file holds textures that a graphics card like this cannot show: ASTC ones kept as they are, BC ones on a card without, or
        /// ETC2, which a PC's cards do not have (`etc2`: a phone's all do, also the ones that have BC).</summary>
        public static bool ForAnotherCard(string source, bool astc, bool bc, bool etc2 = false) =>
            Has(source, "astc") && !astc || (Has(source, "etc2") ? bc && !etc2 : !bc);

        static bool Has(string source, string part)
        {
            foreach (var word in (source ?? "").Split(','))
                if (word.Trim() == part) return true;
            return false;
        }
    }
}
