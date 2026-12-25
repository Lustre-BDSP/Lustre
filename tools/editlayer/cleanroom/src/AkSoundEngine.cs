// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 4). Written from specs/AkSoundEngine.UserHooks.spec.md and
// interface/AkSoundEngine.interface.md only. Host: the AkWwise assembly's global `AkSoundEngine`.
using System.Collections.Generic;
using UnityEngine;

public partial class AkSoundEngine
{
    // The ids the engine has reported as registered (changed only by the two post hooks, on success).
    private static readonly HashSet<ulong> RegisteredGameObjects = new HashSet<ulong>();

    static partial void PreGameObjectAPICallUserHook(GameObject gameObject, ulong id)
    {
        if (RegisteredGameObjects.Contains(id))
            return;
        if (!IsInitialized())
            return;
        AutoRegister(gameObject, id);
    }

    static partial void PostRegisterGameObjUserHook(AKRESULT result, GameObject gameObject, ulong id)
    {
        if (result == AKRESULT.AK_Success)
            RegisteredGameObjects.Add(id);
    }

    static partial void PostUnregisterGameObjUserHook(AKRESULT result, GameObject gameObject, ulong id)
    {
        if (result == AKRESULT.AK_Success)
            RegisteredGameObjects.Remove(id);
    }

    private static void AutoRegister(GameObject gameObject, ulong id)
    {
        // A missing or inactive object: registered for the lifetime of an otherwise unreferenced AutoObject.
        if (gameObject == null || !gameObject.activeInHierarchy)
        {
            new AutoObject(gameObject);
            return;
        }

        // An active object: the AkGameObj component registers it itself.
        if (gameObject.GetComponent<AkGameObj>() == null)
            gameObject.AddComponent<AkGameObj>();
    }

    private class AutoObject
    {
        private readonly GameObject gameObject;

        public AutoObject(GameObject go)
        {
            gameObject = go;
            string name = go != null ? global::PcPlatform.PcGameText.Lit(477) + go.name : global::PcPlatform.PcGameText.Lit(476);
            RegisterGameObj(gameObject, name);
        }

        ~AutoObject()
        {
            UnregisterGameObj(gameObject);
        }
    }
}
