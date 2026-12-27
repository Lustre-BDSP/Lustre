#if !SWITCH
// -pcinput commands for the time of day (PcDaylight, PcGameClock).
//   daytime state                       the hour, the period, where the light comes from, its strength and the shadows' strength
//   daytime places                      every different set of directions in the map list, and how many places have it
//   daytime skip <0..24>                the game's own clock goes ahead to that hour (option "clock" on)
//   daytime clock <seconds> <factor>    over that many real seconds the game's time goes that many times as fast (2 % off at most)
//   daytime berry <place>               plants and waters a Cheri Berry there, then its minutes are logged
//   daytime honey <tree>                honey on that tree
//   daytime grown <place> <min> <max>   that berry has this many minutes; daytime sweet <tree> <min> <max> the same for a honey tree
//   daytime turn <seconds>              the light's direction over that time: its smallest and largest step from one picture to the next
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static DateTime dayFrom;
        static double dayReal;
        static Vector3 turnLast;
        static float turnLeast, turnMost, turnAll;
        static int turnFrames;

        static string N(float v) { return v.ToString("F1", CultureInfo.InvariantCulture); }

        static bool DaytimeStep(string[] a, float t)
        {
            switch (a[1])
            {
                case "state":
                {
                    var env = EnvironmentController.global;
                    var light = env.GetComponent<Light>();
                    var (from, to, weight) = PcDaylight.Mix(GameManager.elapsedTimeOfDay);
                    Log("daytime: " + GameManager.elapsedTimeOfDay.ToString("F2", CultureInfo.InvariantCulture) + " " + GameManager.currentPeriodOfDay + ", " + GameManager.nowTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                        + ", moving sun " + PcDaylight.On + " (" + from + " > " + to + " " + weight.ToString("F2", CultureInfo.InvariantCulture) + "), pitch " + N(env.parameters.PitchYaw.x) + " yaw " + N(env.parameters.PitchYaw.y)
                        + ", strength " + env.parameters.LightIntensity.ToString("F2", CultureInfo.InvariantCulture) + " color " + env.parameters.LightColor + ", shadows " + (light != null ? light.shadowStrength.ToString("F2", CultureInfo.InvariantCulture) : "-"));
                    return true;
                }
                case "places":
                {
                    var all = new Dictionary<string, (int n, string first, int still)>();
                    foreach (var zone in GameManager.mapInfo.ZoneData)
                    {
                        if (zone == null || zone.RenderSettings == null) continue;
                        string key = "";
                        foreach (PeriodOfDay p in Enum.GetValues(typeof(PeriodOfDay))) key += " " + N(zone.RenderSettings[p].LightYaw) + "/" + N(zone.RenderSettings[p].LightPitch);
                        all.TryGetValue(key, out var had);
                        all[key] = (had.n + 1, had.first ?? zone.ZoneID + " " + zone.RenderSettings.name, had.still + (zone.FixedTime ? 1 : 0));
                    }
                    foreach (var one in all) Log("daytime places: " + one.Value.n + " (" + one.Value.still + " with a fixed time), first " + one.Value.first + ", yaw/pitch morning to midnight" + one.Key);
                    return true;
                }
                case "skip":
                    Check(PcGameClock.On, "daytime skip: the game's own clock is on");
                    PcGameClock.SkipTo(F(a[2]));
                    return true;
                case "clock":
                {
                    if (t == 0f) { dayFrom = PcGameClock.Now; dayReal = Time.realtimeSinceStartupAsDouble; }
                    if (t < F(a[2])) return false;
                    double real = Time.realtimeSinceStartupAsDouble - dayReal, game = (PcGameClock.Now - dayFrom).TotalSeconds;
                    Check(Math.Abs(game / real / F(a[3]) - 1) < .02, "daytime clock: " + game.ToString("F1") + " s in " + real.ToString("F1") + " s, " + (game / real).ToString("F2") + " times");
                    return true;
                }
                case "hour":        // daytime hour <from> <to> [own|host]: the game's time of day, and whose it is
                {
                    double hour = PcTime.Now.TimeOfDay.TotalHours;
                    bool whose = a.Length < 5 || PcGameClock.Guest == (a[4] == "host");
                    Check(hour >= F(a[2]) && hour <= F(a[3]) && whose, "daytime hour: " + hour.ToString("F2") + (PcGameClock.Guest ? " (the host's)" : " (own)"));
                    return true;
                }
                case "berry":
                    KinomiWork.PlantKinomi(I(a[2]), (global::Pml.ItemNo)149);
                    KinomiWork.GiveWater(I(a[2]));
                    return true;
                case "honey": HoneyWork.Spread(I(a[2])); return true;
                case "grown":
                {
                    var berry = KinomiWork.GetGrow(I(a[2]));
                    Check(berry.minutes >= I(a[3]) && berry.minutes <= I(a[4]), "daytime grown: berry " + a[2] + " has " + berry.minutes + " minutes (" + KinomiWork.CalcGrowPhase(berry) + ")");
                    return true;
                }
                case "sweet":
                {
                    var tree = HoneyWork.GetHoneyDataByIndex(I(a[2]));
                    Check(tree.Spreaded && tree.Minutes >= I(a[3]) && tree.Minutes <= I(a[4]), "daytime sweet: tree " + a[2] + " has " + tree.Minutes + " minutes, honey " + tree.Spreaded);
                    return true;
                }
                case "turn":
                {
                    var now = EnvironmentController.global.transform.forward;
                    if (t == 0f) { turnLeast = 1e9f; turnMost = turnAll = 0f; turnFrames = 0; }
                    else
                    {
                        float step = Vector3.Angle(turnLast, now);
                        turnLeast = Mathf.Min(turnLeast, step); turnMost = Mathf.Max(turnMost, step); turnAll += step; turnFrames++;
                    }
                    turnLast = now;
                    if (t < F(a[2])) return false;
                    Log("daytime turn: " + turnAll.ToString("F3") + " degrees in " + turnFrames + " pictures, steps " + turnLeast.ToString("F4") + " to " + turnMost.ToString("F4"));
                    return true;
                }
            }
            throw new FormatException("daytime " + a[1]);
        }
    }
}
#endif
