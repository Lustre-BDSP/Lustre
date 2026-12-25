// PC platform layer: how far Lustre stands back for a Legends Arceus move. Our own code.
//
// Arceus's move scripts have no camera: the player's own field camera keeps circling the trainer, and a Pokémon in its way is
// faded out. BDSP has no such camera, so these moves keep its view from behind the battler. That view is close: a large
// battler covers its target, and effects sized for the field fill the picture. When the nearer battler takes more than half
// the picture or covers the other one, step back to the source's distance and, if it still covers it, around the pair.
using System;

namespace PcConvert
{
    internal static class HisuiFraming
    {
        // bin/field/camera/camera_table.bin, "Field": the middle orbit is 3 m up and 3.5 m out from the trainer, lens 50.
        // The Pokémon stands beyond the trainer, so the source never shows one from nearer than this.
        internal const float Height=3,Radius=3.5f,Lens=50;

        /// <summary>The distance at which this lens shows a body as large as the source does from its middle orbit.</summary>
        internal static float Distance(float slope) =>
            MathF.Sqrt(Height*Height+Radius*Radius)*MathF.Tan(Lens*MathF.PI/360)/slope;

        /// <summary>A body's rectangle on the picture, -1 to 1 on both axes.</summary>
        internal struct Box
        {
            internal float Left,Right,Bottom,Top;
            bool any;

            internal void Add(float x,float y,float z,float slope,float aspect)
            {
                z=MathF.Max(z,.05f)*slope;
                x/=z*aspect; y/=z;
                if (!any) { Left=Right=x; Bottom=Top=y; any=true; return; }
                Left=MathF.Min(Left,x); Right=MathF.Max(Right,x);
                Bottom=MathF.Min(Bottom,y); Top=MathF.Max(Top,y);
            }

            internal bool Large => Right-Left>1 || Top-Bottom>1;
            // Its middle column behind the other body: which part of it shows does not matter then.
            internal bool Hides(in Box other)
            {
                float x=(other.Left+other.Right)*.5f,y=(other.Bottom+other.Top)*.5f;
                return x>Left && x<Right && y>Bottom && y<Top;
            }
        }
    }
}
