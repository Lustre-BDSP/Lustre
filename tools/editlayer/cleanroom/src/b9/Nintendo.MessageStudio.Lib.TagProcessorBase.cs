namespace Nintendo.MessageStudio.Lib
{
    public abstract partial class TagProcessorBase
    {
        /// <summary>Hands a tag of the built-in group to the handler for its kind.</summary>
        private void ProcessSystemTag(ushort tag, byte[] param)
        {
            const ushort ruby = 0;
            const ushort font = 1;
            const ushort size = 2;
            const ushort color = 3;
            const ushort pageBreak = 4;

            switch (tag)
            {
                case ruby:
                    ProcessRubyTag(new global::Nintendo.MessageStudio.Lib.RubyTagInfo(param));
                    break;
                case font:
                    ProcessFontTag(new global::Nintendo.MessageStudio.Lib.FontTagInfo(param));
                    break;
                case size:
                    ProcessSizeTag(new global::Nintendo.MessageStudio.Lib.SizeTagInfo(param));
                    break;
                case color:
                    ProcessColorTag(new global::Nintendo.MessageStudio.Lib.ColorTagInfo(param));
                    break;
                case pageBreak:
                    ProcessPageBreakTag(new global::Nintendo.MessageStudio.Lib.PageBreakTagInfo());
                    break;
                default:
                    throw new global::System.InvalidOperationException(global::PcPlatform.PcGameText.Lit(16902) + tag.ToString());
            }
        }
    }
}
