#if !SWITCH
// Multiplayer security, rule 1 (docs/MULTIPLAYER_SECURITY.md): nothing listens unless the player asks for it. Netcode for
// Entities (Netcode for GameObjects 3.0's dependency) would make client / server ECS worlds at start-up and listen on UDP
// ClientServerBootstrap.AutoConnectPort (default 7979) on every machine: zeroed at the first start-up hook, before any world.
// (In Unity 7 its bootstrap runs in the engine's EntitiesSystemsScope: the scene override, NetcodeConfig.Global and
// UNITY_DISABLE_AUTOMATIC_SYSTEM_BOOTSTRAP do not stop it - checked in a test.)
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class NoAutoListen
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Off()
        {
            Unity.Netcode.ClientServerBootstrap.AutoConnectPort = 0;
        }

        // Netcode for Entities' GameObject physics layer (GameObjectPhysicsRunModeSystem) switches Physics.simulationMode to Script
        // in its client / server worlds and steps the physics scene only in its own prediction loop - which this game never
        // runs: the engine stopped stepping physics and colliders moved at runtime were never synced (the Underground's dig spots
        // stayed at their spawn place, so A at a sparkling wall did nothing; found 2026-11-23). The game's physics is its own
        // (the shipped settings: auto-simulation on): Netcode's run mode is set to UserControlled (its documented "the user steps
        // physics" mode, which also hands the simulation mode back). After AfterAssembliesLoaded (NetcodeConfig.Global is found
        // there) and before any scene / world update.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PhysicsOurs()
        {
            var cfg = Unity.Netcode.NetcodeConfig.Global;
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<Unity.Netcode.NetcodeConfig>();
                cfg.hideFlags = HideFlags.HideAndDontSave;
                var prop = typeof(Unity.Netcode.NetcodeConfig).GetProperty("Global", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                prop?.GetSetMethod(true)?.Invoke(null, new object[] { cfg });
            }
            cfg.PhysicsRunMode = Unity.Netcode.PhysicGroupRunMode.UserControlled;
            if (Physics.simulationMode == SimulationMode.Script) Physics.simulationMode = SimulationMode.FixedUpdate;
            UnityEngine.Debug.Log("[NoAutoListen] Netcode physics run mode: " + cfg.PhysicsRunMode + " (the game steps physics: " + Physics.simulationMode + ")");
        }
    }
}
#endif
