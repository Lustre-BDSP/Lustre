// Clean-room implementation (batch 10, c2) from specs/PiaPluginSession.SessionSearchCriteriaNative..ctor.spec.md only.
public partial class PiaPluginSession
{
    public partial struct SessionSearchCriteriaNative
    {
        internal SessionSearchCriteriaNative(global::PiaPluginSession.SessionSearchCriteria criteria)
        {
            // One running size counter for the attribute list, the range list and both UTF-8 strings (final value unused).
            int bufferSize = 0;

            setCondMask = criteria.setCondMask;
            participantNumMin = criteria.GetParticipantNumMin();
            participantNumMax = criteria.GetParticipantNumMax();
            isOpenedOnly = criteria.IsOpenedOnly();
            isVacantOnly = criteria.IsVacantOnly();
            gameMode = criteria.GetGameMode();

            global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteria.Attribute> attributeList = criteria.GetAttributeList();
            attributeNativeNum = attributeList.Count;
            global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteriaNative.AttributeNative> attributeNativeList =
                new global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteriaNative.AttributeNative>();
            foreach (global::PiaPluginSession.SessionSearchCriteria.Attribute attribute in attributeList)
            {
                // The AttributeNative constructor writes the value list with its own fresh size counter.
                attributeNativeList.Add(new global::PiaPluginSession.SessionSearchCriteriaNative.AttributeNative(attribute));
            }
            pAttributeNativeArray = global::UnmanagedMemoryManager.WriteList(attributeNativeList, ref bufferSize);

            global::System.Collections.Generic.List<global::PiaPluginSession.SessionSearchCriteria.AttributeRange> attributeRangeList = criteria.GetAttributeRangeList();
            attributeRangeNum = attributeRangeList.Count;
            pAttributeRangeArray = global::UnmanagedMemoryManager.WriteList(attributeRangeList, ref bufferSize);

            // Shipped: fewer than 2 elements throws after the blocks above were written (they are not released).
            resultOffset = criteria.resultRange[0];
            resultSize = criteria.resultRange[1];

            // Shipped: WriteUtf8 is called even for a null country code.
            pCountryCode = global::UnmanagedMemoryManager.WriteUtf8(criteria.GetCountryCode(), ref bufferSize);

            ratingValue = criteria.GetRatingValue();
            disconnectionRate = criteria.GetDisconnectionRate();
            violationRate = criteria.GetViolationRate();
            isGeoIpUsed = criteria.IsGeoIpUsed();
            scoreSettingIndex = criteria.GetScoreSettingIndex();
            selectionMethod = (int)criteria.GetSelectionMethod();
            localCommunicationId = criteria.GetLocalCommunicationId();

            string matchmakeKeyword = criteria.GetSessionMatchmakeKeyword();
            pMmatchmakeKeyword = matchmakeKeyword != null
                ? global::UnmanagedMemoryManager.WriteUtf8(matchmakeKeyword, ref bufferSize)
                : global::System.IntPtr.Zero;

            isExcludeUserPasswordSet = criteria.IsExcludeUserPasswordSet();
        }
    }
}
