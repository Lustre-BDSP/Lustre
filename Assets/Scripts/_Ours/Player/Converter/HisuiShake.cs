// PC platform layer: Legends Arceus battle camera shake.
using System;
using System.Numerics;

namespace PcConvert
{
    /// <summary>The camera shake of one move: a swing along an axis and a random drift, both at 30 steps a second.</summary>
    internal sealed class HisuiShake
    {
        // The field camera owns a global random stream. Use its generator
        // with independent per-move state so stacked cameras share one roll
        // without consuming any gameplay randomness.
        ulong low,high;
        internal HisuiShake(ulong seed)
        {
            low=seed;
            high=0x9e3779b97f4a7c15UL;
        }

        float Roll(float radius)
        {
            ulong sum=unchecked(low+high);
            high^=low;
            low=((low<<24)|(low>>40))^high^(high<<16);
            high=(high<<37)|(high>>27);
            return (float)sum*(1f/18446744073709551616f)*(2*radius)-radius;
        }

        // The last frame worked out and its result: several cameras ask for the same frame.
        int current = -1;
        Vector3 shown;

        // Swing: back and forth along one direction, in legs of equal length.
        bool swinging;
        Vector3 direction;
        float strength;
        int swingTicks, swingEasing;
        int legLength, legFrame;
        float legFrom, legTo;
        float nextSide;
        bool lastLeg;

        // Frame at which the shake is told to stop, and whether it came while the swing ran.
        int stopFrame;
        bool stopping;

        // Fade of the swing's strength; nothing to do once fadeFrame has reached fadeLength.
        int fadeLength, fadeFrame;
        float fadeFrom, fadeTo;
        bool fadeEaseOut;

        // Random part: from one random point to the next, in steps of equal length.
        bool wandering;
        Vector3 reach;
        int stepLength, stepFrame;
        Vector3 stepFrom, stepTo;
        bool lastStep;
        int reachFadeLength, reachFadeFrame;

        internal void Start(int frame, int until, Vector3 axis, float amplitude, int ticks, int easing, Vector3 random)
        {
            if (ticks < 1) return;
            AdvanceTo(frame - 1);

            float length = axis.Length();
            swinging = true;
            direction = length > 0 ? axis / length : Vector3.Zero;
            strength = amplitude;
            swingTicks = ticks;
            swingEasing = easing;
            legLength = ticks / 2 + ticks % 2;
            legFrame = 0;
            legFrom = 0;
            legTo = amplitude;
            nextSide = -1;
            lastLeg = false;
            stopFrame = until;
            stopping = false;
            fadeLength = fadeFrame = 0;

            // Below two ticks a random step would have no frames.
            if (ticks < 2 || !(random.LengthSquared() > 1.1920929e-7f)) return;
            wandering = true;
            reach = Vector3.Abs(random);
            stepLength = ticks / 2;
            // As if a step to 0 had just ended, so the next frame picks the first point.
            stepFrame = stepLength;
            stepTo = Vector3.Zero;
            lastStep = false;
            reachFadeLength = reachFadeFrame = 0;
        }

        internal void Fade(int frame, int length, float target, bool easeOut)
        {
            if (length < 1) return;
            AdvanceTo(frame - 1);

            if (swinging)
            {
                fadeLength = length;
                fadeFrame = 0;
                fadeFrom = strength;
                fadeTo = target;
                fadeEaseOut = easeOut;
            }
            if (wandering)
            {
                reachFadeLength = length;
                reachFadeFrame = 0;
            }
        }

        internal Vector3 Sample(int frame)
        {
            AdvanceTo(frame);
            return shown;
        }

        void AdvanceTo(int frame)
        {
            while (current < frame)
            {
                if (!swinging && !wandering)
                {
                    // Nothing can begin by itself, so a long rest needs no counting.
                    current = frame;
                    shown = Vector3.Zero;
                    return;
                }
                current++;
                // The swing goes first: it notices the stop frame, which the random part obeys at once.
                Vector3 swing = NextSwing();
                shown = swing + NextWander();
            }
        }

        Vector3 NextSwing()
        {
            if (!swinging) return Vector3.Zero;

            if (legFrame == legLength)
            {
                legFrame = 0;
                legFrom = legTo;
                legTo = stopping ? 0 : nextSide * strength;
                nextSide = -nextSide;
                lastLeg = stopping;
            }
            legFrame++;
            bool legDone = legFrame == legLength;
            float place = legDone ? legTo : legFrom + (legTo - legFrom)
                * NatDexMoveMedia.HisuiParticleEase(swingEasing, 2f * legFrame / swingTicks);

            // Both of these come after the leg was set up: they count from the next leg on.
            if (current == stopFrame) stopping = true;
            bool fadedOut = NextStrength();

            if (fadedOut || (legDone && lastLeg)) swinging = false;
            return direction * place;
        }

        // Returns true on the frame that completes a fade to nothing.
        bool NextStrength()
        {
            if (fadeFrame >= fadeLength) return false;
            fadeFrame++;
            if (fadeFrame == fadeLength)
            {
                strength = fadeTo;
                return fadeTo <= 0;
            }
            float share = (float)fadeFrame / fadeLength;
            if (fadeEaseOut) share = 1 - (1 - share) * (1 - share);
            strength = fadeFrom + (fadeTo - fadeFrom) * share;
            return false;
        }

        Vector3 NextWander()
        {
            if (!wandering) return Vector3.Zero;

            bool fading = reachFadeLength > 0;
            if (fading) reachFadeFrame++;

            if (stepFrame == stepLength)
            {
                int fadeLeft = reachFadeLength - reachFadeFrame;
                stepFrame = 0;
                stepFrom = stepTo;
                // A fade that would end within this step ends with it.
                lastStep = stopping || (fading && fadeLeft <= stepLength);
                stepTo = lastStep ? Vector3.Zero
                    : RandomPoint(fading ? reach * ((float)fadeLeft / reachFadeLength) : reach);
            }
            stepFrame++;
            if (stepFrame == stepLength)
            {
                if (lastStep) wandering = false;
                return stepTo;
            }
            return stepFrom + (stepTo - stepFrom) * NatDexMoveMedia.ScriptEase(3, (float)stepFrame / stepLength);
        }

        Vector3 RandomPoint(Vector3 limit)
        {
            float x = Roll(limit.X);
            float y = Roll(limit.Y);
            float z = Roll(limit.Z);
            return new Vector3(x, y, z);
        }
    }
}
