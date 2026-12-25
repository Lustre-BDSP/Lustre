// PC platform layer: the rim light a Shield move keys on a battler.
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace PcConvert
{
    /// <summary>EffFixParamSet* overrides a parameter of every material a battler wears; the moves use it for the rim light
    /// (and for OutLineCol, the colour of an outline pass these battlers do not have here). Between its first key and its
    /// EffFixParamRemove* the battler draws that rim.</summary>
    internal sealed class GalarRim
    {
        // What the materials of Shield's own Pokemon carry (the packs of bin/archive/pokemon: RimStrength 8 and RimPower 8
        // throughout but for a few, RimColorVal 1).
        internal const float Strength=8, DefaultPower=8;
        static readonly ulong setVector=TrinityArchive.Hash("EffFixParamSetVector"), setFloat=TrinityArchive.Hash("EffFixParamSetFloat"),
            removeVector=TrinityArchive.Hash("EffFixParamRemoveVector"), removeFloat=TrinityArchive.Hash("EffFixParamRemoveFloat");

        internal sealed class Light
        {
            internal bool HasColour,HasShadow;
            internal Vector3 Colour,Shadow;
            internal float Power=DefaultPower;
            internal bool On=>HasColour || HasShadow;
        }
        internal readonly Dictionary<int,Light> Battlers=new();

        internal static string Name(ReadOnlySpan<byte> payload)
        {
            var name=payload.Slice(12,32);
            int length=name.IndexOf((byte)0);
            return Encoding.ASCII.GetString(length<0 ? name : name.Slice(0,length));
        }

        internal bool Add(ulong command,ReadOnlyMemory<byte> payload,int start,int end,Action<int,Action> at,
            Action<int,int,Action<float>> curve)
        {
            bool vector=command==setVector, number=command==setFloat;
            if (!vector && !number && command!=removeVector && command!=removeFloat) return false;
            if (payload.Length<(vector ? 76 : number ? 60 : 44)) throw new InvalidDataException("Invalid Shield material key");
            string name=Name(payload.Span);
            if (name is not ("RimColor" or "RimColorShadow" or "RimPower")) return true;
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
            float F(int i)
            {
                float value=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite Shield material key");
                return value;
            }
            int slot=Word(0);
            if (!Battlers.TryGetValue(slot,out var light)) Battlers[slot]=light=new Light();
            if (!vector && !number)
            {
                at(start,()=>{
                    if (name=="RimColor") light.HasColour=false;
                    else if (name=="RimColorShadow") light.HasShadow=false;
                    else light.Power=DefaultPower;
                });
                return true;
            }
            int until=NatDexMoveMedia.GalarTaskEnd(start,end);
            if (number)
            {
                float from=F(11),to=F(12); int ease=Word(13);
                at(start,()=>curve(start,until,t=>light.Power=t>=1 ? to : from+(to-from)*NatDexMoveMedia.ScriptEase(ease,t)));
                return true;
            }
            var a=new Vector3(F(11),F(12),F(13)); var b=new Vector3(F(14),F(15),F(16)); int shape=Word(17);
            // (from its own first frame: before that, an earlier key or no rim at all is what shows)
            at(start,()=>curve(start,until,t=>{
                var value=t>=1 ? b : Vector3.Lerp(a,b,NatDexMoveMedia.ScriptEase(shape,t));
                if (name=="RimColor") { light.Colour=value; light.HasColour=true; }
                else { light.Shadow=value; light.HasShadow=true; }
            }));
            return true;
        }
    }
}
