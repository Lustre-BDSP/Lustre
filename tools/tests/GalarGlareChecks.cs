using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PcConvert;

static class GalarGlareChecks
{
    // Synthetic stage pairs. The indices deliberately differ from the game's.
    static byte[] Bank(out int table)
    {
        var passes=Enum.GetValues<GalarGlare.Pass>();
        var lines=new StringBuilder($"TexUtil_NVN_NX\n{passes.Length}\n");
        for (int i=0;i<passes.Length;i++)
            lines.Append($"{GalarGlare.Name(passes[i])},v{i},{i*2},p{i},{i*2+1}\n");
        table=64+lines.Length;
        int blob=table+passes.Length*512;
        const int length=3200;
        byte[] b=new byte[blob+length*passes.Length*2];
        void Text(int pos,string text)=>Encoding.ASCII.GetBytes(text).CopyTo(b,pos);
        void Word(int pos,int n)=>BitConverter.GetBytes(n).CopyTo(b,pos);
        Text(0,".tfxo file"); Text(16,(b.Length-64).ToString()); Text(32,lines.Length.ToString());
        Text(48,(2*passes.Length).ToString()); Text(64,lines.ToString());
        for (int i=0;i<2*passes.Length;i++)
        {
            int at=table+i*256,start=blob+i*length;
            string stage=i%2==0?"v":"p";
            Text(at,$"TexUtil_NVN_NX\\{stage}{i/2}.{stage}so");
            Text(at+224,(i*length).ToString()); Text(at+240,length.ToString());
            Word(start,0x19866891); Word(start+720,unchecked((int)0x98761234)); Word(start+2848,0x12345678);
            Word(start+720+0x700,128); Word(start+720+0x704,132); Word(start+720+0x708,48);
            Word(start+2848+48,1+i%2); Word(start+2848+128,i);
        }
        return b;
    }

    internal static void Run()
    {
        byte[] fixture=Bank(out int table);
        using var buffer=new MemoryStream();
        buffer.Write(BitConverter.GetBytes(fixture.Length));
        using (var z=new ZLibStream(buffer,CompressionLevel.Optimal,true)) z.Write(fixture);
        var pp=new GalarGlare();
        pp.ReadPrograms(GalarGlare.Bank(buffer.ToArray()));
        var data=new byte[160];
        void Field(int key,int value)
        {
            BitConverter.GetBytes((short)(4+4*(key-17))).CopyTo(data,8+2*key);
            BitConverter.GetBytes(value).CopyTo(data,80+4+4*(key-17));
        }
        BitConverter.GetBytes(80).CopyTo(data,0); BitConverter.GetBytes((short)68).CopyTo(data,4);
        BitConverter.GetBytes(76).CopyTo(data,80);
        Field(17,BitConverter.SingleToInt32Bits(-.5f)); Field(18,1); Field(27,1);
        Field(29,BitConverter.SingleToInt32Bits(3)); Field(30,BitConverter.SingleToInt32Bits(.4f));
        Field(31,BitConverter.SingleToInt32Bits(1));
        pp.Add(2,0,GalarGlare.Profile.Read(data));
        Field(31,BitConverter.SingleToInt32Bits(.5f));
        pp.Add(2,1,GalarGlare.Profile.Read(data));
        Field(28,3);
        pp.Add(2,2,GalarGlare.Profile.Read(data));
        var packet=pp.Encode();
        var decoded=GalarGlare.Decode(packet);
        var p=decoded.Find(2,0).Value;
        if (decoded.Count!=3 || decoded.Find(2,3)!=null || p.ExposureEV!=-.5f || p.Strength!=3 || p.Threshold!=.4f ||
            !p.TryBloom(out var pass) || pass!=GalarGlare.Pass.Luminance ||
            !decoded.Find(2,1).Value.TryBloom(out pass) || pass!=GalarGlare.Pass.Remap || decoded.Find(2,2).Value.TryBloom(out _))
            throw new Exception("Shield glare preset selection");
        for (int i=0;i<4;i++) pp.Add(999,i,p);
        if (pp.LinkBattle()!=null) throw new Exception("Incomplete link presets");
        pp.Add(999,4,p);
        if (pp.LinkBattle()?.Strength!=p.Strength) throw new Exception("Missing link preset");
        if (pp.FieldBattle(2)!=null) throw new Exception("A map preset stands in for the default");
        pp.Add(0,1,p); pp.Add(300,1,decoded.Find(2,1).Value); pp.Add(300,2,p);
        if (pp.FieldBattle(2)?.Remap!=p.Remap || pp.FieldBattle(1)?.Remap!=.5f || pp.FieldBattle(9)?.Remap!=.5f)
            throw new Exception("Battle map preset by period");
        if (!new GalarGlare.Profile(0,0,1,1,0,1,0,.5f).TryBloom(out pass) || pass!=GalarGlare.Pass.Remap ||
            new GalarGlare.Profile(0,0,1,1,0,1,0,1).TryBloom(out _))
            throw new Exception("Zero threshold bypass applies only without remap");
        var controls=new GalarGlare.Controls(p);
        var plan=new GalarGlare.Plan(1280,720,controls);
        if (plan.Layers.Length!=7 || Math.Abs(plan.Exposure-Math.Sqrt(.5))>1e-6 ||
            plan.C14.X!=plan.Exposure || plan.C15.X!=1/64f || plan.C13.X!=2 || plan.C16.W!=p.Threshold ||
            Math.Abs(plan.Gain-6.72f)>1e-6) throw new Exception("Shield HDR extraction");
        int[] heights={180,180,90,45,23,12,6};
        for (int i=0;i<7;i++)
        {
            var layer=plan.Layers[i];
            if (layer.Height!=heights[i] || layer.Width!=(320>>Math.Max(0,i-1)) ||
                layer.Weights.Length!=(i==0 ? 3 : 5) || layer.Offsets[0]!=0 || layer.Weights[0].W!=1 ||
                Math.Abs(layer.Weights[0].X-(i==0 ? .362675f : .209391f))>.00001f)
                throw new Exception("Shield HDR glare level "+i);
            for (int j=1;j<layer.Weights.Length;j+=2)
                if (layer.Weights[j]!=layer.Weights[j+1] || layer.Offsets[j]!=-layer.Offsets[j+1] ||
                    layer.Offsets[j]<=j || layer.Offsets[j]>=j+1)
                    throw new Exception("Shield HDR bilinear tap "+j);
        }
        controls.Threshold=0; controls.Strength=0;
        if (plan.C16.W!=0 || plan.Gain!=0) throw new Exception("Shield glare did not follow scene controls");
        controls.Strength=p.Strength; controls.Threshold=p.Threshold;
        void Key(int reset,float strength,float threshold,int camera,float t)
        {
            var command=new byte[20];
            BitConverter.GetBytes(reset).CopyTo(command,0);
            BitConverter.GetBytes(strength).CopyTo(command,4);
            BitConverter.GetBytes(threshold).CopyTo(command,8);
            BitConverter.GetBytes(4).CopyTo(command,12);
            BitConverter.GetBytes(camera).CopyTo(command,16);
            controls.Add(TrinityArchive.Hash("EffGlareControl"),command,2,7,
                (_,run)=>run(),(start,end,run)=>{
                    if (start!=2 || end!=6) throw new Exception("Shield glare duration");
                    run(t);
                });
        }
        Key(0,7,0,0,.5f);
        if (controls.Strength!=4 || controls.Threshold!=.3f) throw new Exception("Shield glare easing");
        Key(0,1,2,1,1);
        if (controls.Strength!=4 || controls.Threshold!=.3f) throw new Exception("Shield secondary glare");
        Key(1,0,0,0,1);
        if (controls.Strength!=p.Strength || controls.Threshold!=p.Threshold) throw new Exception("Shield glare reset");
        foreach (GalarGlare.Pass id in Enum.GetValues<GalarGlare.Pass>())
        {
            var (vs,ps)=decoded.Program(id);
            if (vs.Index!=(int)id*2 || ps.Index!=vs.Index+1 || vs.Code.Length!=84 || ps.C1.Length!=4 ||
                BitConverter.ToInt32(ps.C1)!=ps.Index) throw new Exception("Shield TexUtil stage mismatch");
        }
        void Reject(Action f)
        {
            try { f(); throw new Exception("Invalid Shield glare data accepted"); }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { }
        }
        Reject(()=>GalarGlare.Decode(packet[..^1]));
        packet[^1]^=1;
        Reject(()=>GalarGlare.Decode(packet));
        Reject(()=>pp.Add(2,0,p));
        Field(31,BitConverter.SingleToInt32Bits(float.NaN));
        Reject(()=>GalarGlare.Profile.Read(data));
        fixture[table+256]^=1;
        Reject(()=>new GalarGlare().ReadPrograms(fixture));
        fixture[table+256]^=1;
        Encoding.ASCII.GetBytes("2147483647").CopyTo(fixture,table+224);
        Reject(()=>new GalarGlare().ReadPrograms(fixture));
    }
}
