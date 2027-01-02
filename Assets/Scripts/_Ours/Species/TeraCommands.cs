// PC platform layer: opt-in offline battle preview for Terastallization.
#if !SWITCH
using System;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Mega;
using Dpr.Battle.View.Systems;
using PcPlatform;
using State = BattlePokemonEntity.AnimationState;
using Pml;
using Pml.WazaData;

namespace NatDex
{
    public static class TeraCommands
    {
        // A scripted harness can also force a type (19 = Stellar) to audit a particular bank.
        static readonly int Selected = int.TryParse(Environment.GetEnvironmentVariable("LUSTRE_TEST_TERA_TYPE"),
            out int type) && (TeraBattle.Standard(type) || type == TeraBattle.Stellar)
            && Array.IndexOf(Environment.GetCommandLineArgs(), "-pcinput") >= 0 ? type : -1;
        // Ogerpon Terastallizes only into its mask's type with forms 4-7. Terapagos always
        // Terastallizes as Stellar and turns into its Stellar Form (form 2), as in Violet.
        const int Ogerpon = 1017, Terapagos = 1024, StarstormMove = 906;
        const BTL_POKEPARAM.PermFlag Active = (BTL_POKEPARAM.PermFlag)6;
        /// <summary>A wild one's crystal is broken (TeraWildBattle): it has its own types again. The game has no command that takes a permanent flag back.</summary>
        internal const BTL_POKEPARAM.PermFlag Broken = (BTL_POKEPARAM.PermFlag)5;
        static readonly ConditionalWeakTable<MainModule, TeraBattle> battles = new();
        static readonly ConditionalWeakTable<BTL_POKEPARAM, TeraBattle.Form> forms = new();

        static int Chosen(BTL_POKEPARAM user,int option) => TeraBattle.PreviewChoice(user.GetOriginalPokeType1(),
            option==TeraBattle.OwnType ? TeraTypes.Of(user.GetSrcData()) : -1,option);

        // A team battle (MpTeam): everybody's choice came with their side, so every machine answers alike. The foes do not use it.
        static bool Team => Udpr.Multiplayer.MpTeamBattle.InBattle;
        static int TeamChoice(BTL_POKEPARAM user) => Udpr.Multiplayer.MpTeamBattle.TeraOf(MainModule.PokeIDtoClientID(user.GetID()));
        static bool TeamMay(BTL_POKEPARAM user) => Team && Udpr.Multiplayer.MpTeamBattle.Tera && TeamChoice(user)>0 && Choice(user)>=0;

        /// <summary>This player's setting, for MpTeamSide.</summary>
        internal static byte OwnChoice => (byte)TeraBattle.Number(PcGameOptions.EffectiveIndex(PcGameOptions.TeraKey));

        /// <summary>This game can show every type's crown and scene, and Ogerpon's masks if it has Ogerpon.</summary>
        internal static bool FilesComplete()
        {
            for (int type=0;type<=TeraBattle.Stellar;type++)
                if ((TeraBattle.Standard(type) || type==TeraBattle.Stellar) && !PcMegaSequence.HasTeraMedia(type)) return false;
            if (Pml.Personal.PersonalSystem.CheckPokeExist((MonsNo)Ogerpon,0))
                for (int form=0;form<4;form++) if (!HasMask(form)) return false;
            return true;
        }

        /// <summary>The type this Pokemon would take.</summary>
        internal static int Choice(BTL_POKEPARAM user) => user.GetMonsNo() switch {
            Ogerpon=>TeraBattle.MaskType(user.GetFormNo()),
            Terapagos=>TeraBattle.Stellar,
            _ when Opponent(user)=>TrainerType(user.GetSrcData()),
            _ when Team=>Chosen(user,TeamChoice(user)),
            _=>Selected>=0 ? Selected : Chosen(user,OwnChoice)
        };

        // An older NatDex overlay has no active-mask personal records or joints.
        static bool HasMask(BTL_POKEPARAM user) => HasMask(user.GetFormNo());
        static bool HasMask(int form)
        {
            return PcMegaSequence.HasTeraMaskMedia(TeraBattle.MaskType(form)) &&
                PcMods.ModFilePath($"NatDex/Models/{Ogerpon}_{form+4}.ref")!=null &&
                PcMods.ModFilePath($"NatDex/Moves/Locators/{Ogerpon}_{form+4}.trskl")!=null;
        }

        // The Violet import supplies Tera independently of MegaTable, and its option of the other two. The shared move-list and
        // GStart paths must never accept this preview over a link, but in a team battle. In a raid (RaidBattle) by the same option.
        internal static bool Enabled(MainModule main) =>
            main!=null && Team ? Udpr.Multiplayer.MpTeamBattle.Tera : main!=null && main.GetCommMode()==BtlCommMode.BTL_COMM_NONE &&
            (main.GetRule()==BtlRule.BTL_RULE_SINGLE || RaidBattle.Is(main)) && !Udpr.Multiplayer.MpSession.InSession &&
            (Selected>=0 || PcGameOptions.On(PcGameOptions.TeraKey));

        /// <summary>A raid that starts now is one with Terastallization.</summary>
        internal static bool RaidOn => !Udpr.Multiplayer.MpSession.InSession && (Selected>=0 || PcGameOptions.On(PcGameOptions.TeraKey));

        /// <summary>The type a raid's boss is Terastallized into: its own type it has the strongest move of. -1: the import has no crystal of it, the boss
        /// stays an ordinary one.</summary>
        internal static int BossType(Pml.PokePara.PokemonParam boss)
        {
            int type=OwnType(boss);
            return TeraBattle.Standard(type) && PcMegaSequence.HasTeraMedia(type) ? type : -1;
        }

        /// <summary>In a raid: this Pokemon is Terastallized or still can be, now or once its charge is full.</summary>
        internal static bool RaidCan(MainModule main, POKECON party, BTL_POKEPARAM user) =>
            IsTerastallized(user) && !user.IsDead() && ActiveType(user)>=0 || May(main,user) && Free(main,party,user);

        /// <summary>The option for opponents (Mega.TrainerGimmicks chooses who and when).</summary>
        internal static bool Trainers => PcGameOptions.On(PcGameOptions.TeraKey) && PcGameOptions.On("tera.trainers");

        // (in a raid: the computer partners; in a team battle nobody)
        static bool Opponent(BTL_POKEPARAM user) => MainModule.PokeIDtoClientID(user.GetID()) is var client
            && (RaidBattle.Boss!=null ? client>=RaidBattle.People && client<RaidSpec.Places : client==(byte)BTL_CLIENT_ID.BTL_CLIENT_ENEMY1 && !Team);

        /// <summary>The type a trainer's Pokemon takes: its first or second one, whichever it has the stronger move of. -1: it cannot
        /// (no media of that type, a species with a Tera form of its own, or an item of another gimmick).</summary>
        internal static int TrainerType(Pml.PokePara.PokemonParam user)
        {
            if (user==null || (int)user.GetMonsNo() is Ogerpon or Terapagos || !MegaOptions.MultiGimmick && MegaTable.IsGimmickItem(user.GetItem()))
                return -1;
            int type=OwnType(user);
            return TeraBattle.Standard(type) && PcMegaSequence.HasTeraMedia(type) ? type : -1;
        }

        static int OwnType(Pml.PokePara.PokemonParam user)
        {
            int best=0, type=(int)user.GetType1();
            for (byte i=0;i<user.GetWazaCount();i++)
            {
                var move=user.GetWazaNo(i);
                if (move==Pml.WazaNo.NULL || !WAZADATA.IsDamage(move)) continue;
                int own=WAZADATA.GetType(move), power=(int)WAZADATA.GetPower(move);
                if ((own==(int)user.GetType1() || own==(int)user.GetType2()) && power>best) { best=power; type=own; }
            }
            return type;
        }

        /// <summary>This opponent may Terastallize: its trainer's choice, in a trainer battle on this machine.</summary>
        internal static bool Trainer(MainModule main, BTL_POKEPARAM user) =>
            user!=null && (!Team || RaidBattle.Is(main)) && Enabled(main) && (RaidBattle.Is(main)
                ? MainModule.PokeIDtoClientID(user.GetID()) is var client && (client>=RaidBattle.People ? RaidGimmicks.Terastallizes(client) : Udpr.Multiplayer.MpTeamBattle.HasLeft(client) && TeamMay(user))
                : Trainers && main.GetCompetitor()==BtlCompetitor.BTL_COMPETITOR_TRAINER && TrainerGimmicks.Terastallizes(main,user)) && Choice(user)>=0;

        /// <summary>Either side's: the player's own Pokemon (Local) or a trainer's.</summary>
        internal static bool May(MainModule main, BTL_POKEPARAM user) => Local(main,user) || Trainer(main,user) || user!=null && main!=null && TeamMay(user);

        public static bool Local(MainModule main, BTL_POKEPARAM user)
        {
            if (user==null || !Enabled(main) || MainModule.PokeIDtoClientID(user.GetID())!=main.GetPlayerClientID())
                return false;
            if (Team && !TeamMay(user)) return false;
            // In multi-gimmick battles the option goes once this trainer has
            // spent Tera, even if the active Pokemon is not the one that did.
            var party=main.m_battleEnvForClient?.m_pokecon;
            if (MegaOptions.MultiGimmick && TeraUsed(party,main.GetPlayerClientID())) return false;
            if (user.GetMonsNo()==Ogerpon && !HasMask(user)) return false;
            // Preserve the existing logic-only harness for Mega imports. Without a table even
            // the scripted type override needs the corresponding Violet media.
            if (Selected>=0 && !Team) return MegaTable.Present || PcMegaSequence.HasTeraMedia(Choice(user));
            int type=TeraBattle.PreviewType(user.GetOriginalPokeType1(),user.GetOriginalPokeType2(),
                OtherGimmick(main,party,user),false);
            if (type<0) return false;
            return PcPlatform.PcMegaSequence.HasTeraMedia(Choice(user));
        }

        // Where a battler of the own side stands, and the foe a scene shows it with: the first one, unless only the second is left.
        static BtlvPos At(BattleViewSystem view,BTL_POKEPARAM user) =>
            Team && view.GetBattlePokeParam(BtlvPos.BTL_VPOS_NEAR_2)?.GetID()==user.GetID() ? BtlvPos.BTL_VPOS_NEAR_2 : BtlvPos.BTL_VPOS_NEAR_1;
        static BtlvPos Facing(BattleViewSystem view,BtlvPos position)
        {
            bool own=view.IsPlayerSide(position);
            var first=own ? BtlvPos.BTL_VPOS_FAR_1 : BtlvPos.BTL_VPOS_NEAR_1;
            return Team && view.GetPokeModel(first) is not { IsDisp: true } ? own ? BtlvPos.BTL_VPOS_FAR_2 : BtlvPos.BTL_VPOS_NEAR_2 : first;
        }

        /// <summary>Mega.MegaUi: the move list offers Terastallization to user (the player's battler, singles: Local). The crown's
        /// and the activation's files for the type it would take are parsed ahead (PcMegaSequence.PrewarmTera).</summary>
        public static void Prewarm(MainModule main, BattleViewSystem view, BTL_POKEPARAM user)
        {
            if (main==null || view==null || user==null) return;
            var at=At(view,user);
            var model=view.GetPokeModel(at);
            if (model==null) return;
            int type=Choice(user);
            var trainer=view.GetTrainerModel(at);
            bool full=trainer!=null && MegaOptions.Presentation(main)==MegaOptions.Anim.Full && Selected<0;
            // The gameplay form is reloaded before the first camera cut.
            // Parse the reveal and the cut's temporary rig off the render thread.
            int next=TeraBattle.ActivationForm(user.GetMonsNo(),user.GetFormNo());
            if (next>=0 && view.GetViewSrcData(at) is { } source)
            {
                bool rare=source.IsRare(), female=source.GetSex()==global::Pml.Sex.FEMALE;
                PcBattleModel.Prefetch(user.GetMonsNo(),next,rare,female,true);
                if (user.GetMonsNo()==Terapagos && MegaOptions.Presentation(main)!=MegaOptions.Anim.Off)
                    PcBattleModel.Prefetch(Terapagos,1,rare,female,true);
            }
            PcMegaSequence.PrewarmTera(model.gameObject,type,user.GetHenshinMonsNo(),full,trainer!=null);
        }

        public static bool HasStarted(MainModule main) => main!=null && battles.TryGetValue(main,out _);

        public static bool TakeOpening(MainModule main,BTL_POKEPARAM owner) =>
            !TeraWildBattle.Is(owner) &&        // (it stands in its crystal from the first picture: no scene)
            Current(owner)?.TakeOpening()==true && (Selected>=0
                ? Environment.GetEnvironmentVariable("LUSTRE_TEST_TERA_SCENE")=="short"
                : MegaOptions.Presentation(main)!=MegaOptions.Anim.Off);

        // The activation's own view command (T02/T03): Start puts it at the GStart action, so the cut plays at the start
        // of the turn, before either side moves and before "X used Y!", as in Violet (catE7Wwx9PI@2346-2365). It is not a
        // BtlEff: the client hook plays it, binds the crown and shell even when no cut plays (Off, skipped, a hidden
        // battler), and spends the opening there, so a missed, flinched or sleeping turn cannot carry it to a later move.
        public const ushort OpeningEffect = 19603;
        const int OpeningWait=19601;
        static float windowsUntil;
        public static bool PlayOpening(BTL_CLIENT self,ref int sequence,int[] args)
        {
            if (self.m_viewCore is not BattleViewSystem view || args==null || args.Length<2)
            {
                sequence=0;
                return false;
            }
            var position=view.BtlPosToViewPos((BtlPokePos)args[0]);
            var model=position==BtlvPos.BTL_VPOS_ERROR ? null : view.GetPokeModel(position);
            if (sequence==OpeningWait)
            {
                if (model!=null && model.gameObject.GetComponent<PcMegaSequence>()?.Busy==true) return true;      // (binding or playing)
                sequence=0;
                PcTest.Probe("tera_opening_done");
                return false;
            }
            if (model==null) return false;
            if (RaidBattle.Is(self.m_mainModule) && position!=BtlvPos.BTL_VPOS_NEAR_1)
            {
                // the boss, a partner: no scene
                BindCrown(view,position,view.GetBattlePokeParam(position),false);
                return false;
            }
            // The HP windows an opening just before this one gave back are still coming in, and cannot be hidden until they are.
            if (view.GetHUD().IsStatusWindowTarasit())
            {
                if (windowsUntil==0f) windowsUntil=UnityEngine.Time.unscaledTime+1f;
                if (UnityEngine.Time.unscaledTime<windowsUntil) return true;
            }
            windowsUntil=0f;
            var facing=Facing(view,position);
            var owner=view.GetBattlePokeParam(position);
            int type=ActiveType(owner);
            if (type<0) return false;
            bool opening=TakeOpening(self.m_mainModule,owner);
            UnityEngine.Vector3 Node(int side,int slot)
            {
                var point=UnityEngine.Vector3.zero;
                (side==0 ? model : view.GetPokeModel(facing)).GetNodePositionSequence((Dpr.SequenceEditor.SEQ_DEF_NODE)slot,ref point);
                return point;
            }
            var target=view.GetPokeModel(facing);
            // Off (or Battle Effects off): messages and an instant change, no cut (TERASTAL_RESEARCH 5.4).
            var mode=MegaOptions.Presentation(self.m_mainModule);
            bool cut=opening && mode!=MegaOptions.Anim.Off && model.IsDisp && !self.IsChapterSkipMode() && target!=null && target.IsDisp;
            BindCrown(view,position,owner,cut);
            if (!cut) return false;
            var trainer=view.GetTrainerModel(position);
            bool full=trainer!=null && mode==MegaOptions.Anim.Full && Selected<0;
            if (!PcMegaSequence.BeginTera(model.gameObject,target.gameObject,trainer?.gameObject,
                view.GetTrainerModel(facing)?.gameObject,type,full,Node,(command,value)=>
                {
                    if (command=="all")
                    {
                        if (value!=0) view.GetHUD().SwitchShowStatusWindows(true);
                        else view.GetHUD().HideHpGuge();
                    }
                    else if (command=="resume-idle") model.ChangeAnimStatePoke(State.WaitA01,0);
                    else
                    {
                        if (command=="tera_scene_roar") model.ChangeAnimStatePoke(State.Roar01,0);
                        PcTest.Probe(command);
                    }
                }))
            {
                BindCrown(view,position,owner,false);
                return false;
            }
            PcTest.Probe("tera_opening_wait");
            sequence=OpeningWait;
            return true;
        }

        // The frame BDSP's faint (CMD_StartDeadAct) started at each view position. The client's copy of the party is dead
        // as soon as the turn's commands arrive, before the move that knocks it out plays, so IsDead() alone faded the
        // crown and dropped the debris right after the opening.
        static readonly System.Collections.Generic.Dictionary<BtlvPos,int> deadActs=new();
        public static void DeadAct(BtlvPos position) => deadActs[position]=UnityEngine.Time.frameCount;

        // The crown and shell of a Terastallized battler on the field; the scene variant waits for the cut's ChangeGem.
        public static void BindCrown(BattleViewSystem view,BtlvPos position,BTL_POKEPARAM owner,bool scene)
        {
            var model=position==BtlvPos.BTL_VPOS_ERROR ? null : view.GetPokeModel(position);
            int crownType=ActiveType(owner);
            if (model==null || crownType<0) return;
            int bound=UnityEngine.Time.frameCount;
            bool wild=TeraWildBattle.Is(owner);
            PcTest.Probe("tera_crown_bound");
            PcMegaSequence.BindTeraCrown(model.gameObject,
                // The simulation drops the form before the queued faint animation plays.
                ()=>view.GetBattlePokeParam(position)==owner ? (owner.IsDead() || TeraWildLook.Keeps(owner) ? crownType : ActiveType(owner)) : -1,
                ()=>wild ? TeraWildLook.Shown(model) : model.IsDisp,
                PcMegaSequence.TeraSizeClass(owner.GetHenshinMonsNo(),owner.GetFormNo(),Math.Max(0,(int)model.GetSize()-1)),slot=>
                {
                    var point=UnityEngine.Vector3.zero;
                    model.GetNodePositionSequence((Dpr.SequenceEditor.SEQ_DEF_NODE)slot,ref point);
                    return point;
                },scene,()=>view.GetBattlePokeParam(position)==owner && (owner.IsDead() ?
                    deadActs.TryGetValue(position,out int fainted) && fainted>=bound : TeraWildLook.Falls(owner)),PcTest.Probe,
                // Violet's placement rows are keyed by sex 1 for female forms and 0 for the rest. A transformed Pokemon wears
                // the crown of the model it copied.
                owner.GetHenshinMonsNo(),owner.GetValue(BTL_POKEPARAM.ValueID.BPP_SEX)==1 ? 1 : 0,owner.GetFormNo(),
                MegaOptions.Presentation(view.GetMainModule())==MegaOptions.Anim.Full && view.IsPlayerSide(position),
                view.GetTrainerModel(position)?.gameObject);
            // An opponent can switch before the crown holder faints. Resolve
            // the far side of the single battle when the shot actually starts.
            var facing=view.IsPlayerSide(position) ? BtlvPos.BTL_VPOS_FAR_1 : BtlvPos.BTL_VPOS_NEAR_1;
            PcMegaSequence.BindTeraFaintOthers(model.gameObject,()=>Team ? TeamOthers(view,position) : new[]{
                view.GetPokeModel(facing)?.gameObject,
                view.GetTrainerModel(facing)?.gameObject
            });
        }

        static UnityEngine.GameObject[] TeamOthers(BattleViewSystem view,BtlvPos position)
        {
            var all=new System.Collections.Generic.List<UnityEngine.GameObject>();
            foreach (var other in new[]{BtlvPos.BTL_VPOS_NEAR_1,BtlvPos.BTL_VPOS_NEAR_2,BtlvPos.BTL_VPOS_FAR_1,BtlvPos.BTL_VPOS_FAR_2})
            {
                if (other==position) continue;
                all.Add(view.GetPokeModel(other)?.gameObject);
                all.Add(view.GetTrainerModel(other)?.gameObject);
            }
            return all.ToArray();
        }

        /// <summary>Every frame of a form change (m190): the crown and shell go on the model that takes the old one's place, two frames
        /// after it shows (its rig is built in the first). Disguise, Stance Change and the others change a Terastallized Pokemon too.</summary>
        public static void CrownNewModel(BattleViewSystem view,BtlvPos position)
        {
            var model=position==BtlvPos.BTL_VPOS_ERROR ? null : view.GetPokeModel(position);
            if (model==null || !model.IsDisp) return;
            var owner=view.GetBattlePokeParam(position);
            if (ActiveType(owner)<0 || PcMegaSequence.HasTeraCrown(model.gameObject)) return;
            if (s_newModel!=model.gameObject)
            {
                s_newModel=model.gameObject;
                s_newFrame=UnityEngine.Time.frameCount+2;
            }
            if (s_newFrame<0 || UnityEngine.Time.frameCount<s_newFrame) return;
            s_newFrame=-1;      // (once for each model)
            BindCrown(view,position,owner,false);
            PcTest.Probe("tera_crown_new_form");
        }
        static UnityEngine.GameObject s_newModel;
        static int s_newFrame=-1;

        public static bool IsTerastallized(BTL_POKEPARAM user) => user!=null && user.PERMFLAG_Get(Active);

        // One gimmick per Pokemon (Lustre rule, an extension of Ultra Sun's Mega/Z rule, which refuses Mega to a
        // Rayquaza holding a Z-Crystal): a Pokemon that can Mega Evolve, is in a Mega / Primal / Ultra form, or holds
        // a Mega Stone, orb or Z-Crystal does not Terastallize. With "mega.multigimmick" on nothing competes: the
        // player chooses in the move list (MegaUi).
        static bool OtherGimmick(MainModule main, POKECON party, BTL_POKEPARAM user)
        {
            if (MegaOptions.MultiGimmick) return false;
            if (MegaBattle.Eligible(user,out _)) return true;
            // A transformed user's form number is the copied one: test it with the copied species.
            return MegaOptions.Uses(user.GetItem()) || MegaTable.IsGimmickForm(user.GetHenshinMonsNo(),user.GetFormNo(),true);
        }

        // Once per battle per trainer, counted apart from Mega (GIMMICK_DONE) and Z.
        internal static bool TeraUsed(POKECON party, byte client)
        {
            var data = party?.GetPartyData(client);
            if (data == null) return false;
            for (byte i = 0; i < data.GetMemberCount(); i++)
                if (IsTerastallized(data.GetMemberData(i))) return true;
            return false;
        }

        // A transformed Pokemon (Transform, Imposter) may Terastallize, into its own Tera type, as in Scarlet/Violet and
        // Showdown (canTerastallize has no transform check; transformInto keeps the user's teraType and refuses Tera only
        // to a Pokemon transformed into Ogerpon or Terapagos).
        public static bool Eligible(MainModule main, POKECON party, BTL_POKEPARAM user) =>
            RaidRules.Charged(main,user) && Free(main,party,user);

        static bool Free(MainModule main, POKECON party, BTL_POKEPARAM user) =>
            party != null && !user.IsDead() && (user.GetMonsNo()!=Ogerpon || HasMask(user)) &&
            !(user.HENSIN_Check() && user.GetHenshinMonsNo() is Ogerpon or Terapagos) &&
            !OtherGimmick(main,party,user) && !TeraUsed(party, MainModule.PokeIDtoClientID(user.GetID()));


        public static void Start(Section section, BTL_POKEPARAM user)
        {
            var main = section.m_pMainModule;
            if (Mega.MegaBattle.Trace)
                UnityEngine.Debug.Log("[Mega] trace tera start: poke " + user?.GetID() + " local " + Local(main, user) + " eligible "
                    + (user != null && Eligible(main, section.m_pBattleEnv.m_pokecon, user)));
            if (!May(main, user) || !Eligible(main, section.m_pBattleEnv.m_pokecon, user)) return;
            // Only this battle's client copy is authorized. A permanent flag
            // received from another battle cannot activate the preview.
            byte client=MainModule.PokeIDtoClientID(user.GetID());
            var party=main.m_battleEnvForClient?.m_pokecon?.GetPartyData(client);
            BTL_POKEPARAM replica=null;
            if (party!=null)
                for (byte slot=0;slot<party.GetMemberCount();slot++)
                {
                    var member=party.GetMemberData(slot);
                    if (member!=null && member.GetID()==user.GetID()) { replica=member; break; }
                }
            if (Mega.MegaBattle.Trace) UnityEngine.Debug.Log("[Mega] trace tera start: replica " + (replica!=null));
            if (replica==null) return;
            bool terapagos=user.GetMonsNo()==Terapagos;
            bool mask=user.GetMonsNo()==Ogerpon;
            int type=Choice(user);
            var battle = battles.GetValue(main, _ => new TeraBattle());
            // The same-type bonus reads the live types at each attack (Ratio), so a Transform or a type change before or after
            // this keeps working; the party types here only validate the start.
            var kept = LiveTypes(user);
            if (!battle.TryStart(client, user.GetID(), user.GetOriginalPokeType1(), user.GetOriginalPokeType2(),
                    type, false, terapagos))
            {
                if (Mega.MegaBattle.Trace) UnityEngine.Debug.Log("[Mega] trace tera start: refused, type " + type);
                return;
            }
            forms.Remove(user);
            forms.Add(user, battle.Get(user.GetID()));
            if (replica!=user)
            {
                forms.Remove(replica);
                forms.Add(replica,battle.Get(user.GetID()));
            }
            var put = section.m_pServerCmdPutter;
            // Violet changes Terapagos to its Stellar Form inside the cut (ej_transform01_trtl, FormChange at 380-390). Here
            // the form changes before the cut, with BDSP's form-change reload, so the crown binds to the new model. The form
            // stays through switching, like the Terastallization.
            int activationForm=TeraBattle.ActivationForm(user.GetMonsNo(),user.GetFormNo());
            if (activationForm>=0)
            {
                byte next=(byte)activationForm;
                put.ChangeForm(user.GetID(), next, true);
                put.Act_ChangeForm(user.GetID());
                if (terapagos) Gen9Abilities.TakeFormAbility(section,user);
                PcTest.Probe(mask ? "tera_ogerpon_form_"+next : "tera_terapagos_stellar_form");
            }
            if (user.HENSIN_Check())
            {
                PcPlatform.PcTest.Probe("tera_transformed_type_" + type);
                PcPlatform.PcTest.Probe("tera_transformed_kept_" + kept.first + "_" + kept.second);
            }
            put.SetPermFlag(user, Active);
            put.EffectByPos(user, OpeningEffect);
            // ChangeTokuseiAfter dispatches Embody Aspect. Queue its stat
            // window after the cut, with the mask already on the new model.
            if (mask) Gen9Abilities.TakeFormAbility(section,user);
            if (terapagos)
                NatDex.Gen9Abilities.TeraformZero(section, user);
            PcPlatform.PcTest.Probe("tera_started");
        }

        /// <summary>A raid's boss is Terastallized from the start (RaidRules): no request, no scene, the crown and the crystal go on at once.</summary>
        internal static void StartBoss(Section section, BTL_POKEPARAM boss, int type)
        {
            var main = section.m_pMainModule;
            byte client = MainModule.PokeIDtoClientID(boss.GetID());
            var battle = battles.GetValue(main, _ => new TeraBattle());
            if (!battle.TryStart(client, boss.GetID(), boss.GetOriginalPokeType1(), boss.GetOriginalPokeType2(), type, false)) return;
            foreach (var env in new[] { main.m_battleEnvForServer, main.m_battleEnvForClient })
            {
                var copy = env?.m_pokecon?.GetPokeParam(boss.GetID());
                if (copy == null) continue;
                forms.Remove(copy);
                forms.Add(copy, battle.Get(boss.GetID()));
            }
            section.m_pServerCmdPutter.SetPermFlag(boss, Active);
            section.m_pServerCmdPutter.EffectByPos(boss, OpeningEffect);
            PcPlatform.PcTest.Probe("tera_boss_started");
        }

        /// <summary>A wild Pokemon that is Terastallized before the battle begins (TeraWildBattle): the same on each copy of it and on each machine, without commands.</summary>
        internal static bool Stand(MainModule main, BTL_POKEPARAM copy, int type)
        {
            var battle = battles.GetValue(main, _ => new TeraBattle());
            byte id = copy.GetID();
            if (battle.Get(id) == null && !battle.TryStart(MainModule.PokeIDtoClientID(id), id, copy.GetOriginalPokeType1(), copy.GetOriginalPokeType2(), type, false)) return false;
            forms.Remove(copy);
            forms.Add(copy, battle.Get(id));
            copy.PERMFLAG_Set(Active);
            return true;
        }

        public static void Faint(BTL_POKEPARAM user)
        {
            TeraWildBattle.Fell(user);
            forms.Remove(user);
            if (!Team) return;
            over.Remove(user);
            over.Add(user,user);
        }
        static readonly ConditionalWeakTable<BTL_POKEPARAM, object> over = new();

        // Registration precedes delivery. Each party copy changes only when
        // its own flag has arrived, and losing the form on faint is final.
        static TeraBattle.Form Current(BTL_POKEPARAM user) =>
            user == null || !user.PERMFLAG_Get(Active) || user.PERMFLAG_Get(Broken) ? null : forms.TryGetValue(user, out var form) ? form : Shown(user);

        // The machine of a team battle that only shows it: the leader's decision arrives as the flag, the type is the owner's choice.
        static TeraBattle.Form Shown(BTL_POKEPARAM user)
        {
            if (Udpr.Multiplayer.MpTeamBattle.Shown is not { } main || over.TryGetValue(user, out _) || !Enabled(main)) return null;
            var battle = battles.GetValue(main, _ => new TeraBattle());
            byte id = user.GetID();
            // (Ogerpon wears its active mask by now)
            bool boss = RaidBattle.Boss != null && user.IsRaidBoss();
            int type = boss ? RaidBattle.Boss.TeraType : user.GetMonsNo() == Ogerpon ? TeraBattle.MaskType(user.GetFormNo() % 4) : Choice(user);
            if (battle.Get(id) == null && !battle.TryStart(MainModule.PokeIDtoClientID(id), id, user.GetOriginalPokeType1(), user.GetOriginalPokeType2(),
                    type, false, !boss && user.GetMonsNo() == Terapagos)) return null;
            var form = battle.Get(id);
            forms.Add(user, form);
            return form;
        }

        public static int ActiveType(BTL_POKEPARAM user) => Current(user)?.Type ?? -1;

        /// <summary>Violet's type-change and type-add sections end without a change for a Terastallized Pokémon (m196).</summary>
        public static bool TypeLocked(BattleEnv env, byte pokeID)
        {
            if (Current(env?.GetPokeCon()?.GetPokeParam(pokeID)) == null) return false;
            PcPlatform.PcTest.Probe("tera_type_locked");
            return true;
        }

        // Both go through the form (audit T05): a Stellar user keeps its original types for defence, and its moves of those
        // types are its own types; any other Tera type replaces both.
        // A Stellar user keeps its own live types (the native value: after Transform, Roost or a type change made before
        // it Terastallized), as in Violet; any other Tera type replaces them.
        public static PokeTypePair Defense(BTL_POKEPARAM user, PokeTypePair original)
        {
            if (ReferenceEquals(rawTypeOwner, user) || Current(user) is not { } form || form.Type == TeraBattle.Stellar) return original;
            return PokeTypePair.MakePure((byte)form.Type);
        }

        public static bool Matches(BTL_POKEPARAM user, byte query, bool original)
        {
            if (Current(user) is not { } form || form.Type == TeraBattle.Stellar) return original;
            return query == form.Type;
        }

        // Read the attacker's underlying types without overriding any other
        // battler's defensive type during a nested query.
        [ThreadStatic] static BTL_POKEPARAM rawTypeOwner;
        static (int first, int second) LiveTypes(BTL_POKEPARAM user)
        {
            var previous = rawTypeOwner;
            rawTypeOwner = user;
            try
            {
                var pair = user.GetPokeType();
                return (PokeTypePair.GetType1(pair), PokeTypePair.GetType2(pair));
            }
            finally { rawTypeOwner = previous; }
        }

        internal const int BlastMove = 851;
        internal static EventFactor.EventHandlerTable[] BlastHandlers() => new[] {
            new EventFactor.EventHandlerTable(EventID.WAZA_PARAM, BlastParams),
            new EventFactor.EventHandlerTable(EventID.WAZA_POWER, BlastPower),
            new EventFactor.EventHandlerTable(EventID.WAZA_DMG_PROC3, StellarBoost),
            new EventFactor.EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, BlastDrop)
        };

        // The normal move row remains in force until Terapagos reaches Stellar Form.
        internal static EventFactor.EventHandlerTable[] StarstormHandlers() => new[] {
            new EventFactor.EventHandlerTable(EventID.WAZA_PARAM, StarstormParams),
            new EventFactor.EventHandlerTable(EventID.WAZA_DMG_PROC3, StellarBoost)
        };
        internal const int Starstorm = StarstormMove;

        // A Stellar move is typeless to the native engine (type 18, BDSP's null type, skips the type chart, the weather
        // ratio and the type-match event); its Stellar boost, its super effectiveness on Terastallized targets and the
        // spent bit are applied around it here (audit T05).
        const int NativeTypeless = 18;

        static bool StellarMove(BTL_POKEPARAM user, int move, int type)
        {
            if (type != NativeTypeless || Current(user) is not { } form || form.Type != TeraBattle.Stellar) return false;
            return move == BlastMove || move == StarstormMove && form.StellarStarstorm(user.GetMonsNo(),user.GetFormNo());
        }

        // Set base power before power ratios and the final floor.
        static void BlastPower(in EventFactor.EventHandlerArgs args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != id) return;
            var form = Current(Common.GetPokeParam(args, id));
            if (form?.Type == TeraBattle.Stellar && Common.RewriteEventVar(args, EventVar.Label.WAZA_POWER, form.BlastPower))
                PcPlatform.PcTest.Probe("tera_blast_power_100");
        }

        static void BlastParams(in EventFactor.EventHandlerArgs args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != id) return;
            var user = Common.GetPokeParam(args, id);
            var form = Current(user);
            if (form == null) return;
            var blast = form.Blast(user.GetValue(BTL_POKEPARAM.ValueID.BPP_ATTACK),
                user.GetValue(BTL_POKEPARAM.ValueID.BPP_SP_ATTACK));
            int type = blast.type == TeraBattle.Stellar ? NativeTypeless : blast.type;
            Common.RewriteEventVar(args, EventVar.Label.WAZA_TYPE, type);
            // Violet only overrides the native category on a strictly higher Attack.
            if (blast.physical)
                Common.RewriteEventVar(args, EventVar.Label.DAMAGE_TYPE, (int)WazaDamageType.PHYSIC);
            if (Common.GetEventVar(args, EventVar.Label.WAZA_TYPE) == type)
                PcPlatform.PcTest.Probe(blast.type == TeraBattle.Stellar ? "tera_blast_stellar" : "tera_blast_active");
            PcPlatform.PcTest.Probe(blast.physical ? "tera_blast_physical" : "tera_blast_special");
        }

        static void StarstormParams(in EventFactor.EventHandlerArgs args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID) != id) return;
            var user = Common.GetPokeParam(args, id);
            if (Common.GetEventVar(args, EventVar.Label.WAZAID) != StarstormMove ||
                Current(user)?.StellarStarstorm(user.GetMonsNo(),user.GetFormNo()) != true) return;
            // Violet selects all opponents even in singles.
            bool physical = user.GetValue(BTL_POKEPARAM.ValueID.BPP_ATTACK) > user.GetValue(BTL_POKEPARAM.ValueID.BPP_SP_ATTACK);
            Common.RewriteEventVar(args, EventVar.Label.WAZA_TYPE, NativeTypeless);
            if (physical)
                Common.RewriteEventVar(args, EventVar.Label.DAMAGE_TYPE, (int)WazaDamageType.PHYSIC);
            Common.RewriteEventVar(args, EventVar.Label.TARGET_TYPE, (int)WazaTarget.TARGET_ENEMY_ALL);
            if (Common.GetEventVar(args, EventVar.Label.TARGET_TYPE) == (int)WazaTarget.TARGET_ENEMY_ALL)
                PcPlatform.PcTest.Probe("tera_starstorm_spread");
            PcPlatform.PcTest.Probe("tera_starstorm_stellar");
        }

        // The Stellar same-type step for a Stellar move (in Violet 1.2x while the Stellar bit is
        // unspent, always for Terapagos). BDSP's damage calc skips the type-match event for a typeless move, so it comes in
        // through the damage ratio.
        static void StellarBoost(in EventFactor.EventHandlerArgs args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != id) return;
            var user = Common.GetPokeParam(args, id);
            if (!StellarMove(user, Common.GetEventVar(args, EventVar.Label.WAZAID), Common.GetEventVar(args, EventVar.Label.WAZA_TYPE)))
                return;
            int ratio = Current(user).AttackRatio(TeraBattle.Stellar, false);
            if (ratio == TeraBattle.Neutral) return;
            Common.MulEventVar(args, EventVar.Label.RATIO, ratio);
            PcPlatform.PcTest.Probe("tera_stellar_boost");
        }

        // Stellar Tera Blast lowers the user's Attack and Sp. Atk by one after it hits.
        static void BlastDrop(in EventFactor.EventHandlerArgs args, byte id)
        {
            if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != id) return;
            var user = Common.GetPokeParam(args, id);
            // This is a Tera Blast move handler. L1 also covers hits absorbed by Substitute.
            if (user.IsDead() || Current(user)?.Type != TeraBattle.Stellar) return;
            foreach (var rank in new[] { WazaRankEffect.ATTACK, WazaRankEffect.SP_ATTACK })
            {
                var desc = new Section_FromEvent_RankEffect.Description();
                desc.pokeID = id;
                desc.targetPokeCount = 1;
                desc.targetPokeID[0] = id;
                desc.rankType = rank;
                desc.rankVolume = -1;
                desc.isSpFailMessageDisplay = true;
                desc.byWazaEffect = true;
                Common.RankEffect(args, desc);
            }
            PcPlatform.PcTest.Probe("tera_blast_stellar_drop");
        }

        /// <summary>Stellar moves are super effective on a Terastallized target (m196, after BDSP's affinity section, which
        /// gives a typeless move neutral).</summary>
        public static Pml.Battle.TypeAffinity.AffinityID Affinity(BTL_POKEPARAM attacker, BTL_POKEPARAM defender, WazaParam move,
            Pml.Battle.TypeAffinity.AffinityID original)
        {
            if (move == null || defender == null || Current(defender) == null ||
                !StellarMove(attacker, (int)move.wazaID, move.wazaType)) return original;
            PcPlatform.PcTest.Probe("tera_stellar_super_effective");
            return Pml.Battle.TypeAffinity.AffinityID.TYPEAFF_2;
        }

        /// <summary>After a damaging move (m196, Event_DamageProcEnd): spend the Stellar boost of the move's type, as Violet's
        /// after-move server code does (Struggle never, Terapagos never).</summary>
        public static void MoveDone(BTL_POKEPARAM attacker, WazaParam move, bool delayed)
        {
            if (move == null || delayed || (int)move.wazaID == 165 || Current(attacker) is not { } form ||
                form.Type != TeraBattle.Stellar) return;
            int type = StellarMove(attacker, (int)move.wazaID, move.wazaType) ? TeraBattle.Stellar : move.wazaType;
            if (!form.FinishDamagingMove(type)) return;
            PcPlatform.PcTest.Probe("tera_stellar_spent_" + type);
        }

        // Violet's damage calc: a Terastallized user's move of its Tera type has at least 60 power after the
        // power handlers and their ratio (a battle parameter, default 60). Multi-hit moves, positive priority and
        // these variable-power moves keep their power: Low Kick, Flail, Reversal, Eruption, Water Spout, Gyro Ball, Fling,
        // Grass Knot, Crush Grip, Heavy Slam, Electro Ball, Heat Crash, Dragon Energy, Hard Press.
        internal const int PowerFloor = 60;
        static readonly System.Collections.Generic.HashSet<int> keepsPower = new() {
            67, 175, 179, 284, 323, 360, 374, 447, 462, 484, 486, 535, 820, 912 };

        public static ushort Power(BTL_POKEPARAM user, WazaParam move, ushort original)
        {
            var form = Current(user);
            if (form == null || move == null || original >= PowerFloor || !form.FloorsPower(move.wazaType)
                || WazaDataSystem.GetHitCountMax(move.wazaID) > 1 || WazaDataSystem.GetPriority(move.wazaID) > 0
                || keepsPower.Contains((int)move.wazaID))
                return original;
            PcPlatform.PcTest.Probe("tera_power_floor");
            return PowerFloor;
        }

        public static int Ratio(BTL_POKEPARAM user, byte attackType, int original)
        {
            var form = Current(user);
            if (form == null || !TeraBattle.Standard(attackType)) return original;
            PcPlatform.PcTest.Probe("tera_damage");
            bool adaptability = user.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI_EFFECTIVE) == (int)TokuseiNo.TEKIOURYOKU;
            var (first, second) = LiveTypes(user);
            int ratio = form.AttackRatio(attackType, adaptability, first, second);
            if (PcPlatform.PcInput.Scripted) PcPlatform.PcTest.Probe("tera_ratio_" + attackType + "_" + ratio);
            return ratio;
        }
    }
}
#endif
