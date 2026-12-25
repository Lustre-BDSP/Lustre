#if !SWITCH
// "No levels mode" (Pokemon Infinite Fusion's; the game option "nolevels", every game):
// every Pokemon's stats - the player's and every opponent's - are worked out at one level set by the badges instead of its
// own: Infinite Fusion's 6 + 5.8 x badges, rounded up, at most 100 (6 with none, 53 with eight). Its level still rises (moves,
// evolution, the level shown); only the stats ignore it. CoreParam's stat functions ask StatLevel. Stats are kept in each
// Pokemon, so the party's are worked out again when the option or the badge count changes (checked twice a second); new
// Pokemon (wild, trainers) get them as they are made.
using UnityEngine;

public static class PcNoLevels
{
	const float PerBadge = 5.8f, Base = 6f;
	static bool s_on;
	static int s_badges = -1;
	static float s_next;
	static bool s_pending;	// the party's stats still have to be worked out for the current option / badges (a failed Recalc retries)

	// (a Match option: in a multiplayer session the session's value - PcGameOptions.EffectiveIndex - so both sides' stats agree)
	public static bool On => global::PcPlatform.PcGameOptions.EffectiveIndex("nolevels") == 1;

	public static int Badges()
	{
		int n = 0;
		try { for (int i = 0; i < 8; i++) if (global::BadgeWork.IsGet(i)) n++; }
		catch (System.Exception) { }
		return n;
	}

	public static byte LevelFor(int badges) => (byte)Mathf.Min(100, Mathf.CeilToInt(badges * PerBadge + Base));

	/// <summary>The level stats are worked out at.</summary>
	public static byte StatLevel(byte own)
	{
		if (!s_on) return own;
		return LevelFor(s_badges < 0 ? Badges() : s_badges);
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	static void Install()
	{
		SmartPoint.AssetAssistant.Sequencer.update -= Update;
		SmartPoint.AssetAssistant.Sequencer.update += Update;
	}

	static void Update(float dt)
	{
		if (Time.realtimeSinceStartup < s_next) return;
		s_next = Time.realtimeSinceStartup + 0.5f;
		bool on;
		int badges;
		try { on = On; badges = on ? Badges() : -1; }
		catch (System.Exception) { return; }
		if (on == s_on && badges == s_badges && !s_pending) return;
		// StatLevel reads these, so they are set before the party is worked out; a failed Recalc leaves the work pending
		s_on = on;
		s_badges = badges;
		s_pending = !Recalc();
	}

	/// <summary>Battle (as Infinite Fusion's mode does): with the mode on the
	/// level number and its "Lv" mark - the given objects and any sibling named like a level mark - are hidden; off, shown.</summary>
	public static void ShowLevel(params Component[] parts)
	{
		bool show = !On;
		foreach (var c in parts)
		{
			if (c == null) continue;
			c.gameObject.SetActive(show);
			var parent = c.transform.parent;
			if (parent == null) continue;
			for (int i = 0; i < parent.childCount; i++)
			{
				var t = parent.GetChild(i);
				string n = t.name.ToLowerInvariant();
				if (t != c.transform && (n.StartsWith("lv") || n.Contains("_lv") || n.Contains("level"))) t.gameObject.SetActive(show);
			}
		}
	}

	/// <summary>The party's stats again (the option or the badges changed). True when every member was worked out; false (no
	/// party yet, or a member threw) so that Update tries again.</summary>
	public static bool Recalc()
	{
		try
		{
			var party = global::PlayerWork.playerParty;
			if (party == null) return false;
			for (uint i = 0; i < party.GetMemberCount(); i++)
				party.GetMemberPointer(i)?.RecalculateCalcData();
			Debug.Log("[PcNoLevels] " + (s_on ? "on: stats at level " + LevelFor(s_badges) + " (" + s_badges + " badges)" : "off") + " - the party's stats worked out again");
			return true;
		}
		catch (System.Exception e) { Debug.LogWarning("PcNoLevels: " + e.Message); return false; }
	}
}
#endif
