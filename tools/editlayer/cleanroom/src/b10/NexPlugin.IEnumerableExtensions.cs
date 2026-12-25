namespace NexPlugin
{
    internal static partial class IEnumerableExtensions
    {
        /// <summary>The items' texts with ", " between them, for log output. A null item counts as an empty text.</summary>
        public static string JoinString<T>(this global::System.Collections.Generic.IEnumerable<T> values)
        {
            // Joined as strings: string.Join with T itself may be missing in players compiled ahead of time.
            var texts = new global::System.Collections.Generic.List<string>();
            foreach (T value in values)
            {
                texts.Add(value?.ToString());
            }

            return string.Join(", ", texts);
        }
    }
}
