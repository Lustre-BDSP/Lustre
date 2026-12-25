// setup/tests/RetypeShapes.cs: small shapes for graft's retype descriptor (PatchRetype.cs), compiled by test_patch_retype.py.
// Subscribe / Unsubscribe / SubscribeInstance are GameManager.Initialize's shape (`Camera.onPreCull -= / += handler` through a
// getter and setter of a Delegate); the others must be refused.
using System;

namespace Shapes
{
    public delegate void OldCallback(Holder h);
    public delegate int OtherCallback(Holder h);

    public class Holder
    {
        public static Action<Holder> Seen;          // (Action`1 among the module's references, as in the game assembly)
        static Delegate store;
        public static int Calls;
        public static Delegate Get() => store;
        public static void Set(Delegate d) { store = d; }
        static void Handler(Holder h) { Calls++; }
        void InstanceHandler(Holder h) { Calls += 10; }
        static int Count(Holder h) => 1;

        public static void Subscribe()
        {
            OldCallback current = Get() as OldCallback;
            OldCallback added = new OldCallback(Handler);
            Delegate all = Delegate.Combine(current, added);
            OldCallback typed = all as OldCallback;
            if (typed == null && all != null) throw new InvalidCastException();
            Set(all);
        }

        public static void Unsubscribe()
        {
            Delegate current = Get();
            OldCallback removed = new OldCallback(Handler);
            Delegate left = Delegate.Remove(current, removed);
            OldCallback typed = (OldCallback)left;
            Set(typed);
        }

        public void SubscribeInstance()
        {
            OldCallback added = new OldCallback(InstanceHandler);
            Set(Delegate.Combine(Get(), added));
        }

        public static void CallsInvoke() { OldCallback h = new OldCallback(Handler); h(null); }      // refused: Old's Invoke
        public static OldCallback Returns() => new OldCallback(Handler);                            // refused: the method's signature
        public static void InArray() { OldCallback[] a = new OldCallback[1]; a[0] = new OldCallback(Handler); Set(a[0]); }   // refused
        public static void Nothing() { Set(null); }                                                // refused: nothing names Old
        public static void MakesOther() { Set(new OtherCallback(Count)); }                         // refused: Count returns int
    }
}
