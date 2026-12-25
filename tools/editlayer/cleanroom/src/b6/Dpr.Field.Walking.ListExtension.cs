// Clean-room implementation of three Dpr.Field.Walking.ListExtension members, written only from
// the clean-room batch 6 spec,
// the clean-room batch 6 spec,
// the clean-room batch 6 spec and
// its interface.
// GetRandomofMaxpriority: its two lambdas (<>c__0<T>.<GetRandomofMaxpriority>b__0_0 and
// <>c__DisplayClass0_0<T>.<GetRandomofMaxpriority>b__1) are ordinary lambdas here.
// FindMin_b__0 / FindMax_b__0 are the named forms of the predicate lambdas <>c__DisplayClass4_0`2.<FindMin>b__0 and
// <>c__DisplayClass5_0`2.<FindMax>b__0; the captured host parameters self / selector are passed explicitly. The existing
// hosts use them as self.First(c => FindMin_b__0(self, selector, c)) / self.First(c => FindMax_b__0(self, selector, c)).

using System.Collections.Generic;
using System.Linq;

namespace Dpr.Field.Walking
{
    public static partial class ListExtension
    {
        /// <summary>Weighted random pick among the actions with the highest priority (null for an empty list).</summary>
        public static T GetRandomofMaxpriority<T>(this List<T> list) where T : ActionModel
        {
            if (list.Count == 0)
            {
                return null;
            }

            // Float-selector Max.
            float maxPriority = list.Max(x => x.priority);

            // Exact float equality, list order.
            List<T> found = list.FindAll(x => x.priority == maxPriority);

            // 4. + 5.
            return (T)global::Dpr.SubContents.RandomWithWeight.Lotto<ActionModel>(found);
        }

        /// <summary>
        /// Named form of the FindMin predicate &lt;FindMin&gt;b__0: key of c (one selector call) Equals (object overload) the
        /// minimum key of the whole sequence, recomputed with Enumerable.Min&lt;TSource, TResult&gt; on every call (shipped).
        /// </summary>
        private static bool FindMin_b__0<TSource, TResult>(IEnumerable<TSource> self, System.Func<TSource, TResult> selector, TSource c)
        {
            TResult key = selector(c);

            // Afresh every call.
            TResult min = Enumerable.Min<TSource, TResult>(self, selector);

            // Virtual object-parameter Equals (null reference key -> NullReferenceException).
            return key.Equals((object)min);
        }

        /// <summary>
        /// Named form of the FindMax predicate &lt;FindMax&gt;b__0: key of c (one selector call) Equals (object overload) the
        /// maximum key of the whole sequence, recomputed with Enumerable.Max&lt;TSource, TResult&gt; on every call (shipped).
        /// </summary>
        private static bool FindMax_b__0<TSource, TResult>(IEnumerable<TSource> self, System.Func<TSource, TResult> selector, TSource c)
        {
            TResult key = selector(c);

            // Afresh every call.
            TResult max = Enumerable.Max<TSource, TResult>(self, selector);

            // Virtual object-parameter Equals (null reference key -> NullReferenceException).
            return key.Equals((object)max);
        }
    }
}
