namespace Dpr.Message
{
    public partial class MessageTagAnalyzer
    {
        // Turns a colour tag of a message into the rich text mark the text display understands.
        public global::Dpr.Message.LabelTagDataModel ColorTagAnalysis(global::Nintendo.MessageStudio.Lib.ColorTagInfo colorTagInfo)
        {
            return new global::Dpr.Message.LabelTagDataModel
            {
                index = colorTagInfo.Index,
                patternID = global::Dpr.Message.MessageEnumData.TagPatternID.RichText,
                tagGroupID = (global::Dpr.Message.MessageEnumData.GroupTagID)colorTagInfo.TagGroup,
                tagID = colorTagInfo.Tag,
                strValue = GetColorMark(colorTagInfo.Color)
            };
        }

        // Black, whatever its alpha, stands for "back to the normal colour".
        private static string GetColorMark(global::Nintendo.MessageStudio.Lib.LMSColor color)
        {
            const int closingMarkText = 14527;
            const int openingMarkText = 14528;

            if (color.R == 0 && color.G == 0 && color.B == 0)
            {
                return global::PcPlatform.PcGameText.Lit(closingMarkText);
            }

            // Two digits per channel, with a leading zero where needed.
            string digits = color.R.ToString("X2") + color.G.ToString("X2")
                + color.B.ToString("X2") + color.A.ToString("X2");
            return global::PcPlatform.PcGameText.Lit(openingMarkText) + digits + ">";
        }
    }
}
