// PC platform layer: use the local move presentation inside battle's sequence wait.
using Dpr.Battle.Logic;
using PcPlatform;
using PcConvert;
using State = BattlePokemonEntity.AnimationState;
using Turn = Dpr.Battle.Logic.BtlvWazaEffect_TurnType;
using BattleLens = Dpr.SequenceEditor.SequenceCameraSystem.CameraStateType;

namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleViewSystem_m194
    {
        public static void MemberView__m194(BattleViewSystem self)
        {
            var pos=self.SeqComFunc_GetTargetPoke_Org(0);
            if (pos==BtlvPos.BTL_VPOS_ERROR) return;
            var origin=UnityEngine.Vector3.zero;
            int facing=0;
            self.GetDefaultPokePos(pos,ref origin,ref facing);
            PcBattleFraming.WatchReplacement(origin);
        }

        public static bool Play__m194(BattleViewSystem self)
        {
            var param=self.GetWazaParam();
            int suppliedType=patch_BattleViewSystem_m198.Take(self,param);
            int move=(int)param.m_id;
            // The ordinary cast uses index zero. Turn-end effects use the
            // existing one-target presentation command, with no synced hit.
            int phase=(int)param.m_turnType;
            bool residual=!param.m_syncDamageEffect && (move==864 && phase==1 || move==903 && phase is 1 or 2);
            bool played=PlayMove(self,param,suppliedType,move,phase,residual);
            if (played || !residual) return played;
            // No turn scene now: a battler is off the field (Fly, Dig) or the bank is damaged. The game's own sequence
            // for this move id is the full attack, so it must never run here; only the HP bar still has to move.
            if (move==864) self.GetHUD().Apply(BattleSequenceSystem.GAUGE_ANM_DEFAULT_CNT);
            PcTest.Probe("move_turn_unavailable");
            return true;
        }

        static bool PlayMove(BattleViewSystem self,global::Dpr.Battle.View.Systems.BTLV_WAZA_EFF_PARAM param,int suppliedType,int move,int phase,bool residual)
        {
            if (move==687)
            {
                var actor=self.GetViewSrcData(self.BtlPosToViewPos(param.m_atkPos));
                if (actor==null || (int)actor.GetMonsNo()!=718 || !global::Mega.MegaTable.IsGimmickForm(718,actor.GetFormNo())) return false;
                move=920;
            }
            bool pairProbe=move is 856 or 902 &&
                (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-pcinput")>=0 || PcSettingsIni.Get("probe_diag")=="1");
            if (pairProbe)
            {
                const global::Dpr.SequenceEditor.SEQ_DEF_POS hit=global::Dpr.SequenceEditor.SEQ_DEF_POS.SEQ_DEF_POS_DEF;
                UnityEngine.Debug.Log($"[SV pair] {move} rule={self.GetBattleRule()} supported={PcMegaSequence.SupportsMove(move)} atk={param.m_atkPos} def={param.m_defPos} sync={param.m_syncDamageEffect} damage={self.SeqComFunc_GetTargetPoke(hit,0)}/{self.SeqComFunc_GetTargetPoke(hit,1)}/{self.SeqComFunc_GetTargetPoke(hit,2)}");
            }
            bool cheer=move is 811 or 913;
            bool fieldMove=move is 756 or 883;
            // The move's own target decides the binding: a move aimed at its
            // user, its whole side, everyone or the field plays without an
            // opposing target. The cheers above also aim at the user's side,
            // but they need the partner in doubles.
            bool selfMove=!cheer && PcMegaSequence.SelfTarget((int)global::Pml.WazaData.WazaDataSystem.GetTarget(param.m_id));
            if (param.m_atkPos==BtlPokePos.POS_NULL || (!PcMegaSequence.SupportsMove(move) && !global::NatDex.TeraCommands.HasStarted(self.GetMainModule()))) return false;
            var attackPos=self.BtlPosToViewPos(param.m_atkPos);
            if (attackPos==BtlvPos.BTL_VPOS_ERROR) return false;
            var user=self.GetPokeModel(attackPos);
            int tera=!residual && user!=null ? global::NatDex.TeraCommands.ActiveType(self.GetBattlePokeParam(attackPos)) : -1;
            if (tera>=0)
            {
                var owner=self.GetBattlePokeParam(attackPos);
                global::NatDex.TeraCommands.BindCrown(self,attackPos,owner,global::NatDex.TeraCommands.TakeOpening(self.GetMainModule(),owner));
            }
            if (!PcMegaSequence.SupportsMove(move)) return false;
            var rule=self.GetBattleRule();
            bool paired=rule==BtlRule.BTL_RULE_DOUBLE && move is 856 or 902;
            bool teaPairs=rule==BtlRule.BTL_RULE_DOUBLE && move==752;
            if (!paired && !teaPairs && !residual && (rule!=(cheer ? BtlRule.BTL_RULE_DOUBLE : BtlRule.BTL_RULE_SINGLE) ||
                !selfMove && !cheer && param.m_defPos==BtlPokePos.POS_NULL)) return false;
            bool local=self.IsPlayerSide(attackPos);
            static BtlvPos Partner(BtlvPos slot)=>slot switch {
                BtlvPos.BTL_VPOS_NEAR_1=>BtlvPos.BTL_VPOS_NEAR_2,
                BtlvPos.BTL_VPOS_NEAR_2=>BtlvPos.BTL_VPOS_NEAR_1,
                BtlvPos.BTL_VPOS_FAR_1=>BtlvPos.BTL_VPOS_FAR_2,
                BtlvPos.BTL_VPOS_FAR_2=>BtlvPos.BTL_VPOS_FAR_1,
                _=>BtlvPos.BTL_VPOS_ERROR
            };
            int commander=-1;
            var pos2=BtlvPos.BTL_VPOS_ERROR;
            BtlvPos pos;
            UnityEngine.GameObject[] bystanders=null;
            if (paired)
            {
                // At entry to StartWazaEffectCore the synchronized damage command
                // still owns the successful hit list. SetupWazaTarget would rebuild
                // it from all present opponents, including a miss or protection.
                if (!param.m_syncDamageEffect || Partner(attackPos)==BtlvPos.BTL_VPOS_ERROR) return false;
                const global::Dpr.SequenceEditor.SEQ_DEF_POS damage=global::Dpr.SequenceEditor.SEQ_DEF_POS.SEQ_DEF_POS_DEF;
                pos=self.SeqComFunc_GetTargetPoke(damage,0);
                pos2=self.SeqComFunc_GetTargetPoke(damage,1);
                if (pairProbe) UnityEngine.Debug.Log($"[SV pair] user={attackPos} local={local} target={pos} sameSide={Partner(pos)!=BtlvPos.BTL_VPOS_ERROR && self.IsPlayerSide(pos)==local}");
                if (Partner(pos)==BtlvPos.BTL_VPOS_ERROR || self.IsPlayerSide(pos)==local ||
                    pos2!=BtlvPos.BTL_VPOS_ERROR && pos2!=Partner(pos) ||
                    self.SeqComFunc_GetTargetPoke(damage,2)!=BtlvPos.BTL_VPOS_ERROR) return false;
                if (move==856)
                {
                    if (pos2!=BtlvPos.BTL_VPOS_ERROR) return false;
                    commander=global::NatDex.CommanderPair.OrderUpForm(self.GetBattlePokeParam(attackPos),
                        self.GetBattlePokeParam(Partner(attackPos)));
                    if (commander<0) return false;
                }
                bystanders=new[]{self.GetPokeModel(Partner(attackPos))?.gameObject,
                    pos2==BtlvPos.BTL_VPOS_ERROR ? self.GetPokeModel(Partner(pos))?.gameObject : null};
            }
            else pos=cheer ? Partner(attackPos) : selfMove ?
                (local ? BtlvPos.BTL_VPOS_FAR_1 : BtlvPos.BTL_VPOS_NEAR_1) : self.BtlPosToViewPos(param.m_defPos);
            // Dragon Cheer addresses the partner, leaving both opponents
            // in SetAllOtherVisibility's bystander set. Keep Galar's 811
            // on its own actor selector below.
            if (move==913)
            {
                var other=local ? BtlvPos.BTL_VPOS_FAR_1 : BtlvPos.BTL_VPOS_NEAR_1;
                bystanders=new[]{self.GetPokeModel(other)?.gameObject,self.GetPokeModel(Partner(other))?.gameObject};
            }
            if (bystanders!=null)
            {
                // Violet's move setup binds trainer slots 0 and 1 even when
                // the second battler attacks. Only additional trainers are
                // subject to SetAllOtherVisibility. A shared trainer may
                // also occupy its partner's slot in the host.
                UnityEngine.GameObject TrainerAt(BtlvPos slot)=>self.GetTrainerModel(slot)?.gameObject;
                var nearTrainer=TrainerAt(BtlvPos.BTL_VPOS_NEAR_1);
                var farTrainer=TrainerAt(BtlvPos.BTL_VPOS_FAR_1);
                UnityEngine.GameObject ExtraTrainer(BtlvPos slot)
                {
                    var model=TrainerAt(slot);
                    return model==nearTrainer || model==farTrainer ? null : model;
                }
                int count=bystanders.Length;
                System.Array.Resize(ref bystanders,count+2);
                bystanders[count]=ExtraTrainer(BtlvPos.BTL_VPOS_NEAR_2);
                bystanders[count+1]=ExtraTrainer(BtlvPos.BTL_VPOS_FAR_2);
            }
            // Shield's field-wide status move uses physical slots, not
            // the damage list. Keep holes when a partner has fainted.
            BtlvPos[] teaOrder=null;
            if (teaPairs)
            {
                teaOrder=new[]{BtlvPos.BTL_VPOS_NEAR_1,BtlvPos.BTL_VPOS_FAR_1,
                    BtlvPos.BTL_VPOS_NEAR_2,BtlvPos.BTL_VPOS_FAR_2};
                pos=teaOrder[local ? 1 : 0];
                if (self.GetPokeModel(pos)?.IsDisp!=true) pos=Partner(pos);
                bystanders=System.Array.ConvertAll(teaOrder,slot=>{
                    var actor=self.GetPokeModel(slot);
                    return actor?.IsDisp==true ? actor.gameObject : null;
                });
            }
            var target=self.GetPokeModel(pos);
            var target2=pos2==BtlvPos.BTL_VPOS_ERROR ? null : self.GetPokeModel(pos2);
            if (pairProbe) UnityEngine.Debug.Log($"[SV pair] commander={commander} paired={paired} displayed user={user?.IsDisp} target={target?.IsDisp} second={target2?.IsDisp}");
            if (user==null || target==null || !user.IsDisp || !target.IsDisp ||
                pos2!=BtlvPos.BTL_VPOS_ERROR && (target2==null || !target2.IsDisp)) return false;
            var main=self.GetMainModule();
            var opponent=local ? (paired ? self.ViewPosToBtlPos(pos) : param.m_defPos) : param.m_atkPos;
            bool trainer=cheer || !selfMove && main.IsClientTrainerExist((byte)main.GetPosCoverClientId(opponent));
            bool release=move is 800 or 905 && param.m_turnType is Turn.BTLV_WAZAEFF_TAME_RELEASE;
            var userColor=user.Entity.FixMultiplierColor;
            var targetColor=target.Entity.FixMultiplierColor;
            // Native models use XS..XL. The source timeline uses S..LL.
            int Size(global::Pml.PokePara.Size value)=>System.Math.Max(0,(int)value-1);
            // A BDSP target model has no Violet stance of its own: take its species' from the import.
            var targetParam=self.GetBattlePokeParam(pos);
            var userParam=self.GetBattlePokeParam(attackPos);
            bool rareSyrup=move==903 && (residual ? phase==2 : global::NatDex.Gen9Moves.RareSyrup(userParam));
            // Coaching binds two allies. Shield's reset also reads both
            // opposing slots, independently of the move's target list.
            (int species,int form)[] cameraOpponents=null;
            if (move==811 || teaPairs)
            {
                var opposite=local ? BtlvPos.BTL_VPOS_FAR_1 : BtlvPos.BTL_VPOS_NEAR_1;
                (int,int) CameraSlot(BtlvPos slot)
                {
                    if (self.GetPokeModel(slot)?.IsDisp!=true) return (0,0);
                    var battler=self.GetBattlePokeParam(slot);
                    return (battler?.GetHenshinMonsNo() ?? -1,battler?.GetFormNo() ?? -1);
                }
                cameraOpponents=teaPairs ? System.Array.ConvertAll(teaOrder,CameraSlot) : new[]{CameraSlot(opposite),CameraSlot(Partner(opposite))};
            }
            // Brick Break's handler, which Raging Bull shares, sets effect index 1
            // when a screen falls. BDSP hands that index over as the turn type.
            int bullScene=move==873 ? PcMegaSequence.RagingBullScene(suppliedType>=0 ? suppliedType :
                global::Pml.WazaData.WazaDataSystem.GetType(param.m_id),phase==1) : 0;
            int stance=targetParam!=null ? PcMegaSequence.MoveStance(targetParam.GetMonsNo(),targetParam.GetFormNo()) : -1;
            PcMegaSequence.GalarPeriod=()=>(int)global::GameManager.currentPeriodOfDay;
            if (!PcMegaSequence.BeginMove(move,param.m_continueCount,user.gameObject,target.gameObject,local,trainer,
                release,(command,value)=>{
                switch (command)
                {
                    case "complete":
                        if (residual) PcTest.Probe(move==864 ? "saltcure_turn_complete" : "syrupbomb_turn_complete");
                        PcTest.Probe("sv_move_complete");
                        break;
                    // Camera-path degrade reports (PcMovePlayback.ViewAnchor, PcMegaCamera.BeginShot).
                    case "anchor_missing": case "view_error": PcTest.Probe("move_"+command); break;
                    // Legends Arceus scenes: an effect placed on another one, the user hidden, its own glow.
                    case "hisui_lane": case "hisui_bone": case "hisui_hidden": case "hisui_look": case "hisui_view": PcTest.Probe(command); break;
                    case "tera_scene_roar":
                        user.ChangeAnimStatePoke(State.Roar01,0);
                        PcTest.Probe(command);
                        break;
                    case "tera_scene_change":
                    case "tera_scene_complete": PcTest.Probe(command); break;
                    case "substitute": user.SetVisibleMigawari(value!=0); break;
                    case "ally": target.ChangeAnimStatePoke(value switch { 1=>State.Buturi01, 2=>State.Buturi02, _=>State.Tokusyu01 },0); break;
                    case "roar": user.ChangeAnimStatePoke(State.Roar01,0); break;
                    case "attack-slot": user.ChangeAnimStatePoke((State)value,0); break;
                    case "attack": user.ChangeAnimStatePoke(value switch { 1=>State.Buturi01, 2=>State.Buturi02, _=>State.Tokusyu01 },0); break;
                    case "resume-idle": user.ChangeAnimStatePoke(State.WaitA01,0); break;
                    case "damage_trigger":
                        (value==1 ? target2 : target).ChangeAnimStatePoke(State.Damage,0);
                        if (value==1) PcTest.Probe("move_second_reaction");
                        PcTest.Probe("move_defender_reaction");
                        break;
                    case "all":
                        // Show(false) opens the action menu too. GaugeDispAll only
                        // controls the HP plates, including after a Tera cut.
                        if (value!=0) self.GetHUD().SwitchShowStatusWindows(true);
                        else self.GetHUD().HideHpGuge();
                        break;
                    case "def": self.GetHUD().SetVisibleForced(pos,value!=0,false); break;
                    case "def2": self.GetHUD().SetVisibleForced(pos2,value!=0,false); break;
                    case "damage":
                        self.GetHUD().Apply(BattleSequenceSystem.GAUGE_ANM_DEFAULT_CNT);
                        PcTest.Probe("move_gauge_apply");
                        // The plate opens through a coroutine that starts at once unless a message is up.
                        if (pos!=BtlvPos.BTL_VPOS_ERROR && self.GetHUD().GetStatusWindow(pos)?.isOpenState==true)
                            PcTest.Probe("move_gauge_shown");
                        break;
                }
            },move==907 && global::NatDex.FickleBeamView.Take(main,(int)param.m_atkPos),
                (side,joint)=>{
                    var actor=teaPairs && side>=2 ? self.GetPokeModel(teaOrder[side-2]) :
                        side==0 ? user : side==2 ? target2 : target;
                    // 100 + a JointName (PcMovePlayback.Anchor): the model's own locator, else the sequence point joint/1000.
                    if (joint>=100)
                    {
                        var entity=actor.Entity;
                        var locator=entity!=null ? entity.GetJoint((global::Dpr.Battle.View.JointName)(joint%1000-100)) : null;
                        if (locator!=null && locator!=entity.transform) return locator.position;
                        joint/=1000;
                    }
                    if (joint==16) return actor.transform.position;
                    var point=UnityEngine.Vector3.zero;
                    actor.GetNodePositionSequence((global::Dpr.SequenceEditor.SEQ_DEF_NODE)joint,ref point);
                    return point;
                },PcMegaSequence.MoveScales(move,userParam?.GetHenshinMonsNo() ?? -1,userParam?.GetFormNo() ?? -1,
                    targetParam?.GetHenshinMonsNo() ?? -1,targetParam?.GetFormNo() ?? -1,(side,camera)=>{
                    var actor=teaPairs && side>=2 ? self.GetPokeModel(teaOrder[side-2]) :
                        side==0 ? user : side==2 ? target2 : target;
                    return camera ? actor.GetCamAdjustHeight() : actor.GetAdjustHeight();
                },cameraOpponents,main.GetCommMode()!=global::Dpr.Battle.Logic.BtlCommMode.BTL_COMM_NONE),(side,color)=>{
                    var actor=side==0 ? user : side==2 ? target2 : target;
                    if (actor!=null && actor.Entity!=null)
                        actor.Entity.FixMultiplierColor=color ?? (side==0 ? userColor : targetColor);
                },move is >=827 and <=850 ? (int)global::Pml.WazaData.WazaDataSystem.GetDamageType(param.m_id) : 0,Size(user.GetSize()),Size(target.GetSize()),
                tera,selfMove,stance,tera!=19 ? -1 : suppliedType>=0 ? suppliedType :
                    global::Pml.WazaData.WazaDataSystem.GetType(param.m_id),target2?.gameObject,commander,bystanders,residual,rareSyrup,bullScene))
            {
                if (pairProbe) UnityEngine.Debug.Log("[SV pair] BeginMove declined");
                return false;
            }
            if (rareSyrup) PcTest.Probe(residual ? "syrupbomb_turn_rare" : "syrupbomb_cast_rare");
            if (teaPairs) PcTest.Probe("teatime_double");
            if (paired) PcTest.Probe(move==902 ? "matcha_double" : "order_up_commander");
            var playback=user.gameObject.GetComponent<PcMegaSequence>();
            if (playback)
            {
                // The SV radial blur without falloff is BDSP's own radial blur (PcSvPost.cs).
                var lens=self.GetCameraSystem()?.GetBattleCamera(BattleLens.Main);
                var post=lens ? lens.GetPostEffects() : null;
                if (post!=null)
                {
                    bool blurring=false;
                    PfxParam kept=default;
                    playback.MoveBlur=(on,centre,intensity,samples)=>{
                        if (!lens || (!blurring && !on)) return;
                        var p=post.GetPfxParam();
                        if (!blurring) kept=p;
                        blurring=on;
                        p.isRadialBlurEnabled=on || kept.isRadialBlurEnabled;
                        p.radialBlurCenter=on ? centre : kept.radialBlurCenter;
                        p.radialBlurIntensity=on ? intensity : kept.radialBlurIntensity;
                        p.radialBlurNumSamples=on ? samples : kept.radialBlurNumSamples;
                        post.SetPfxParam(p,true);
                    };
                }
            }
            if (playback && playback.HasMoveFeedback)
            {
                var view=self.GetCameraSystem()?.GetBattleCamera(BattleLens.Main);
                var effects=view ? view.GetPostEffects() : null;
                if (effects!=null)
                {
                    bool active=false;
                    PfxParam saved=default;
                    playback.MoveFeedback=weight=>{
                        if (!view || (!active && weight<=0)) return;
                        var p=effects.GetPfxParam();
                        if (!active) saved=p;
                        active=weight>0;
                        // Preserve concurrent bloom, colour and depth edits.
                        p.isFeedbackEffectEnabled=active || saved.isFeedbackEffectEnabled;
                        p.feedbackEffectWeight=active ? weight : saved.feedbackEffectWeight;
                        effects.SetPfxParam(p,true);
                    };
                }
            }
            if (playback)
            {
                playback.GalarBloomEnabled=()=>PcEffectOptions.IsOn(PcEffectKind.Bloom);
                playback.GalarRadialEnabled=()=>PcEffectOptions.IsOn(PcEffectKind.RadialBlur);
                playback.HisuiFeedbackEnabled=()=>PcEffectOptions.IsOn(PcEffectKind.FeedbackBlur);
                if (playback.ShieldScreen!=null || playback.HasHisuiScript)
                {
                    // Native takes follow the BDSP playable clock. Keep the
                    // battler's own speed handling for pauses and slow motion.
                    playback.GalarUserRate=new GalarMotionRate(user.GetAnimSpeed,speed=>{
                        if (user && user.Entity) user.SetAnimSpeed(speed);
                    });
                    playback.GalarTargetRate=user==target ? playback.GalarUserRate :
                        new GalarMotionRate(target.GetAnimSpeed,speed=>{
                            if (target && target.Entity) target.SetAnimSpeed(speed);
                        });
                }
                if (playback.HasGalarBackdrop)
                {
                    playback.GalarTintEnabled=()=>PcEffectOptions.IsOn(PcEffectKind.ColorFilter);
                    if (rule==BtlRule.BTL_RULE_DOUBLE)
                    {
                        // A cheer targets a partner. Both opponents remain in the shot.
                        foreach (var slot in new[]{BtlvPos.BTL_VPOS_NEAR_1,BtlvPos.BTL_VPOS_NEAR_2,
                            BtlvPos.BTL_VPOS_FAR_1,BtlvPos.BTL_VPOS_FAR_2})
                            if (slot!=attackPos && slot!=pos)
                                playback.BindGalarSlot(self.GetPokeModel(slot)?.gameObject,self.GetTrainerModel(slot)?.gameObject);
                    }
                }
                var lens=self.GetCameraSystem()?.GetBattleCamera(BattleLens.Main);
                var post=lens ? lens.GetPostEffects() : null;
                if (post!=null)
                {
                    var found=post.GetPfxParam();
                    var screen=playback.ShieldScreen;
                    if (screen!=null)
                    {
                        // Shield and BDSP expose these battle channels in the
                        // same units. Preserve simultaneous fades and grading.
                        screen.Publish=restore=>{
                            if (!lens) return;
                            var p=post.GetPfxParam();
                            if (screen.OwnsDispersion)
                            {
                                var d=screen.Dispersion;
                                bool apply=!restore && screen.Dispersing;
                                p.isChromaticAberrationMagnificationEnabled=apply || found.isChromaticAberrationMagnificationEnabled;
                                p.chromaticAberrationMagnificationDispersion=apply ?
                                    new global::UnityEngine.Vector2(d.x,d.y) : found.chromaticAberrationMagnificationDispersion;
                            }
                            if (screen.OwnsFeedback)
                            {
                                var f=screen.Feedback;
                                bool apply=!restore && screen.FeedingBack;
                                p.isFeedbackEffectEnabled=apply || found.isFeedbackEffectEnabled;
                                p.feedbackEffectWeight=apply ? f.weight : found.feedbackEffectWeight;
                                p.feedbackEffectRotation=apply ? f.rotation : found.feedbackEffectRotation;
                                p.feedbackEffectScale=apply ? f.scale : found.feedbackEffectScale;
                                p.feedbackEffectHue=apply ? f.hue : found.feedbackEffectHue;
                                p.feedbackEffectSaturation=apply ? f.saturation : found.feedbackEffectSaturation;
                                p.feedbackEffectBrightness=apply ? f.brightness : found.feedbackEffectBrightness;
                                p.feedbackEffectContrast=apply ? f.contrast : found.feedbackEffectContrast;
                            }
                            post.SetPfxParam(p,true);
                        };
                    }
                    // Restore only the channels owned by the Galar effect.
                    // The fade, radial blur and colour filter can run concurrently.
                    static GalarCorrection Read(PfxParam p)=>new GalarCorrection(
                        (p.colorScaleR,p.colorScaleG,p.colorScaleB),(p.colorBiasR,p.colorBiasG,p.colorBiasB),
                        p.colorBrightness,p.colorSaturation,p.colorContrast,p.colorTemperature,
                        p.sepiaToneWeight,p.colorInversion);
                    playback.InitialCorrection=Read(found);
                    // Read the raw scale for each following curve. The shader
                    // receives scale times white balance only once.
                    var current=playback.InitialCorrection;
                    playback.MoveCorrection=()=>current;
                    bool corrected=false;
                    playback.SetMoveCorrection=(value,enabled)=>{
                        bool restoring=!value.HasValue && !enabled.HasValue;
                        if (restoring) screen?.Release();
                        if (!lens) return;
                        if (restoring)
                        {
                            if (!corrected) return;
                            value=Read(found);
                            enabled=found.isColorCorrectionEnabled;
                        }
                        var p=post.GetPfxParam();
                        if (enabled.HasValue) p.isColorCorrectionEnabled=enabled.Value;
                        if (value is GalarCorrection colour)
                        {
                            current=colour;
                            (p.colorScaleR,p.colorScaleG,p.colorScaleB)=restoring ? colour.Scale : colour.RenderScale();
                            (p.colorBiasR,p.colorBiasG,p.colorBiasB)=colour.Bias;
                            p.colorBrightness=colour.Brightness;
                            p.colorSaturation=colour.Saturation;
                            p.colorContrast=colour.Contrast;
                            p.colorTemperature=colour.Temperature;
                            p.sepiaToneWeight=colour.Sepia;
                            p.colorInversion=colour.Invert;
                        }
                        corrected=true;
                        post.SetPfxParam(p,true);
                    };
                }
            }
            if (playback && (playback.HasGalarBackdrop || move is 744 or 747 or 795 or 798 or 815 or 816 or 819 or 825 or 920 || tera>=0))
                user.gameObject.GetComponent<PcMegaSequence>()?.BindMoveTrainers(
                    self.GetTrainerModel(attackPos)?.gameObject,self.GetTrainerModel(pos)?.gameObject);
            if (!paired)
            {
                self.SetComTargetReset();
                if (!fieldMove) self.SetupWazaTarget(attackPos,selfMove ? attackPos : pos,param.m_range);
            }
            // The game prints "... used ...!" when it starts its own sequence of a move (once per use, not for follow-up
            // scenes, not when the line was already shown). This scene takes that sequence's place, so the line comes from here.
            if (!residual && !self.m_isStartMsgDisplay && param.m_continueCount==0)
                self.GetHUD().CMD_StartMsgWaza(self.GetBattlePokeParam(attackPos).GetID(),param.m_id,true);
            PcTest.Probe("sv_move");
            return true;
        }

        public static bool Wait__m194(BattleViewSystem self,out bool __result)
        {
            __result=false;
            var param=self.GetWazaParam();
            if ((int)param.m_id!=687 && !PcMegaSequence.SupportsMove((int)param.m_id)) return false;
            var user=self.GetPokeModel(self.BtlPosToViewPos(param.m_atkPos));
            return user!=null && user.gameObject.GetComponent<PcMegaSequence>()?.PlayingMove==true;
        }
    }
}

namespace Dpr.Battle.Logic
{
    internal static class patch_AfterMemberIn_m194
    {
        public static void Receive__m194(Section_AfterMemberIn self,PokeSet targets)
        {
            for (uint i=0;i<targets.GetCount();i++)
            {
                var next=targets.Get(i);
                // A Terastallized Pokemon keeps its crown and shell through switching (T03): its activation command
                // binds them again on the rebuilt battler (the opening was spent at the activation).
                if (!next.IsDead() && global::NatDex.TeraCommands.ActiveType(next)>=0)
                {
                    self.GetServerCommandPutter().EffectByPos(next,global::NatDex.TeraCommands.OpeningEffect);
                    PcTest.Probe("tera_member_in");
                }
            }
        }
    }

    // Shed Tail's pass through Baton Pass's entry. Violet's entry has three separate parts: the ranks, inheritable conditions,
    // Power Trick and Focus Energy; Gastro Acid; and the doll (its HP alone). The user's own clear and the doll's animation run
    // for every entry. Baton Pass passes all three, Shed Tail only the doll. BDSP's entry is Baton Pass's whole copy
    // (CopyBatonTouchParams, the server command that every client also runs), so with the user's ShedTail.DollOnly flag the copy
    // is the doll and the user's clear.
    internal static class patch_BatonTouch_m194
    {
        // entry_skip BTL_POKEPARAM.CopyBatonTouchParams (self = the Pokemon coming in).
        public static bool DollOnly__m194(BTL_POKEPARAM self,BTL_POKEPARAM user)
        {
            if (!global::NatDex.ShedTail.Passing(user)) return false;
            // MIGAWARI_Create also cures Bind, which a Pokemon that has just come in cannot have.
            self.MIGAWARI_Create((ushort)user.MIGAWARI_GetHP());
            // The user's clear, as the method's own tail, through the battler's public calls: the doll, the move
            // conditions (from 6, BDSP's SICK_ID), the ranks, every continuous flag (Baton Pass's and ours included). The
            // tail's clearWazaSickWork also zeroes the counters of the first six (sleep, the bad-poison count); Violet's clear
            // keeps the sleep count, and switching in zeroes the rest, so they stay here.
            user.MIGAWARI_Delete();
            for (var sick=(Pml.WazaData.WazaSick)6;sick<Pml.WazaData.WazaSick.WAZASICK_MAX;sick++)
                user.CureWazaSick(sick);
            user.RankReset();
            for (int flag=0;flag<32;flag++)
                user.CONTFLAG_Clear((ContFlag)flag);
            PcTest.Probe("shed_tail_passed");
            return true;
        }

        // wrap_call user.CheckSick#0 in Section_FromEvent_BattonTouch.Execute: Gastro Acid goes along with Baton Pass only.
        public static bool GastroAcid__m194(BTL_POKEPARAM user,Pml.WazaData.WazaSick sick) =>
            !global::NatDex.ShedTail.Passing(user) && user.CheckSick(sick);
    }
}

namespace Dpr.Battle.Logic.Handler
{
    // BDSP rejects every user of Aura Wheel. Morpeko can now reach this check through NatDex. Keep the normal failure for all
    // other users. Sword/Shield checks the species after Transform; GetFormNo already holds the copied form.
    internal static class patch_Waza_m194
    {
        public static void CheckWheel__m194(in EventFactor.EventHandlerArgs args,byte pokeID)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID)!=pokeID) return;
            if (!global::NatDexFossils.On || Common.GetPokeParam(args,pokeID).GetHenshinMonsNo()!=877)
                Common.RewriteEventVar_FAIL_CAUSE(args,WazaFailCause.OORAGURUMA_OTHER);
        }

        public static void WheelType__m194(in EventFactor.EventHandlerArgs args,byte pokeID)
        {
            if (Common.GetEventVar(args,EventVar.Label.POKEID)!=pokeID || !global::NatDexFossils.On) return;
            var user=Common.GetPokeParam(args,pokeID);
            if (user.GetHenshinMonsNo()!=877) return;
            var type=user.GetFormNo()==1 ? Pml.PokeType.AKU : Pml.PokeType.DENKI;
            Common.RewriteEventVar(args,EventVar.Label.WAZA_TYPE,(int)type);
            PcTest.Probe(type==Pml.PokeType.AKU ? "wheel_dark" : "wheel_electric");
        }
    }
}
