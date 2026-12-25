// Clean-room implementation of AssetBundleDownloadManifest.Append(string, AssetBundleDownloadManifest) and
// AssetBundleDownloadManifest.MarkDifference(AssetBundleDownloadManifest), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.AssetAssistant
{
    public partial class AssetBundleDownloadManifest
    {
        /// <summary>Merges another manifest's records: unknown ones added as "not installed" copies, changed and not older ones refreshed.</summary>
        public void Append(string projectName, global::SmartPoint.AssetAssistant.AssetBundleDownloadManifest appendManifest)
        {
            global::System.Collections.Generic.List<global::SmartPoint.AssetAssistant.AssetBundleRecord> records =
                new global::System.Collections.Generic.List<global::SmartPoint.AssetAssistant.AssetBundleRecord>(_records);

            global::SmartPoint.AssetAssistant.AssetBundleRecord[] incomingRecords = appendManifest._records;
            for (int i = 0; i < incomingRecords.Length; i++)
            {
                global::SmartPoint.AssetAssistant.AssetBundleRecord incoming = incomingRecords[i];

                // The lookup is not updated during the loop: unknown duplicates each get their own copy (shipped).
                if (!_recordLookupFromAssetBundleName.TryGetValue(incoming.assetBundleName, out global::SmartPoint.AssetAssistant.AssetBundleRecord known)
                    || known == null)
                {
                    global::SmartPoint.AssetAssistant.AssetBundleRecord copy = new global::SmartPoint.AssetAssistant.AssetBundleRecord(incoming);
                    copy.hash = default; // "not installed"
                    copy.projectName = projectName;
                    records.Add(copy);
                    copy.latest = incoming;
                    _dirty = true;
                }
                else if (known.hash == incoming.hash)
                {
                    // same version: nothing
                }
                else if (incoming.lastWriteTime < known.lastWriteTime)
                {
                    // incoming is older: nothing
                }
                else if (known.latest != null && incoming.lastWriteTime < known.latest.lastWriteTime)
                {
                    // OURS (review fix): older than the update already pending: nothing (the shipped check compared only
                    // with the installed time, so a later but older update replaced the pending one)
                }
                else
                {
                    // Refreshed in place; own hash / lastWriteTime / name / streaming flag kept (shipped). Arrays shared.
                    known.projectName = projectName;
                    known.allDependencies = incoming.allDependencies;
                    known.assetPaths = incoming.assetPaths;
                    known.size = incoming.size;
                    known.latest = incoming;
                    _dirty = true;
                }
            }

            _records = records.ToArray();

            // Runs whenever _dirty is true at this point, also from before this call (shipped).
            if (_dirty)
            {
                _assetBundleNamesWithVariant = global::System.Linq.Enumerable.ToArray(
                    global::System.Linq.Enumerable.Union(_assetBundleNamesWithVariant, appendManifest._assetBundleNamesWithVariant));
            }

            BuildLookupTables();
        }

        /// <summary>Marks what the newer manifest adds or changes (not-installed copies, refreshed records, variant names by reference).</summary>
        private void MarkDifference(global::SmartPoint.AssetAssistant.AssetBundleDownloadManifest latestManifest)
        {
            // Always made first, also when latestManifest is null (a null _records throws here; shipped).
            global::System.Collections.Generic.List<global::SmartPoint.AssetAssistant.AssetBundleRecord> records =
                new global::System.Collections.Generic.List<global::SmartPoint.AssetAssistant.AssetBundleRecord>(_records);

            if (latestManifest != null)
            {
                global::SmartPoint.AssetAssistant.AssetBundleRecord[] latestRecords = latestManifest._records;
                for (int i = 0; i < latestRecords.Length; i++)
                {
                    global::SmartPoint.AssetAssistant.AssetBundleRecord latest = latestRecords[i];

                    if (!_recordLookupFromAssetBundleName.TryGetValue(latest.assetBundleName, out global::SmartPoint.AssetAssistant.AssetBundleRecord known)
                        || known == null)
                    {
                        // The copy keeps the newer record's own projectName (no argument here).
                        global::SmartPoint.AssetAssistant.AssetBundleRecord copy = new global::SmartPoint.AssetAssistant.AssetBundleRecord(latest);
                        copy.hash = default;
                        records.Add(copy);
                        copy.latest = latest;
                        _dirty = true;
                    }
                    else if (known.hash == latest.hash)
                    {
                        // same version: nothing
                    }
                    else if (latest.lastWriteTime < known.lastWriteTime)
                    {
                        // newer manifest's record is older: nothing
                    }
                    else if (known.latest != null && latest.lastWriteTime < known.latest.lastWriteTime)
                    {
                        // OURS (review fix): older than the update already pending: nothing (the shipped check compared only
                        // with the installed time, so a later but older update replaced the pending one)
                    }
                    else
                    {
                        // Refreshed in place; own hash and lastWriteTime kept ("update available").
                        known.projectName = latest.projectName;
                        known.allDependencies = latest.allDependencies;
                        known.assetPaths = latest.assetPaths;
                        known.size = latest.size;
                        known.latest = latest;
                        _dirty = true;
                    }
                }

                _records = records.ToArray();

                // Reference comparison, not content (shipped).
                if (_assetBundleNamesWithVariant != latestManifest._assetBundleNamesWithVariant)
                {
                    _assetBundleNamesWithVariant = latestManifest._assetBundleNamesWithVariant;
                    _dirty = true;
                }
            }

            BuildLookupTables();
        }
    }
}
