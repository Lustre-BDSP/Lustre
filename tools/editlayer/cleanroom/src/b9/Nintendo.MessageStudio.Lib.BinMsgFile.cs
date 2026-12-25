// Clean-room implementation of Nintendo.MessageStudio.Lib.BinMsgFile.GetLabel(int), written only from
// the clean-room batch 9 spec and its interface.

namespace Nintendo.MessageStudio.Lib
{
    public partial class BinMsgFile
    {
        /// <summary>The label of the text at index, as the message library reports it; null when the library reports 0 or below.</summary>
        public string GetLabel(int index)
        {
            global::System.Text.StringBuilder labelName = new global::System.Text.StringBuilder(256);
            if (global::Nintendo.MessageStudio.Lib.Libms.LMS_GetLabelByTextIndex(FileObjectPtr, index, labelName) >= 1)
            {
                return labelName.ToString();
            }

            return null;
        }
    }
}
