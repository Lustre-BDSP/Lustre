// MANUAL (edit layer, OURS): the rule check of a link battle (Udpr.Multiplayer.MpTeamCheck). In the team choice the "ready" that
// takes everybody to the next screen waits until all games agree about the Pokemon in the teams. When they do not, the player reads which
// one and why, and stands before the team choice again.
internal static class patch_BattleMatchingManager_m232
{
	static global::BattleMatchingManager current;

	/// <summary>True: held back for now.</summary>
	public static bool Ready__m232(global::BattleMatchingManager self)
	{
		if (self._currentState != global::BattleMatchingManager.MatchingState.SelectBattleTeam) return false;
		current = self;
		global::Udpr.Multiplayer.MpTeamCheck.BackToTeams = Back;
		global::Udpr.Multiplayer.MpTeamCheck.WaitAgain = Wait;
		return global::Udpr.Multiplayer.MpTeamCheck.Hold(self.SendReadyData);
	}

	// (from the first frame of the choice on: another player's team can be refused before this player has chosen)
	public static void Setup__m232(global::BattleMatchingManager self, global::BattleMatchingManager.MatchingState state)
	{
		if (state != global::BattleMatchingManager.MatchingState.SelectBattleTeam) return;
		current = self;
		global::Udpr.Multiplayer.MpTeamCheck.BackToTeams = Back;
	}

	static bool Choosing(global::BattleMatchingManager m) =>
		m != null && m == current && m._currentState == global::BattleMatchingManager.MatchingState.SelectBattleTeam && m._battleMatchingUI != null && !m._selectBattleTeam._closed;

	static void Wait()
	{
		if (!Choosing(current)) return;
		current._selectBattleTeam._readyProgressTime = 0f;
		current._selectBattleTeam._ready = true;
	}

	// (the original takes no team back once all are in, so its text for that moment would stay: this player reads that the others are waited for)
	public static void TakenBack__m232(global::Dpr.UI.BattleMatchingSelectBattleTeam self, int stationIndex)
	{
		if (self._currentState != global::Dpr.UI.BattleMatchingSelectBattleTeam.State.Wait || self._openingWindow || global::Dpr.BattleMatching.BattleMatchingWork.pokemonParams == null) return;
		self.SetPreparationIconReady();        // (the game's own: badges of who is ready and the text that fits)
	}

	static bool Back(string text, bool onlyMe)
	{
		var m = current;
		if (!Choosing(m) || m._selectBattleTeam._currentState != global::Dpr.UI.BattleMatchingSelectBattleTeam.State.Wait) return false;
		var choice = m._selectBattleTeam;
		var players = global::Dpr.BattleMatching.BattleMatchingWork.playerDataList;
		for (int n = 0; n < players.Length; n++)
		{
			var p = players[n];
			if (p == null || onlyMe && p.stationIndex != global::Dpr.BattleMatching.BattleMatchingWork.stationIndex) continue;
			p.battleTeam = null;
			p.battleTeamNum = 0;
			m._battleMatchingUI.ShowPreparationIconWait(n);        // (the badges say who is ready)
		}
		if (onlyMe) m.SendCancelPokemonData();
		if (choice._openingWindow) m._battleMatchingUI.CloseContextMenu();        // (this player was being asked whether to leave)
		global::Dpr.BattleMatching.BattleMatchingWork.pokemonParams = null;
		global::Dpr.BattleMatching.BattleMatchingWork.battleTeamIndex = -1;
		choice._ready = false;
		choice._openingWindow = true;           // (no input for the choice while the text is up)
		m._battleMatchingUI.CloseMessageWindow();
		global::Nuzlocke.NzText.Show(text, () =>
		{
			choice._openingWindow = false;
			if (Choosing(m)) choice.Setup(m._battleMatchingUI);
		}, null, true);
		return true;
	}
}
