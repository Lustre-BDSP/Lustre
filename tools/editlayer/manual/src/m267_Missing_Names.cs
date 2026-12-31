// MANUAL (edit layer, ours - National Dex): the name of a species, an Ability or a move of a Pokemon in the save that the installed import does not have
// (NatDex.Missing). The game finds a text by its number and gets nothing past the end of its file, or a row without a label there: the pages showed an empty
// line, and the party page in battle stopped halfway with an error (a line without a label has no attributes). Such a name reads "???", and its description is empty. The files keep their length, so no list to choose from gets longer.
using Dpr.Message;

namespace NatDex
{
    internal static class patch_Missing_m267
    {
        static readonly string[] names = { global::PcPlatform.PcGameText.Lit(3402), global::PcPlatform.PcGameText.Lit(3287), global::PcPlatform.PcGameText.Lit(3143) }, infos = { global::PcPlatform.PcGameText.Lit(3286), global::PcPlatform.PcGameText.Lit(3288) };

        public static LabelData Line__m267(MsbtDataModel self, int labelIndex, LabelData result)
        {
            if (labelIndex <= 0 || self.fileName == null || self.labelDataArray == null || self.labelDataArray.Length < 2) return result;
            bool name = Ends(self.fileName, names);
            if (!name && !Ends(self.fileName, infos)) return result;
            if (result != null && !string.IsNullOrEmpty(result.labelName) && result.wordDataArray != null && (!name || Text(result))) return result;
            var line = RiftItem.Blank(self.labelDataArray[1], labelIndex, Label + labelIndex);
            line.wordDataArray = RiftItem.Words(name ? Missing.NoName : "", int.MaxValue);
            return line;
        }

        const string Label = "MISSING_";

        // (a text box asks for a line's label first and then for the line of that label)
        public static bool Named__m267(MsbtDataModel self, string labelName, out LabelData __result)
        {
            __result = labelName != null && labelName.StartsWith(Label, System.StringComparison.Ordinal) && int.TryParse(labelName.Substring(Label.Length), out int index)
                ? Line__m267(self, index, null) : null;
            return __result != null;
        }

        static bool Text(LabelData line)
        {
            foreach (var word in line.wordDataArray) if (!string.IsNullOrEmpty(word?.str)) return true;
            return false;
        }

        static bool Ends(string file, string[] with)
        {
            foreach (var x in with) if (file.EndsWith(x, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
