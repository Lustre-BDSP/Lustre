#if !SWITCH
// PC platform layer: battle-local Terastallization rules.
using System.Collections.Generic;

namespace NatDex
{
    // Own one per battle. Party IDs survive switching, field slots do not.
    // Native type 18 is the engine's null sentinel. Stellar must never
    // index the native type chart or replace the defender's original types.
    internal sealed class TeraBattle
    {
        internal const int Stellar = 19;
        internal const int Neutral = 4096;
        readonly Dictionary<int, Form> active = new();
        readonly HashSet<int> spent = new();

        internal static bool Standard(int type) => (uint)type < 18;

        // The option's values as fixed numbers, the ones a team battle sends: 0 off, 1 the primary type, 2 to 19 one type
        // for all, 20 Stellar, 21 each Pokemon's own (TeraTypes). They do not follow the order of the list in the options.
        internal const int OwnType = 21, LastChoice = OwnType;
        internal static int Number(int place) => place<=0 ? 0 : place==1 ? OwnType : place-1;
        internal static int PreviewChoice(int primary,int own,int option) =>
            option==OwnType ? own : option==1 && Standard(primary) ? primary : option>=2 && Standard(option-2) ? option-2
                : option==20 ? Stellar : -1;

        internal static int PreviewType(int primary, int secondary, bool competing, bool specialForm) =>
            !competing && !specialForm && Standard(primary) && Standard(secondary) ? primary : -1;

        // Violet changes just the four ordinary masks.
        // Teal, Wellspring, Hearthflame and Cornerstone have fixed types.
        internal static int MaskType(int form) => form switch { 0=>11, 1=>10, 2=>9, 3=>5, _=>-1 };

        // The move list can request these models before the server queues
        // the corresponding form reload. Never advance an active form twice.
        internal static int ActivationForm(int species,int form) => species switch {
            1017 when MaskType(form)>=0 => form+4,
            1024 when form is 0 or 1 => 2,
            _ => -1
        };

        // As in Violet. Mask order
        // differs from ability order. A copied or mismatched ability cannot fire.
        internal static int AspectRank(int form,int ability) => (form,ability) switch {
            (4,301)=>5, (5,303)=>4, (6,302)=>1, (7,304)=>2, _=>0
        };

        // The caller verifies trainer ownership and presence before accepting
        // the command, then mirrors the shared gimmick flag on success.
        internal bool TryStart(int trainer, int partyId, int original1, int original2, int tera,
            bool gimmickUsed, bool stellarTerapagos = false)
        {
            if (trainer < 0 || partyId < 0 || gimmickUsed || spent.Contains(trainer) ||
                active.ContainsKey(partyId) || !Standard(original1) || !Standard(original2) ||
                (!Standard(tera) && tera != Stellar) || (stellarTerapagos && tera != Stellar))
                return false;
            active.Add(partyId, new Form(original1, original2, tera, stellarTerapagos));
            spent.Add(trainer);
            return true;
        }

        internal Form Get(int partyId) => active.TryGetValue(partyId, out var form) ? form : null;
        internal void Faint(int partyId) => active.Remove(partyId);

        internal sealed class Form
        {
            readonly int first, second;
            readonly bool stellarTerapagos;
            uint consumed;
            bool opened;

            // The field actor is rebuilt on switch, but the transformation belongs
            // to the party member. Spend the cut once even on an unanimated turn.
            internal bool TakeOpening()
            {
                if (opened) return false;
                opened=true;
                return true;
            }

            internal readonly int Type;

            internal Form(int first, int second, int type, bool stellarTerapagos)
            {
                this.first = first;
                this.second = second;
                Type = type;
                this.stellarTerapagos = stellarTerapagos;
            }

            internal (int first, int second) Defense =>
                Type == Stellar ? (first, second) : (Type, Type);

            // Return the complete same-type damage factor in the native
            // 12-bit fixed-point representation. Queries, AI previews and
            // the different hits of the same action must be pure.
            internal int AttackRatio(int type, bool adaptability) => AttackRatio(type, adaptability, first, second);

            // The user's own types at the time of the attack (Violet's STAB step reads the battle Pokemon's
            // live types, which Transform and type changes write and Terastallization does not), with
            // Roost and Burn Up applied then (as BDSP's splitTypeCore). Showdown's getTypes(false, true) agrees.
            internal int AttackRatio(int type, bool adaptability, int typeA, int typeB)
            {
                if (!Standard(type) && type != Stellar) return Neutral;
                bool original = typeA == type || typeB == type;
                if (Type == Stellar)
                {
                    bool boosted = stellarTerapagos || (consumed & (1u << type)) == 0;
                    if (original) return boosted ? 8192 : 6144;
                    return boosted ? 4915 : Neutral;
                }
                if (type != Type) return original ? 6144 : Neutral;
                if (original) return adaptability ? 9216 : 8192;
                return adaptability ? 8192 : 6144;
            }

            // The 60-power floor: the Tera type; for Stellar, any typed move whose boost is not yet spent (as AttackRatio).
            internal bool FloorsPower(int type)
            {
                if (Type != Stellar) return type == Type;
                if (!Standard(type) && type != Stellar) return false;
                return stellarTerapagos || (consumed & (1u << type)) == 0;
            }

            // Commit after all targets and hits, never during damage preview. True when this spent a boost.
            internal bool FinishDamagingMove(int type)
            {
                if (Type != Stellar || stellarTerapagos || !(Standard(type) || type == Stellar) || (consumed & (1u << type)) != 0)
                    return false;
                consumed |= 1u << type;
                return true;
            }

            // Stats here already contain stage changes. Ties stay special.
            internal int BlastPower => Type == Stellar ? 100 : 80;
            internal (int type, int power, bool physical, bool lowerBothAttacks) Blast(int attack, int special) =>
                (Type, BlastPower, attack > special, Type == Stellar);

            // Stellar type alone does not turn a copied Starstorm into a spread move.
            // Violet checks Terapagos's actual form at both target and parameter selection.
            internal bool StellarStarstorm(int species,int form) => stellarTerapagos && species==1024 && form==2;
        }
    }
}
#endif
