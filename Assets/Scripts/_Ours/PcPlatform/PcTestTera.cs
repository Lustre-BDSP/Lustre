#if !SWITCH
// Tests of the Tera type each Pokemon has of its own (PcTest op "teratype").
//   teratype make <species> <level> <form> <1|2>    a new party member whose type without a stored one is its first / second
//   teratype is <slot 1-6> <type | -1> [empty|stored|newer|foreign] [<first type>]
//   teratype set <slot> <type> [no]                 a stored type ("no": it must be refused)
//   teratype bytes <slot> <b0> <b1> <b2> <b3>       any four bytes
//   teratype boss <species> <type>                  a caught raid boss's copy joins the party
//   teratype form <slot> <form>                     a lasting form change as the menus do it
//   teratype shedinja <slot>                        Nincada evolves and Shedinja joins, the game's way
//   teratype box <slot>, teratype daycare <slot>    there and back again: the same 328 bytes
//   teratype active <client> <type | -1>            in a battle: the type that client's first battler is Terastallized into
//   teratype summary <slot>                         the Pokemon's summary, its first page, as the party menu opens it
//   teratype shards <type> <count>                  that many shards of a type into the Bag; what fits: "... <count> <what must have gone in>"
//   teratype won <type> <normal|hard>               what a won raid gives
//   teratype glow <type|off> [<size of the light> [<prism+core+parts>]]   the Pokemon walking behind the player shown as a wild Terastallized one
//   teratype look <distance> <height>               the camera of "viewcam" goes in front of that Pokemon
//   teratype none                                   no Pokemon of the party and the boxes has anything in the four bytes
using System;
using NatDex;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static byte[] Core(global::Pml.PokePara.PokemonParam p)
        {
            var b = new byte[TeraTypeRecord.Size];
            p.Serialize_Core(b);
            return b;
        }

        static bool TeraTypeStep(string[] a)
        {
            global::Pml.PokePara.PokemonParam P(int i) => PlayerWork.playerParty.GetMemberPointer((uint)(I(a[i]) - 1));
            string what = string.Join(" ", a);
            switch (a[1])
            {
                case "make":
                {
                    for (int n = 0; n < 200; n++)
                    {
                        var p = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[2]), (ushort)I(a[3]), (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                        if (I(a[4]) > 0) p.ChangeFormNo((ushort)I(a[4]), null);
                        if (TeraTypeRecord.Default(p.GetPersonalRnd(), 1, 2) != I(a[5])) continue;
                        global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(p, PlayerWork.playerStatus, PlayerWork.zoneID);
                        Check(TeraTypes.Stored(p).State == TeraTypeRecord.State.Empty && PlayerWork.playerParty.AddMember(p), what + ": types " + p.GetType1() + " " + p.GetType2() + ", its own " + TeraTypes.Of(p));
                        return true;
                    }
                    Check(false, what);
                    return true;
                }
                case "is":
                {
                    var e = TeraTypes.Stored(P(2));
                    int now = TeraTypes.Of(P(2));
                    Check(now == I(a[3]) && (a.Length < 5 || string.Equals(e.State.ToString(), a[4], StringComparison.OrdinalIgnoreCase)) && (a.Length < 6 || e.First == I(a[5])),
                        what + ": species " + (int)P(2).GetMonsNo() + " form " + P(2).GetFormNo() + " has " + now + ", " + e.State + ", first " + e.First);
                    return true;
                }
                case "set":
                {
                    var before = Core(P(2));
                    bool done = TeraTypes.Set(P(2), I(a[3])), refused = a.Length > 4;
                    Check(done != refused && (!refused || before.AsSpan().SequenceEqual(Core(P(2)))), what + ": " + done);
                    return true;
                }
                case "bytes":
                    Check(TeraTypes.Write(P(2), new[] { (byte)I(a[3]), (byte)I(a[4]), (byte)I(a[5]), (byte)I(a[6]) }), what);
                    return true;
                case "boss":
                {
                    var p = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[2]), 75, (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(p, PlayerWork.playerStatus, PlayerWork.zoneID);
                    RaidBattle.Keep(p, I(a[3]));
                    Check(PlayerWork.playerParty.AddMember(p), what);
                    return true;
                }
                case "active":
                {
                    var user = MegaMain()?.m_battleEnvForClient?.m_pokecon?.GetPartyData((byte)I(a[2]))?.GetMemberDataConst(0);
                    int now = user == null ? -2 : TeraCommands.ActiveType(user);
                    Check(now == I(a[3]), what + ": is " + now);
                    return true;
                }
                case "shards":
                {
                    int put = TeraShards.Give(I(a[2]), I(a[3]));
                    Check(put == I(a[a.Length - 1]), what + ": " + put + " put in, item " + TeraShards.Item(I(a[2])) + " " + ItemWork.GetItemInfo(TeraShards.Item(I(a[2])))?.Name);
                    return true;
                }
                case "won":
                    TeraShards.Won(I(a[2]), a[3] == "hard" ? RaidTable.Difficulty.Hard : RaidTable.Difficulty.Normal);
                    Log(what);
                    return true;
                case "look":
                {
                    var at = FieldManager.fwMng?.GetPartnerPokeController()?.model?.entity?.transform;
                    Check(at != null && viewCam != null, what);
                    if (at == null || viewCam == null) return true;
                    var middle = at.position + UnityEngine.Vector3.up * F(a[3]);
                    viewCam.transform.position = middle + (at.forward + at.right * 0.7f).normalized * F(a[2]) + UnityEngine.Vector3.up * F(a[2]) * 0.25f;
                    viewCam.transform.LookAt(middle);
                    return true;
                }
                case "glow":
                {
                    var model = FieldManager.fwMng?.GetPartnerPokeController()?.model?.entity;
                    if (model != null && a[2] == "off") PcTeraGlow.Detach(model.gameObject);
                    else
                    {
                        var camera = viewCam != null ? viewCam : UnityEngine.Camera.main;      // (it is drawn for one camera)
                        var glow = model == null ? null : PcTeraGlow.Attach(model.gameObject, I(a[2]), camera, a.Length > 3 ? F(a[3]) : 1f, a.Length > 4 ? a[4] : "prism");
                        Check(glow != null, what + ": camera " + camera?.name + ", model " + model?.name + ", size " + model?.transform.lossyScale);
                    }
                    return true;
                }
                case "summary":
                {
                    var param = new global::Dpr.UI.PokemonStatusWindow.Param { selectIndex = I(a[2]) - 1 };
                    for (int i = 0; i < PartyCount(); i++) param.pokemonParams.Add(PlayerWork.playerParty.GetMemberPointer((uint)i));
                    global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.PokemonStatusWindow>(UIWindowID.POKEMON_STATUS).Open(param, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                    Log(what);
                    return true;
                }
                case "form":
                    P(2).ChangeFormNo((ushort)I(a[3]), null);
                    Check(P(2).GetFormNo() == I(a[3]), what + ": types " + P(2).GetType1() + " " + P(2).GetType2());
                    return true;
                case "shedinja":
                {
                    var from = P(2);
                    var copy = new global::Pml.PokePara.PokemonParam();
                    copy.CopyFrom(from);
                    copy.ChangeMonsNo(global::Pml.MonsNo.NUKENIN, from.GetFormNo());
                    Check(PlayerWork.playerParty.AddMember(copy), what);
                    return true;
                }
                case "box":
                {
                    var before = Core(P(2));
                    int tray = 0;
                    bool put = global::Dpr.Box.BoxPokemonWork.PutPokemonEmptyTrayAll(P(2), ref tray, out int pos);
                    var back = put ? global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos) : null;
                    Check(back != null && before.AsSpan().SequenceEqual(Core(back)) && TeraTypes.Of(back) == TeraTypes.Of(P(2)), what + ": box " + tray + " place " + pos);
                    if (put) global::Dpr.Box.BoxPokemonWork.ClearPokemon(tray, pos);
                    return true;
                }
                case "daycare":
                {
                    // (there and back, it is the last of the party)
                    var before = Core(P(2));
                    AzukariyaWork.StoreFromTemoti(I(a[2]) - 1);
                    AzukariyaWork.RestoreToTemoti(0);
                    Check(before.AsSpan().SequenceEqual(Core(PlayerWork.playerParty.GetMemberPointer(PlayerWork.playerParty.GetMemberCount() - 1))), what);
                    return true;
                }
                case "none":
                {
                    int seen = 0, some = 0;
                    void One(global::Pml.PokePara.CoreParam p)
                    {
                        if (p == null || p.IsNull()) return;
                        seen++;
                        if (TeraTypes.Stored(p).State != TeraTypeRecord.State.Empty) some++;
                    }
                    for (int i = 0; i < PartyCount(); i++) One(PlayerWork.playerParty.GetMemberPointer((uint)i));
                    for (int tray = 0; tray < global::Dpr.Box.BoxPokemonWork.TRAY_MAX; tray++)
                        for (int pos = 0; pos < global::Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++) One(global::Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos));
                    Check(seen > 0 && some == 0, what + ": " + some + " of " + seen + " have a type stored");
                    return true;
                }
            }
            Check(false, "teratype: what is " + a[1]);
            return true;
        }
    }
}
#endif
