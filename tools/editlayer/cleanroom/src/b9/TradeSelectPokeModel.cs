public partial class TradeSelectPokeModel
{
    // Both players have agreed and the box is closed: announce what is traded, then report ready.
    private void BoxCloseComplete()
    {
        _SetBoxData?.Invoke(SettingBoxPokeData(selectPokemon));
        _SetTargetSelectPokeData?.Invoke(targetPokemonParam);

        // Last, because the trade can start from here on.
        MyReadyOk();
    }
}
