// PC platform layer: the original knockout-triggered Battle Bond.
#if !SWITCH
using Dpr.Battle.Logic;
using PcPlatform;
using Pml;
using Pml.PokePara;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;

namespace Mega
{
    public static class BattleBond
    {
        static readonly EventHandlerTable[] events = {
            new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L2, Knockout),
            new EventHandlerTable(EventID.WAZA_HIT_COUNT, Hits),
            new EventHandlerTable(EventID.WAZA_POWER_BASE, Power)
        };

        public static EventHandlerTable[] Handlers(ref EventPriority priority) => events;

        static BTL_POKEPARAM Attacker(in EventHandlerArgs args, byte id, int form)
        {
            if (!MegaOptions.Mega || Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != id) return null;
            var p = Common.GetPokeParam(args,id);
            return p != null && p.GetMonsNo() == 658 && p.GetFormNo() == form && !p.HENSIN_Check() ? p : null;
        }

        static void Knockout(in EventHandlerArgs args, byte id)
        {
            // L2 fires once after all hits. The permanent flag survives switching
            // and a Revive, even when fainting has restored the bonded base.
            // Departure: Ultra Sun's handler has no fainted-attacker test, so for a Greninja knocked out in the
            // same hit (Rocky Helmet, Rough Skin) it still queues the bond line, the form change and the once-only mark. Here a
            // fainted Greninja gets nothing and keeps its change.
            var p = Attacker(args,id,1);
            const BTL_POKEPARAM.PermFlag done = BTL_POKEPARAM.PermFlag.PERMFLAG_KIZUNAHENGE_DONE;
            if (p == null || p.IsDead() || p.PERMFLAG_Get(done) || Common.CheckShowDown(args)
                || Common.GetKillCount(args,id) == 0) return;

            var message = new Section_FromEvent_Message.Description { pokeID = id };
            message.message.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.Kizunahenge);
            message.message.AddArg(id);
            Common.Message(args,message);
            var change = new Section_FromEvent_FormChange.Description {
                pokeID = id, formNo = 2, isDontResetFormByOut = true,
                isDisplayTokuseiWindow = true, isDisplayChangeEffect = true
            };
            change.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET,BTL_STRID_SET.Kizunahenge2);
            change.successMessage.AddArg(id);
            Common.FormChange(args,change);
            var mark = new Section_FromEvent_SetPermFlag.Description { pokeID=id, flag=done };
            Common.SetPermFlag(args,mark);
            PcTest.Probe("bond_change");
        }

        static bool Shuriken(in EventHandlerArgs args, byte id) =>
            Common.GetEventVar(args,EventVar.Label.WAZAID) == 594 && Attacker(args,id,2) != null;

        static void Hits(in EventHandlerArgs args, byte id)
        {
            if (!Shuriken(args,id)) return;
            Common.RewriteEventVar(args,EventVar.Label.HITCOUNT,3);
            PcTest.Probe("bond_hits");
        }

        static void Power(in EventHandlerArgs args, byte id)
        {
            if (!Shuriken(args,id)) return;
            Common.RewriteEventVar(args,EventVar.Label.WAZA_POWER,20);
            PcTest.Probe("bond_power");
        }
    }

    public static class BondEncounter
    {
        // Zero is an old or new save. A positive day is the last attempt.
        // A capture permanently retires this encounter, independently of trades.
        public static int LastDay { get; private set; }
        static bool pending;
        public static void Load(int value) { LastDay = value; pending = false; }

        internal static bool Appears(int day, int trainer, int hour)
        {
            // (a last day ahead of today: the game's own clock was on then, whose days are shorter)
            if (day == LastDay || LastDay < 0 || hour >= 4 && hour < 20) return false;
            // An independent deterministic roll prevents reloads from rerolling
            // the encounter and never touches the field or battle RNG streams.
            uint x = unchecked((uint)trainer + (uint)day * 0x9e3779b9u);
            x = unchecked((x ^ x >> 16) * 0x7feb352du);
            x = unchecked((x ^ x >> 15) * 0x846ca68bu);
            return (x ^ x >> 16) % 7 == 0;
        }

        internal static int Today()
        {
            if (PlayerWork.zoneID != ZoneID.W226 || pending || LastDay < 0 ||
                !MegaOptions.Mega || !PcGameOptions.On("mega.bond") || Udpr.Multiplayer.MpSession.InSession)
                return 0;
            var now = PcTest.BondTime ?? PcGameClock.Now;
            int day = (int)(now.Date.Ticks / System.TimeSpan.TicksPerDay);
            if (!Appears(day,PlayerWork.playerID,now.Hour) || MegaTable.KeyStoneItem == 0 ||
                !MegaTable.PlayerHasKeyStone()) return 0;
            return day;
        }

        internal static PokemonParam Create(int day)
        {
            // Keep the same individual when leaving and returning to the route.
            // Let the regular personality roll decide shininess.
            return new PokemonParam(new InitialSpec {
                monsno = (MonsNo)658, formno = 1, level = 36, sex = (ushort)Sex.MALE,
                id = (uint)PlayerWork.playerID, rareRnd = InitialSpec.INIT_SPEC_RARE_RANDOM,
                isRandomSeedEnable = true, randomSeed = ((ulong)(uint)day << 32) | (uint)PlayerWork.playerID
            });
        }

        internal static void Start(FieldManager fm, int day, PokemonParam p)
        {
            var party = new PokeParty();
            if (!party.AddMember(p)) return;
            LastDay = day;
            pending = true;
            fm.EventWildBattle(party,false,true,false,false);
            PcTest.Probe("bond_encounter");
        }

        public static void End(BtlResult result)
        {
            if (pending && result == BtlResult.BTL_RESULT_CAPTURE) LastDay = -1;
            pending = false;
        }
    }
}
#endif
