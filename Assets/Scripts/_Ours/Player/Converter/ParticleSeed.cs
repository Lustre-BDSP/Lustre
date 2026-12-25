using System;

namespace PcConvert
{
    // Violet's emitter random numbers, for the emitters that author their seed
    // themselves: their births are the same every time. The
    // light behind a Terastallizing Pokemon's crystal is one, purple and teal
    // rays with dark gaps in the same places in every battle.
    //
    // Violet seeds the emitter, then draws its pose, six
    // values. An emission draws one for the rate, one for the
    // burst and one for the next interval (three
    // more in one mode). Each birth's draws come between them. Every
    // draw counts, used or not.
    internal sealed class ParticleSeed
    {
        internal readonly struct Birth
        {
            internal readonly float Speed,Dynamics;
            internal readonly (float x,float y,float z) Scale;
            internal readonly int LifePercent;      // taken off the life, whole percents
            internal readonly (float x,float y,float z,float w) Random;
            internal Birth(float speed,(float,float,float) scale,float dynamics,int life,(float,float,float,float) random)
            {
                Speed=speed; Scale=scale; Dynamics=dynamics; LifePercent=life; Random=random;
            }
        }

        readonly TrinityParticles.Emitter source;
        uint state;

        // Violet's banks only. A shape draws its own points first and a rate
        // that varies skips emissions: those keep the player's streams.
        internal static ParticleSeed For(TrinityParticles.Emitter source)=>
            source.SeedMode==2 && source.Volume==0 && source.SteadyRate
                ? new ParticleSeed(source) : null;

        internal static uint Authored(uint seed)=>unchecked(seed*0xdfdc1c35u);

        ParticleSeed(TrinityParticles.Emitter source)
        {
            this.source=source;
            state=Authored(source.AuthoredSeed);
            Skip(6);
        }

        uint Next()
        {
            uint value=state;
            state=unchecked(value*0x41c64e6du+0x3039u);
            return value;
        }
        float Unit()=>Next()*2.3283064e-10f;
        void Skip(int count) { while (count-->0) Next(); }

        // Births arrive in emission order: first and last mark their burst.
        internal Birth Draw(bool first,bool last)
        {
            if (first) Skip(2);
            if (source.HorizontalSpeed!=0) Skip(2);
            float speed=Unit();
            if (source.SpreadCone!=0) Skip(2);
            float x=Unit();
            var axes=source.ScaleRandomAxes;
            var scale=source.ScaleRandomPerAxis ? (1-axes.x*x,1-axes.y*Unit(),1-axes.z*Unit())
                : (1-axes.x*x,1-axes.x*x,1-axes.x*x);
            float dynamics=Unit();
            int life=source.InfiniteLife ? 0 : (int)((ulong)Next()*(ulong)Math.Max(0,source.LifeRandomPercent)>>32);
            var random=(Unit(),Unit(),Unit(),Unit());
            if (last) Skip(source.RedrawsPose ? 4 : 1);
            return new Birth(TrinityParticles.SpeedFactor(source.SpeedRandom,speed),scale,
                TrinityParticles.Dynamics(source.DynamicsRandom,dynamics),life,random);
        }
    }
}
