// Clean-room implementation of SmartPoint.Components.PlayerPrefsProvider<T>.Clear(), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.Components
{
    public abstract partial class PlayerPrefsProvider<T> where T : new()
    {
        /// <summary>Replaces the singleton by a fresh default instance, initialises it and saves it synchronously.</summary>
        public static void Clear()
        {
            // Unconditional; the `instance` property (lazy creation) is not used.
            _instance = new T();

            // A T not derived from PlayerPrefsProvider<T> gives null here and throws (shipped); Save is then not reached.
            (_instance as global::SmartPoint.Components.PlayerPrefsProvider<T>).Initialization();

            Save(false);
        }
    }
}
