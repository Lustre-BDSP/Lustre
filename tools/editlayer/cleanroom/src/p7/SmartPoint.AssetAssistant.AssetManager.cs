// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 7): SmartPoint.AssetAssistant.AssetManager - ProcessRequestItem + _reportedMissingBundles.
// Written from its interface and
// the clean-room pilot 7 spec only.
using SmartPoint.AssetAssistant.UnityExtensions;

namespace SmartPoint.AssetAssistant
{
    public partial class AssetManager
    {
        // Ours: the uris already named by the "[Lustre] AssetBundle could not be loaded" line (once per uri for the whole run).
        private static readonly System.Collections.Generic.HashSet<string> _reportedMissingBundles =
            new System.Collections.Generic.HashSet<string>();

        private static bool ProcessRequestItem(SmartPoint.AssetAssistant.IAssetRequestItem requestItem)
        {
            // Read once; every invocation below uses this value.
            RequestEventCallback callback = requestItem.callback;
            RequestStatus stage = requestItem.status;

            // "Activated for every loaded asset" of a cache entry.
            void ActivateAll(AssetBundleCache entry)
            {
                if (callback == null)
                {
                    return;
                }

                UnityEngine.Object[] assets = entry.loadedAssets;
                for (int i = 0; i < assets.Length; i++)
                {
                    UnityEngine.Object asset = assets[i];
                    callback.Invoke(RequestEventType.Activated, asset.name, asset);
                }
            }

            // "Release the item's bundle": until the cache reports no reference left.
            void ReleaseItemBundle(string uri)
            {
                while (AssetBundleCache.ReleaseFromAssetBundleName(uri, false) > 0)
                {
                }
            }

            string TimedLine(string format, string uri)
            {
                return string.Format(format, uri, UnityEngine.Time.realtimeSinceStartup);
            }

            for (;;)
            {
                switch (stage)
                {
                    case RequestStatus.ResolveDependencies:
                    {
                        // No status write on entry.
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem != null)
                        {
                            string uri = bundleItem.uri;
                            UnityEngine.Debug.Log(TimedLine(global::PcPlatform.PcGameText.Lit(436), uri));

                            AssetBundleCache existing = AssetBundleCache.Get(uri, true);
                            if (existing != null)
                            {
                                if (StartupSettings.assetBundleTarget == AssetBundleTarget.AssetDatabase
                                    && existing.record == null
                                    && !ReferenceEquals(existing.variants, bundleItem.variants))
                                {
                                    ReleaseItemBundle(uri);
                                    return false;
                                }

                                bundleItem.cache = existing;
                                existing.AddRef();

                                string[] dependencies = existing.record.allDependencies;
                                for (int i = 0; i < dependencies.Length; i++)
                                {
                                    string mapped = RemapVariantName(dependencies[i], bundleItem.variants);
                                    AssetBundleCache dependency = AssetBundleCache.Get(mapped, true);
                                    if (dependency == null)
                                    {
                                        // Dependencies AddRef'd so far in this loop stay referenced.
                                        ReleaseItemBundle(uri);
                                        return false;
                                    }

                                    dependency.AddRef();
                                }

                                stage = RequestStatus.WaitForCacheLoading;
                                continue;
                            }

                            AssetBundleRecord record = GetAssetBundleRecord(bundleItem.manifest, uri);
                            if (record == null)
                            {
                                bundleItem.status = RequestStatus.FileNotFound;
                                return false;
                            }

                            if (record.isStreamingSceneAssetBundle)
                            {
                                bundleItem.loadAllAssets = false;
                            }

                            AssetBundleCache added = AssetBundleCache.Add(record, false, bundleItem.variants);
                            bundleItem.cache = added;

                            if (record.projectName.IsNullOrEmpty())
                            {
                                added.isLoaded = true;
                            }
                            else
                            {
                                string[] remapped = added.remapDependencies;
                                for (int i = 0; i < remapped.Length; i++)
                                {
                                    string name = remapped[i];
                                    AssetBundleCache dependency = AssetBundleCache.Get(name, true);
                                    if (dependency != null)
                                    {
                                        dependency.AddRef();
                                        continue;
                                    }

                                    if (_dependencyRequestPacket == null)
                                    {
                                        _dependencyRequestPacket = new RequestItemPacket();
                                    }

                                    AssetBundleRequestItem dependencyItem =
                                        new AssetBundleRequestItem(bundleItem.manifest, name, false, false, bundleItem.variants);
                                    AssetBundleCache dependencyEntry = AssetBundleCache.Add(
                                        bundleItem.manifest.GetAssetBundleRecord(name), false, bundleItem.variants);
                                    dependencyItem.cache = dependencyEntry;

                                    AssetBundleRecord dependencyRecord = dependencyEntry.record;
                                    if (dependencyRecord == null)
                                    {
                                        UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(437) + name);
                                    }

                                    // A null record fails here (shipped).
                                    if (dependencyRecord.latest != null)
                                    {
                                        dependencyItem.status = dependencyRecord.isBeginInstalled
                                            ? RequestStatus.WaitForInstallation
                                            : RequestStatus.LoadAndInstall;
                                    }

                                    _dependencyRequestPacket.packet.Add(dependencyItem);
                                }
                            }

                            if (record.latest == null)
                            {
                                stage = RequestStatus.LoadAssetBundle;
                            }
                            else if (!record.isBeginInstalled)
                            {
                                stage = RequestStatus.LoadAndInstall;
                            }
                            else
                            {
                                stage = RequestStatus.WaitForInstallation;
                            }

                            continue;
                        }

                        AssetRequestItem assetItem = requestItem as AssetRequestItem;
                        if (assetItem != null)
                        {
                            string uri = assetItem.uri;
                            string bundleName;
                            if (SceneDatabase.Contains(uri))
                            {
                                bundleName = SceneDatabase.GetAssetBundleName(uri);
                            }
                            else if (GetAssetBundleRecord(assetItem.manifest, assetItem.assetBundleName) == null)
                            {
                                bundleName = Sequencer.editorProxy.GetAssetBundleNameAtPath(uri);
                            }
                            else
                            {
                                bundleName = assetItem.manifest.GetAssetBundleNameAtPath(uri);
                            }

                            if (bundleName.IsNullOrEmpty())
                            {
                                stage = RequestStatus.LoadAsset;
                                continue;
                            }

                            assetItem.assetBundleName = bundleName;

                            AssetBundleCache entry = AssetBundleCache.Get(bundleName, true);
                            if (entry != null)
                            {
                                entry.AddRef();
                                stage = RequestStatus.LoadAsset;
                                continue;
                            }

                            if (_dependencyRequestPacket == null)
                            {
                                _dependencyRequestPacket = new RequestItemPacket();
                            }

                            _dependencyRequestPacket.packet.Add(
                                new AssetBundleRequestItem(assetItem.manifest, bundleName, false, true, null));
                            assetItem.status = RequestStatus.LoadAsset;
                            return false;
                        }

                        return false;
                    }

                    case RequestStatus.LoadAndInstall:
                    {
                        if (!_cacheEnabled)
                        {
                            // Status 2 is not written on this path.
                            stage = RequestStatus.LoadAssetBundle;
                            continue;
                        }

                        requestItem.status = RequestStatus.LoadAndInstall;
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;

                        if (!bundleItem.error.IsNullOrEmpty())
                        {
                            bundleItem.webRequest.Dispose();
                            bundleItem.webRequest = null;
                            bundleItem.error = null;
                            return false;
                        }

                        if (bundleItem.webRequest == null)
                        {
                            AssetBundleDownloadManifest latest = bundleItem.manifest.latest;
                            if (latest == null || StartupSettings.assetBundleTarget == AssetBundleTarget.AssetDatabase)
                            {
                                UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(438) + bundleItem.manifest.projectName);
                                return false;
                            }

                            UnityEngine.Networking.UnityWebRequest created = UnityEngine.Networking.UnityWebRequest.Get(latest.path + bundleItem.uri);
                            created.SendWebRequest();
                            bundleItem.webRequest = created;
                            return false;
                        }

                        UnityEngine.Networking.UnityWebRequest request = bundleItem.webRequest;
                        if (request.result == UnityEngine.Networking.UnityWebRequest.Result.ProtocolError
                            || request.result == UnityEngine.Networking.UnityWebRequest.Result.ConnectionError)
                        {
                            string errorText = request.error;
                            bundleItem.error = errorText.IsNullOrEmpty() ? global::PcPlatform.PcGameText.Lit(439) : errorText;
                            _errorRequestList.Add(bundleItem);
                            return false;
                        }

                        if (!request.isDone)
                        {
                            return false;
                        }

                        // Old cache file: any failure in this step is ignored (the hash then stays).
                        try
                        {
                            AssetBundleRecord oldRecord = bundleItem.cache.record;
                            if (oldRecord.hash.isValid)
                            {
                                System.IO.File.Delete(cachePath + "/" + UnityEngine.Application.productName + "/" + oldRecord.hash.ToString());
                                oldRecord.hash = default(RecordedHash);
                            }
                        }
                        catch
                        {
                        }

                        AssetBundleCache cacheEntry = bundleItem.cache;
                        byte[] data = request.downloadHandler.data;
                        string path = cachePath + "/" + bundleItem.manifest.projectName + "/"
                            + cacheEntry.record.latest.hash.ToString();
                        cacheEntry.AddRef();
                        bundleItem.createRequest = UnityEngine.AssetBundle.LoadFromMemoryAsync(data);
                        bundleItem.fileStream = new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None, 4096, true);
                        bundleItem.fileStream.BeginWrite(data, 0, unchecked((int)cacheEntry.record.size), OnStreamWriteFinished, bundleItem);

                        stage = RequestStatus.LoadAssetBundle;
                        continue;
                    }

                    case RequestStatus.RequestInstallation:
                    {
                        requestItem.status = RequestStatus.RequestInstallation;
                        InstallRequestItem installItem = requestItem as InstallRequestItem;

                        int sent = 0;
                        InstallRequestItem.InstallItem[] items = installItem.items;
                        for (int i = 0; i < items.Length; i++)
                        {
                            InstallRequestItem.InstallItem element = items[i];
                            if (element.record.latest == null)
                            {
                                continue;
                            }

                            if (element.webRequest != null)
                            {
                                element.webRequest.Dispose();
                                element.webRequest = null;
                            }

                            AssetBundleDownloadManifest manifest = installItem.manifest;
                            UnityEngine.Networking.UnityWebRequest request = UnityEngine.Networking.UnityWebRequest.Get(manifest.latest.path + element.record.assetBundleName);
                            request.downloadHandler = new InstallHandler(
                                manifest.projectName + "/" + element.record.latest.hash.ToString(), _preallocatedBuffer);
                            request.timeout = 0;

                            if (sent < MaxInstallRequest)
                            {
                                // OURS (review fix): the timeout is set before sending - a sent request no longer takes it
                                request.timeout = Timeout;
                                request.SendWebRequest();
                                element.send = true;
                                sent++;
                            }

                            element.webRequest = request;
                        }

                        stage = RequestStatus.InstallAssetBundles;
                        continue;
                    }

                    case RequestStatus.InstallAssetBundles:
                    {
                        requestItem.status = RequestStatus.InstallAssetBundles;
                        InstallRequestItem installItem = requestItem as InstallRequestItem;

                        bool isError = false;
                        bool finished = true;
                        int sending = 0;
                        InstallRequestItem.InstallItem[] items = installItem.items;

                        for (int i = 0; i < items.Length; i++)
                        {
                            InstallRequestItem.InstallItem element = items[i];
                            UnityEngine.Networking.UnityWebRequest request = element.webRequest;
                            if (request == null || !element.send)
                            {
                                continue;
                            }

                            if (request.result == UnityEngine.Networking.UnityWebRequest.Result.ProtocolError
                                || request.result == UnityEngine.Networking.UnityWebRequest.Result.ConnectionError)
                            {
                                UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(440) + request.url);
                                finished = false;
                                element.send = false;
                                isError = true;
                            }
                            else if (request.isDone)
                            {
                                ulong downloaded = request.downloadedBytes;
                                installItem.installSize += downloaded > (ulong)long.MaxValue ? 0L : (long)downloaded;
                                request.Dispose();
                                element.webRequest = null;

                                AssetBundleRecord record = element.record;
                                record.hash = record.latest.hash;
                                record.lastWriteTime = record.latest.lastWriteTime;
                                record.latest = null;
                                finished = false;
                                record.isBeginInstalled = false;
                                element.send = false;
                            }
                            else
                            {
                                sending++;
                                finished = false;
                            }
                        }

                        if (isError)
                        {
                            installItem.status = RequestStatus.RequestInstallation;
                            _errorRequestList.Add(installItem);
                            return false;
                        }

                        if (sending < MaxInstallRequest)
                        {
                            for (int i = 0; i < items.Length; i++)
                            {
                                InstallRequestItem.InstallItem element = items[i];
                                if (element.webRequest == null || element.send)
                                {
                                    continue;
                                }

                                element.send = true;
                                element.webRequest.timeout = Timeout;
                                element.webRequest.SendWebRequest();
                                sending++;
                                if (sending >= MaxInstallRequest)
                                {
                                    break;
                                }
                            }
                        }

                        if (!finished)
                        {
                            return false;
                        }

                        stage = _cacheEnabled ? RequestStatus.SaveManifest : RequestStatus.Complete;
                        continue;
                    }

                    case RequestStatus.SaveManifest:
                    {
                        // No status write. Any item that is not an InstallRequestItem fails here (shipped).
                        InstallRequestItem installItem = requestItem as InstallRequestItem;
                        AssetBundleDownloadManifest manifest = installItem.manifest;
                        manifest.Save(cachePath + "/" + manifest.projectName + global::PcPlatform.PcGameText.Lit(441), false);
                        stage = RequestStatus.Complete;
                        continue;
                    }

                    case RequestStatus.WaitForInstallation:
                    {
                        requestItem.status = RequestStatus.WaitForInstallation;
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem.cache.record.isBeginInstalled)
                        {
                            return false;
                        }

                        stage = RequestStatus.LoadAssetBundle;
                        continue;
                    }

                    case RequestStatus.WaitForCacheLoading:
                    {
                        requestItem.status = RequestStatus.WaitForCacheLoading;
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (!bundleItem.cache.isLoaded)
                        {
                            UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(442) + bundleItem.uri);
                            return false;
                        }

                        stage = bundleItem.loadAllAssets ? RequestStatus.LoadAsset : RequestStatus.LoadFinished;
                        continue;
                    }

                    case RequestStatus.WaitForCacheWriting:
                    {
                        // No status write.
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem != null && bundleItem.fileStream == null)
                        {
                            // OURS (review fix): a finished bundle write completes the item, as LoadFinished does when the write
                            // ended before its check. The shipped code moved to SaveManifest, which takes the item as an
                            // InstallRequestItem and failed with a NullReferenceException.
                            stage = RequestStatus.Complete;
                            continue;
                        }

                        return false;
                    }

                    case RequestStatus.WaitForReloadShaders:
                    {
                        requestItem.status = RequestStatus.WaitForReloadShaders;
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem.customInstruction.keepWaiting)
                        {
                            return false;
                        }

                        ActivateAll(bundleItem.cache);
                        stage = RequestStatus.LoadFinished;
                        continue;
                    }

                    case RequestStatus.LoadAssetBundle:
                    {
                        requestItem.status = RequestStatus.LoadAssetBundle;
                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;

                        UnityEngine.AssetBundleCreateRequest createRequest = bundleItem.createRequest;
                        if (createRequest != null)
                        {
                            if (!createRequest.isDone)
                            {
                                return false;
                            }

                            AssetBundleCache entry = bundleItem.cache;
                            UnityEngine.AssetBundle loaded = createRequest.assetBundle;

                            // Ours: a file of the prepared game that is missing or damaged. What follows would throw in every frame; the
                            // request waits instead, under the page that says so (PcBrokenGame).
                            if (loaded == null && global::PcPlatform.PcBrokenGame.Stops(
                                cachePath.CombinePath(entry.record.projectName + "/").CombinePath(bundleItem.uri)))
                            {
                                return false;
                            }

                            entry.assetBundle = loaded;

                            // Ours: announce the bundle (atlas index, bundle log) before isLoaded is set.
                            global::PcPlatform.PcAtlas.OnBundleLoaded(loaded);
                            global::PcPlatform.PcBundleLog.Loaded(entry.record.assetBundleName);

                            entry.isLoaded = true;

                            // Ours: a bundle that came back null is named once per uri for the whole run.
                            if (entry.assetBundle == null && _reportedMissingBundles.Add(bundleItem.uri))
                            {
                                UnityEngine.Debug.LogError("[Lustre] AssetBundle could not be loaded: "
                                    + entry.record.projectName + "/" + bundleItem.uri);
                            }
                        }
                        else if (StartupSettings.assetBundleTarget != AssetBundleTarget.AssetDatabase
                            || !bundleItem.cache.record.projectName.IsNullOrEmpty())
                        {
                            string uri = bundleItem.uri;
                            AssetBundleRecord record = bundleItem.cache.record;

                            string path = cachePath.CombinePath(record.projectName + "/");

                            if (UnityEngine.Application.isEditor)
                            {
                                string[] editorBundles = StartupSettings.assetBundlesForEditor;
                                for (int i = 0; i < editorBundles.Length; i++)
                                {
                                    if (editorBundles[i] == uri)
                                    {
                                        path = editorPath;
                                        UnityEngine.Debug.Log(path.CombinePath(uri));
                                        break;
                                    }
                                }
                            }

                            path = path.CombinePath(_cacheEnabled ? record.hash.ToString() : uri);

                            if (_cacheEnabled && !System.IO.File.Exists(path))
                            {
                                UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(443) + path);
                                bundleItem.status = RequestStatus.FileNotFound;
                                return false;
                            }

                            byte[] buffer;
                            if (AssetBundleMemory.GetBuffer(uri, out buffer))
                            {
                                UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(444) + uri);
                                bundleItem.createRequest = UnityEngine.AssetBundle.LoadFromMemoryAsync(buffer);
                            }
                            else
                            {
                                // Ours: count the file open and open through the mod layers (checks/logs above use path).
                                global::PcPlatform.PcTest.BundleLoads++;
                                bundleItem.createRequest = global::PcPlatform.PcBundles.LoadAsync(global::PcPlatform.PcMods.Resolve(path));
                            }

                            if (bundleItem.createRequest == null)
                            {
                                UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(414) + uri);
                            }

                            return false;
                        }

                        stage = bundleItem.loadAllAssets ? RequestStatus.LoadAsset : RequestStatus.LoadFinished;
                        continue;
                    }

                    case RequestStatus.LoadAsset:
                    {
                        requestItem.status = RequestStatus.LoadAsset;

                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem != null)
                        {
                            AssetBundleCache entry = bundleItem.cache;
                            string uri = bundleItem.uri;

                            // Editor simulation.
                            if (StartupSettings.assetBundleTarget == AssetBundleTarget.AssetDatabase
                                && entry.record.projectName.IsNullOrEmpty())
                            {
                                IUnityEditorProxy proxy = Sequencer.editorProxy;
                                string[] paths = proxy.GetAssetPathsFromAssetBundle(uri);
                                if (paths.Length == 0)
                                {
                                    UnityEngine.Debug.LogError(global::PcPlatform.PcGameText.Lit(443) + uri);
                                    bundleItem.status = RequestStatus.FileNotFound;
                                }

                                for (int i = 0; i < paths.Length; i++)
                                {
                                    UnityEngine.Object current = entry.loadedAssets[i];
                                    if (current == null)
                                    {
                                        UnityEngine.Object asset = proxy.LoadMainAssetAtPath(paths[i]);
                                        entry.loadedAssets[i] = asset;
                                        proxy.ReloadVariantAssets(asset, bundleItem.variants);
                                    }
                                    else if (current == _waitObject)
                                    {
                                        return false;
                                    }
                                }

                                ActivateAll(entry);
                                stage = RequestStatus.LoadFinished;
                                continue;
                            }

                            UnityEngine.AsyncOperation assetRequest = bundleItem.assetRequest;
                            if (assetRequest != null)
                            {
                                if (!assetRequest.isDone)
                                {
                                    return false;
                                }

                                UnityEngine.Object[] allAssets = (assetRequest as UnityEngine.AssetBundleRequest).allAssets;
                                entry.loadedAssets = allAssets;

                                if (UnityEngine.Application.isEditor)
                                {
                                    IUnityEditorProxy proxy = Sequencer.editorProxy;
                                    for (int i = 0; i < allAssets.Length; i++)
                                    {
                                        proxy.ReloadEditorShaders(allAssets[i]);
                                    }
                                }

                                ActivateAll(entry);
                                stage = RequestStatus.LoadFinished;
                                continue;
                            }

                            if (!entry.canLoadAsset)
                            {
                                return false;
                            }

                            if (entry.allLoaded)
                            {
                                ActivateAll(entry);
                                stage = RequestStatus.LoadFinished;
                                continue;
                            }

                            bundleItem.assetRequest = entry.assetBundle.LoadAllAssetsAsync();
                            UnityEngine.Debug.Log(TimedLine(global::PcPlatform.PcGameText.Lit(445), uri));
                            return false;
                        }

                        AssetRequestItem assetItem = requestItem as AssetRequestItem;
                        if (assetItem != null)
                        {
                            string uri = assetItem.uri;
                            string bundleName = assetItem.assetBundleName;

                            UnityEngine.AsyncOperation resourceRequest = assetItem.resourceRequest;
                            if (resourceRequest != null)
                            {
                                if (!resourceRequest.isDone)
                                {
                                    return false;
                                }

                                if (!SceneDatabase.Contains(uri))
                                {
                                    // OURS (review fix): the finished load replaces the "loading" marker (_waitObject) it left in its
                                    // bundle's loadedAssets (LoadAsset step B6) with the asset, or null when it failed - a later request
                                    // for the same asset otherwise waits on the marker for good
                                    UnityEngine.Object loaded;
                                    if (resourceRequest is UnityEngine.AssetBundleRequest loadedRequest)
                                    {
                                        loaded = loadedRequest.asset;
                                    }
                                    else if (resourceRequest is UnityEngine.ResourceRequest loadedResource)
                                    {
                                        loaded = loadedResource.asset;
                                    }
                                    else
                                    {
                                        loaded = null;
                                    }

                                    AssetBundleCache owner = bundleName.IsNullOrEmpty() ? null : AssetBundleCache.Get(bundleName, true);
                                    if (owner != null && owner.record != null && owner.record.assetPaths != null && owner.loadedAssets != null)
                                    {
                                        int at = System.Array.IndexOf<string>(owner.record.assetPaths, uri);
                                        if (at >= 0 && at < owner.loadedAssets.Length && owner.loadedAssets[at] == _waitObject)
                                        {
                                            owner.loadedAssets[at] = loaded;
                                        }
                                    }
                                }

                                if (!SceneDatabase.Contains(uri) && callback != null)
                                {
                                    UnityEngine.Object asset;
                                    if (resourceRequest is UnityEngine.AssetBundleRequest bundleRequest)
                                    {
                                        asset = bundleRequest.asset;
                                    }
                                    else if (resourceRequest is UnityEngine.ResourceRequest resourcesRequest)
                                    {
                                        asset = resourcesRequest.asset;
                                    }
                                    else
                                    {
                                        asset = null;
                                    }

                                    if (UnityEngine.Application.isEditor)
                                    {
                                        Sequencer.editorProxy.ReloadEditorShaders(asset);
                                    }

                                    // A null asset fails reading its name (shipped).
                                    callback.Invoke(RequestEventType.Activated, asset.name, asset);
                                }

                                stage = RequestStatus.LoadFinished;
                                continue;
                            }

                            AssetBundleCache entry = null;
                            if (!bundleName.IsNullOrEmpty())
                            {
                                entry = AssetBundleCache.Get(bundleName, true);
                                if (entry == null || !entry.canLoadAsset)
                                {
                                    return false;
                                }
                            }

                            if (SceneDatabase.Contains(uri))
                            {
                                if (StartupSettings.assetBundleTarget == AssetBundleTarget.AssetDatabase
                                    && bundleName != null
                                    && GetAssetBundleRecord(assetItem.manifest, bundleName) != null)
                                {
                                    assetItem.resourceRequest = Sequencer.editorProxy.LoadLevelAdditiveAsyncInPlayMode(uri);
                                }
                                else
                                {
                                    assetItem.resourceRequest = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(uri, UnityEngine.SceneManagement.LoadSceneMode.Additive);
                                }

                                return false;
                            }

                            if (entry == null)
                            {
                                assetItem.resourceRequest = UnityEngine.Resources.LoadAsync(uri);
                                return false;
                            }

                            int index = System.Array.IndexOf<string>(entry.record.assetPaths, uri);
                            if (index == -1)
                            {
                                UnityEngine.Debug.LogWarning(global::PcPlatform.PcGameText.Lit(446) + uri);
                            }
                            else
                            {
                                UnityEngine.Object cached = entry.loadedAssets[index];
                                if (cached != null)
                                {
                                    if (cached == _waitObject)
                                    {
                                        return false;
                                    }

                                    if (callback != null)
                                    {
                                        callback.Invoke(RequestEventType.Activated, cached.name, cached);
                                    }

                                    stage = RequestStatus.LoadFinished;
                                    continue;
                                }
                            }

                            if (assetItem.manifest != null)
                            {
                                if (!entry.canLoadAsset)
                                {
                                    return false;
                                }

                                UnityEngine.AssetBundle bundle = entry.assetBundle;
                                if (entry.record.assetPaths.Length == 1)
                                {
                                    assetItem.resourceRequest = bundle.LoadAllAssetsAsync();
                                }
                                else
                                {
                                    assetItem.resourceRequest = bundle.LoadAssetAsync(uri);
                                }

                                // OURS (review fix): an asset its bundle's record does not list (index -1, warned above) gets no
                                // marker - the shipped store threw IndexOutOfRangeException here after the load had started
                                if (index >= 0)
                                {
                                    entry.loadedAssets[index] = _waitObject;
                                }
                                return false;
                            }

                            UnityEngine.Object mainAsset = Sequencer.editorProxy.LoadMainAssetAtPath(uri);
                            if (callback != null)
                            {
                                callback.Invoke(RequestEventType.Activated, mainAsset.name, mainAsset);
                            }

                            stage = RequestStatus.LoadFinished;
                            continue;
                        }

                        return false;
                    }

                    case RequestStatus.LoadFinished:
                    {
                        requestItem.status = RequestStatus.LoadFinished;

                        AssetBundleRequestItem bundleItem = requestItem as AssetBundleRequestItem;
                        if (bundleItem != null)
                        {
                            string uri = bundleItem.uri;
                            UnityEngine.Debug.Log(TimedLine(global::PcPlatform.PcGameText.Lit(447), uri));
                            if (callback != null)
                            {
                                callback.Invoke(RequestEventType.Cached, uri, bundleItem.cache.assetBundle);
                            }

                            if (bundleItem.fileStream == null)
                            {
                                stage = RequestStatus.Complete;
                                continue;
                            }

                            // As WaitForCacheWriting does; the status stays LoadFinished.
                            stage = RequestStatus.WaitForCacheWriting;
                            continue;
                        }

                        AssetRequestItem assetItem = requestItem as AssetRequestItem;
                        if (assetItem != null)
                        {
                            string bundleName = assetItem.assetBundleName;
                            if (!bundleName.IsNullOrEmpty())
                            {
                                AssetBundleCache.ReleaseFromAssetBundleName(bundleName, false);
                            }
                        }

                        stage = RequestStatus.Complete;
                        continue;
                    }

                    case RequestStatus.Complete:
                    {
                        requestItem.status = RequestStatus.Complete;
                        return true;
                    }

                    default:
                        // None, HttpError, NetworkError, FileNotFound and unknown values.
                        return false;
                }
            }
        }
    }
}
