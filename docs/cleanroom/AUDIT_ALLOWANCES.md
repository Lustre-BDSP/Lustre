# Asset-audit allowances

`setup/data/audit_allowances.json` lists the conversion defects the setup's `verify` stage accepts. It is written by review, not
captured automatically: a new, changed or removed finding fails the stage until the file is reviewed again.

| Allowed | What it is |
|---|---|
| Seven underground prefabs (five regular, two backup copies) | one unresolved script component each |
| One converted prefab root | one unresolved script reference |
| Two `_Old` demo scenes | one null script reference each |
| Four configuration assets | their script has no metadata in the project |
| One material | a null serialized shader |

The policy stores the sha256 of each asset path, not the path. `verify` hashes the native audit's paths before comparing, and a
new finding prints its real path on the local machine.

These are limitations of the export, not repairs. The verifier requires the same paths, counts, type names and totals, and fresh,
complete import and audit reports. Mod layers may change the total number of prefabs; they may not add missing components,
scenes, ScriptableObjects or broken materials. Compile failures, shader errors and too few shaders still fail the stage.
