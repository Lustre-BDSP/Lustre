using System;
using PcConvert;
using System.Linq;

static class GalarSignatureChecks
{
    // A tiny synthetic GF motion with a three-frame material ramp and
    // a visibility key. It intentionally has no skeleton or idle action.
    static byte[] Motion(bool distinct=false)
    {
        var bytes=new byte[1536];
        int at=4;
        void Word(int pos,int value)=>BitConverter.GetBytes(value).CopyTo(bytes,pos);
        void Short(int pos,int value)=>BitConverter.GetBytes((short)value).CopyTo(bytes,pos);
        int Table(int field,params int[] values)
        {
            int vt=at,size=4+2*values.Length;
            at=(vt+size+3)&~3;
            int pos=at;
            Word(field,pos-field);
            Short(vt,size);
            Short(vt+2,4+values.Length*4);
            Word(pos,pos-vt);
            at+=4;
            for(int i=0;i<values.Length;i++,at+=4)
                if(values[i]>=0)
                {
                    Short(vt+4+i*2,4+i*4);
                    Word(at,values[i]);
                }
            return pos+4;
        }
        int List(int field,int count)
        {
            Word(field,at-field);
            Word(at,count);
            at+=4+count*4;
            return at-count*4;
        }
        void Text(int field,string value)
        {
            Word(field,at-field);
            Word(at,value.Length);
            System.Text.Encoding.ASCII.GetBytes(value).CopyTo(bytes,at+4);
            at=(at+value.Length+8)&~3;
        }
        int root=Table(0,0,-1,0,0);
        Table(root,-1,3,60);
        int material=Table(List(Table(root+8,0),1),0,-1,0);
        Text(material,"Paint");
        int channels=List(material+8,6);
        foreach(string name in new[]{"EmissionMaskVal","Layer1OverLerpValue","L1AddColor0Val","L1AddColor1Val","ColorUVTranslateV","Layer1UVTranslateV"})
        {
            int key=Table(channels,0,2,0);
            channels+=4;
            Text(key,name);
            int samples=List(Table(key+8,0),3);
            Word(samples+4,BitConverter.SingleToInt32Bits(distinct && name=="L1AddColor1Val" ? .25f : .5f));
            Word(samples+8,BitConverter.SingleToInt32Bits(1f));
        }
        int shape=Table(List(Table(root+12,0),1),0,2,0);
        Text(shape,"BladeSkin");
        Word(List(Table(shape+8,0),1),6);
        return bytes;
    }

    internal static void Run()
    {
        // No render samples until after a short acceleration, freeze and
        // reverse. A single host delta at the last rate loses the pulse.
        var clock=new NatDexMoveMedia.SignatureClock(20,1);
        clock.Rate(22,100);
        clock.Rate(24,0);
        clock.Rate(30,-6);
        clock.Rate(32,.5f);
        if (clock.Sample(32)!=190 || clock.Sample(33.5)!=190.75)
            throw new Exception("Integrate signed signature motion rates at source ticks");
        clock=new NatDexMoveMedia.SignatureClock(33,1);
        clock.Rate(33,2);
        if (clock.Sample(34)!=2)
            throw new Exception("Restart a signature action before applying the same-frame rate");
        foreach (float factor in new[]{0f,.3f,1f,9f})
            if (Math.Abs(Math.Pow(NatDexMoveMedia.GalarTint(factor)*.5,2.2)-factor*Math.Pow(.5,2.2))>1e-4)
                throw new Exception("A battler's tint must scale its light, not its display value");
        var model=new TrinityModel();
        model.Parts.Add(new TrinityModel.Part { Shape="BladeSkin", Material="Paint" });
        model.Surfaces.Add("Paint",new TrinityModel.Surface { ColorTransform=new[]{2f,-1f,0f,0f,0f}, IrisSources=new[]{"Layer1:Paint"} });
        model.Surfaces.Add("Layer1:Paint",new TrinityModel.Surface { ColorTransform=new[]{4f,-4f,0f,-.25f,0f} });
        var rgb=new[]{.7,.25,.1};
        GfModel.AdditivePair(model.Surfaces["Paint"],rgb,rgb.ToArray(),0,0);
        var bytes=Motion();
        var action=NatDexMoveMedia.SignatureMotion(bytes,model);
        if (action.Frames!=3 || action.Fps!=60 || action.Visibility["BladeSkin"][0]!=6 ||
            !action.Scalars[("Paint","EmissionMaskVal")].SequenceEqual(new[]{0f,.5f,1f}) ||
            !action.Scalars[("Paint","Layer1OverLerpValue")].SequenceEqual(new[]{0f,.5f,1f}))
            throw new Exception("Signature actions must carry independent material and shape keys");
        // The Switch shader subtracts a translation, so the offsets of an eye sheet and its iris run against their tracks.
        if (!action.ColorTranslation["Paint"].v.SequenceEqual(new[]{0f,-.5f,-1f}) ||
            !action.ColorTranslation["Layer1:Paint"].v.SequenceEqual(new[]{0f,-.5f,-1f}) || action.ColorTranslation["Layer1:Paint"].u[2]!=-.25f)
            throw new Exception("Eye sheet and iris translations must be subtracted");
        if (!action.Scalars[("Paint","L1AddColor0Val")].SequenceEqual(new[]{0f,.5f,1f}) ||
            !model.Surfaces["Paint"].Colors["L1AddColor0"].SequenceEqual(rgb))
            throw new Exception("Shield additive colour and intensity must reach the staged skin");
        try { NatDexMoveMedia.SignatureMotion(Motion(true),model); throw new Exception("Distinct additive tracks merged"); }
        catch (System.IO.InvalidDataException) { }
        try { GfModel.AdditivePair(model.Surfaces["Paint"],rgb,new double[3],0,0); throw new Exception("Distinct additive colours merged"); }
        catch (System.IO.InvalidDataException) { }
        model.Surfaces.Clear();
        model.Parts[0].Shape="pm0001_00_00_blade_mesh";
        var other=NatDexMoveMedia.SignatureMotion(bytes,model);
        if (other.Scalars.Count!=0 || other.Visibility[model.Parts[0].Shape][0]!=6)
            throw new Exception("Legacy rigs animate corresponding shapes without borrowing incompatible materials");
        foreach (var (move,species,form) in new[]{
            (744,890,0),(745,818,0),(751,887,0),(778,812,0),(780,815,0),(781,888,1),(782,889,1),
            (783,877,0),(783,877,1),(794,865,0),(816,893,0),(816,893,1),(817,892,0),
            (818,892,1),(819,894,0),(820,895,0),(824,898,1),(825,898,2),(826,199,1)})
            if (NatDexMoveMedia.SignatureRig(move,form)!=species || !NatDexMoveMedia.SignatureBody(species,form) ||
                !NatDexMoveMedia.SignatureOwner(move,species,form) || NatDexMoveMedia.SignatureOwner(move,151,form) ||
                NatDexMoveMedia.SignatureLayers(species,form)!=(move is 781 or 782))
                throw new Exception("Wrong Shield signature body for "+move);
        if (NatDexMoveMedia.SignatureRig(745,1)!=null || NatDexMoveMedia.SignatureRig(748,0)!=null ||
            NatDexMoveMedia.SignatureRig(795,0)!=null || NatDexMoveMedia.SignatureRig(817,1)!=null ||
            NatDexMoveMedia.SignatureRig(818,0)!=null || NatDexMoveMedia.SignatureRig(825,1)!=null ||
            NatDexMoveMedia.SignatureRig(786,0)!=null || NatDexMoveMedia.SignatureRig(819,1)!=null)
            throw new Exception("Do not substitute another form or discard unsupported material channels");
        var paint=new TrinityModel.Surface { IrisSources=new[]{"Layer1:Paint"} };
        paint.Maps["EmissionMask"]=default;
        model.Surfaces.Add("Paint",paint);
        var textures=new System.Collections.Generic.HashSet<string>{"Paint","Layer1:Paint","EmissionMask:Paint"};
        if (!NatDexMoveMedia.SignatureMaterials(model,textures.Contains) ||
            textures.Any(missing=>NatDexMoveMedia.SignatureMaterials(model,key=>key!=missing && textures.Contains(key))))
            throw new Exception("A donor must have colour, eye layers and active effect maps");
        foreach (int species in new[]{888,889})
            if (!NatDexMoveMedia.SignatureBody(species,1) || NatDexMoveMedia.SignatureBody(species,0) ||
                !NatDexMoveMedia.SignatureLayers(species,1))
                throw new Exception("Only crowned forms use the signature emission rig");
        if (NatDexMoveMedia.SignatureBody(890,1))
            throw new Exception("Preserve ordinary signature bodies");
    }
}
