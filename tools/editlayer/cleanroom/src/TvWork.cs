// Clean-room implementation (pilot 2, batch 2). Written from specs/TvWork.MakeDailyTopic.spec.md and
// interface/TvWork.interface.md only.
// Round 2: RANDOMGROUP / RANDOMGROUP_NAME member names carry their prefix and live in DPData; EvWork is Dpr.EvScript.EvWork.
using System.Collections.Generic;
using Pml;
using DPData;

public static partial class TvWork
{
    public static void MakeDailyTopic()
    {
        // Group introduction.
        var groups = new List<RANDOMGROUP>();
        for (int g = (int)RANDOMGROUP.RANDOMGROUP_MYUSE; g <= (int)RANDOMGROUP.RANDOMGROUP_DATA9; g++)
        {
            if (RandomGroupWork.ExistCheck((RANDOMGROUP)g))
                groups.Add((RANDOMGROUP)g);
        }
        if (groups.Count > 0)
        {
            RANDOMGROUP chosenGroup = groups[UnityEngine.Random.Range(0, groups.Count)];
            string groupName = RandomGroupWork.GetNamePtr(chosenGroup, RANDOMGROUP_NAME.RANDOMGROUP_NAME_GROUP);
            string leaderName = RandomGroupWork.GetNamePtr(chosenGroup, RANDOMGROUP_NAME.RANDOMGROUP_NAME_LEADER);
            GroupSyoukai(UnityEngine.Random.Range(0, 18), groupName, leaderName);
        }

        // Weather report.
        ZoneID[] reportZones = WeatherReportZone;
        if (reportZones != null && reportZones.Length > 0)
        {
            ZoneID drawnZone = reportZones[UnityEngine.Random.Range(0, reportZones.Length)];
            var zoneData = GameManager.mapInfo[(int)drawnZone];
            SYS_WEATHER weather = CalendarEnc.CalEnc_GetWeather(zoneData.ZoneID, zoneData.Weather, SystemTimeWork.IsPenalty());
            int reportNo;
            switch (weather)
            {
                case SYS_WEATHER.SUNNY: reportNo = UnityEngine.Random.Range(1, 5); break;
                case SYS_WEATHER.CLOUDINESS: reportNo = 5; break;
                case SYS_WEATHER.RAIN: reportNo = 6; break;
                case SYS_WEATHER.STRAIN: reportNo = 7; break;
                case SYS_WEATHER.SPARK: reportNo = 11; break;
                case SYS_WEATHER.SNOW: reportNo = 8; break;
                case SYS_WEATHER.SNOWSTORM: reportNo = 9; break;
                case SYS_WEATHER.SNOWSTORM_H: reportNo = 10; break;
                case SYS_WEATHER.DIAMONDDUST: reportNo = 12; break;
                default: reportNo = -1; break;
            }
            if (reportNo >= 0)
                WeatherReport(reportNo, (int)drawnZone);
        }

        // Mass outbreak.
        MakeTairyouhasseiTopic();

        // Type match-up (AboutAffinityID: NONE 0, NORMAL 1, ADVANTAGE 2, DISADVANTAGE 3).
        int attackType = UnityEngine.Random.Range(0, 18);
        int defendType = UnityEngine.Random.Range(0, 18);
        var affinity = global::Pml.Battle.TypeAffinity.TCalcAffinityAbout((PokeType)attackType, (PokeType)defendType, false);
        int aisyou;
        switch ((int)affinity)
        {
            case 0: aisyou = 4; break;
            case 1: aisyou = 2; break;
            case 2: aisyou = 1; break;
            case 3: aisyou = 3; break;
            default: aisyou = 2; break;
        }
        PokemonAisyou(aisyou, attackType, defendType);

        // Berry report.
        var seededPlaces = new List<int>();
        int placeCount = KinomiWork.GetPlaceDataCount();
        for (int growIndex = 0; growIndex < placeCount; growIndex++)
        {
            int placeIndex = KinomiWork.GrowIndexToPlaceIndex(growIndex);
            var placeData = KinomiWork.GetPlaceData(placeIndex);
            if (placeData.SeedStartFlag < global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYSFLAG_END && FlagWork.GetSysFlag(placeData.SeedStartFlag))
                seededPlaces.Add(placeIndex);
        }
        if (seededPlaces.Count > 0)
        {
            int place = seededPlaces[UnityEngine.Random.Range(0, seededPlaces.Count)];
            int state;
            switch (KinomiWork.CalcGrowPhase(KinomiWork.GetGrow(place)))
            {
                case KinomiWork.GrowPhase.Empty:
                case KinomiWork.GrowPhase.Seed: state = 5; break;
                case KinomiWork.GrowPhase.Sprout: state = 4; break;
                case KinomiWork.GrowPhase.Trunk: state = 3; break;
                case KinomiWork.GrowPhase.Flower: state = 2; break;
                case KinomiWork.GrowPhase.Fruit: state = 1; break;
                default: state = -1; break;
            }
            if (state >= 0)
            {
                var placeData = KinomiWork.GetPlaceData(place);
                if (placeData != null)
                    KinomiJouhou(state, (int)placeData.ZoneID);
            }
        }

        // Wild Pokemon holding an item (ours: up to the last species in use).
        var candidates = new List<MonsNo>();
        var candidateItems = new List<ushort>();
        int limit = global::Pml.MonsLimit.Max;
        for (int no = 1; no < limit; no++)
        {
            var personal = global::Pml.Personal.PersonalSystem.GetPersonalData((MonsNo)no, 0);
            if (personal.chihou_zukan_no == 0)
                continue;
            if (System.Array.IndexOf(IgnoreDouguMotteruYasei, (int)personal.chihou_zukan_no) >= 0)
                continue;
            if (personal.item2 == 0)
                continue;
            candidates.Add((MonsNo)no);
            candidateItems.Add(personal.item2);
        }
        if (candidates.Count > 0)
        {
            int pick = UnityEngine.Random.Range(0, candidates.Count);
            DouguMotteruYasei(candidates[pick], (ItemNo)candidateItems[pick]);
        }
    }
}
