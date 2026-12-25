// Clean-room implementation of Dpr.Battle.View.VectorHash<TKey, TElement>.AddVector(TKey, HashSet<TElement>), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.Battle.View
{
    public partial class VectorHash<TKey, TElement>
    {
        /// <summary>Merges <paramref name="elements"/> into the set under <paramref name="key"/>, or stores that set itself.</summary>
        public void AddVector(TKey key, System.Collections.Generic.HashSet<TElement> elements)
        {
            // A null key throws the dictionary's ArgumentNullException here.
            if (_elements.TryGetValue(key, out System.Collections.Generic.HashSet<TElement> stored))
            {
                // Same stored instance; duplicates ignored; a null 'elements' throws NullReferenceException.
                foreach (TElement element in elements)
                {
                    stored.Add(element);
                }
            }
            else
            {
                // The given set object itself (no copy; null is stored as is).
                _elements.Add(key, elements);
            }
        }
    }
}
