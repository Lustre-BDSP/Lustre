// MANUAL (edit layer, uDPR - PcIntDiv): PokemonStatusMarkSetting.OnUpdate - uDPR makes the two remainders that step the selection
// around its ends safe (the Switch's results for a zero divisor). In the generated body both share one guarded division, which
// graft's check_divs proves, so nothing is inserted (descriptor only).
