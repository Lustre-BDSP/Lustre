# Clean-room protocol (2026-12-01)

`pilotN/` below is a round's working folder. These folders are kept outside the public repository; the clean code that shipped is in
`tools/editlayer/cleanroom`.

Roles
- DIRTY side: may read anything (native binary via REA, Cpp2IL output, Il2CppDumper dump.cs, uDPR source). Writes, per
  method, a BEHAVIOURAL spec into pilotN/specs/. Also writes pilotN/interface/ = declarations only (type/field/method
  signatures, constants' names and values as interface facts, from dump.cs). No code, no pseudo-code, no statement-by-statement
  structure, no copied expressions; describe purpose, inputs, outputs, side effects, edge cases, invariants.
- CLEAN side: reads ONLY pilotN/interface/ and pilotN/specs/ (and pilotN/feedback/ later). Never opens uDPR, the dump,
  Cpp2IL output, decompilers, REA, or the binary. Writes C# into pilotN/clean/.
- ORCHESTRATOR: has seen originals, so never edits clean code. Integrates clean code into the test player
  locally (never committed), runs the tests, and passes back only behavioural feedback.
- VERIFIER (dirty side): may compare against native/uDPR; writes pilotN/feedback/ as behavioural results only
  (inputs, expected, actual, observed side effects) - never code or hints about implementation.
Log every hand-off in pilotN/log.md (who received which files).
Game DATA is not in scope (handled by the converters from the user's own dump).
