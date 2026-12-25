// Clean-room implementation of AssetManager.OnStreamWriteFinished(IAsyncResult), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.AssetAssistant
{
    public partial class AssetManager
    {
        /// <summary>Cache-file write callback: records the bundle as installed at its latest hash, closes the file, releases the cache.</summary>
        private static void OnStreamWriteFinished(global::System.IAsyncResult asyncResult)
        {
            global::SmartPoint.AssetAssistant.AssetBundleRequestItem item = (global::SmartPoint.AssetAssistant.AssetBundleRequestItem)asyncResult.AsyncState;
            global::SmartPoint.AssetAssistant.AssetBundleRecord record = item.cache.record;

            // OURS (review fix): the shipped callback switched the hash (and cleared latest) BEFORE EndWrite, so a failed write
            // left the record naming the broken file as installed, the file open and the cache reference held. Now the write is
            // finished and the file closed first; only a successful write publishes the new version - its hash AND its
            // lastWriteTime (the shipped code kept the old time, so an older update could later pass the manifest's age check).
            // The stream is cleared and the cache released in every case; a write error still escapes the callback.
            global::System.IO.FileStream stream = item.fileStream;
            try
            {
                try
                {
                    stream.EndWrite(asyncResult);
                }
                finally
                {
                    stream.Close();
                }

                global::SmartPoint.AssetAssistant.AssetBundleRecord installed = record.latest;
                record.hash = installed.hash;
                record.lastWriteTime = installed.lastWriteTime;
                record.latest = null;
            }
            finally
            {
                item.fileStream = null;
                item.cache.Release(); // balances the download path's AddRef; count ignored
            }
        }
    }
}
