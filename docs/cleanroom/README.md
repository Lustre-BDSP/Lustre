# Clean-room records

Lustre's game code is made on the user's machine by our generator (a Cpp2IL fork run on the user's own dump) plus an edit layer
of our own changes. Methods the generator could not produce correctly were rewritten from behaviour descriptions, in separate
sessions that were not given the original code. This page says how we worked; it is not a legal claim.

## The protocol in brief
Full text: [PROTOCOL.md](PROTOCOL.md). Four roles, kept apart:
- **Dirty side** (may read anything: the shipped binary, the generator's output, the metadata dump, uDPR's source). Sorts each
  target, then writes a behavioural spec per method and the declarations the clean side needs. No code, no pseudo-code, no
  copied expressions.
- **Clean side** reads only the specs, the declarations and the feedback, and writes the C#.
- **Dirty verifier** compares the clean code's behaviour with the shipped game and writes behaviour-only results (inputs,
  expected, actual). A method that fails goes back to the clean side for another round.
- **Orchestrator** integrates and runs the clean code in the test player and passes back behaviour only. It never edits clean
  code.

## A second round before the first release
Some early specs described a method's steps too closely, so the code written from them came out in much the same order as the game's.
Before the first public release the whole source was read and compared with the game's code. The methods concerned were described again
by what they have to achieve and written anew, or dropped where the generator produces them by now. Left as they were: short methods
and those where the game's own fields and calls leave hardly any other way to write them.

## Where things are
- **The shipped sources** are in [tools/editlayer/cleanroom](../../tools/editlayer/cleanroom): `src/` holds the clean C#, with
  later changes of Lustre's own, and `cleanroom_shipped.tsv` names each method, its file and the round that verified it. The folder prefixes (`p3`, `b7`,
  `f1`, ...) and the words pilot, batch and fast in the comments name the rounds of work.
- **The working records** (specs, declarations, reviews, logs) are kept outside the public repository.

## Pages in this folder
| Page | What |
|---|---|
| [PROTOCOL.md](PROTOCOL.md) | the roles and rules |
| [SHADER_CONVERTER.md](SHADER_CONVERTER.md) | how the player converts the game's shaders |
| [DOTWEEN_REMOVAL.md](DOTWEEN_REMOVAL.md) | how Lustre is built with the free DOTween instead of DOTween Pro |
| [ASSET_IDENTITIES.md](ASSET_IDENTITIES.md), [ATLAS_IDENTITIES.md](ATLAS_IDENTITIES.md), [SCRIPT_IDENTITIES.md](SCRIPT_IDENTITIES.md), [WWISE_SETTINGS.md](WWISE_SETTINGS.md), [AUDIT_ALLOWANCES.md](AUDIT_ALLOWANCES.md) | how setup makes these inputs on the user's machine |
