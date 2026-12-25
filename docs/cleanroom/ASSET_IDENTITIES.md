# Asset identities of a fresh export

The `normalise` setup stage gives a fresh AssetRipper export its asset and folder GUIDs from its own path rules; no GUID table
is used. A completed setup keeps the identities it has: these rules apply to fresh exports and migrate nothing.

- An asset's GUID is UUIDv5 (OID namespace) of `Lustre.Asset:` + its NFC-normalised, case-folded path relative to the export.
  Folders use `Lustre.Folder:`. Directories that differ only in case are merged; colliding files or metadata are refused.
- Only metadata owner GUIDs and serialized `fileID` / `guid` reference pairs are rewritten. Built-ins, atlas placeholders and
  references that were already unresolved are kept and reported.
- Exported scripts keep their metadata; references to external scripts are resolved as in
  [SCRIPT_IDENTITIES.md](SCRIPT_IDENTITIES.md).

The stage works on a copy of the export and records a journal in `normalise-identity/manifest.json` before replacing the
original. After an interruption, run it again with the same inputs: it recovers from the journal, and refuses if the inputs or the
tree changed. With `keep_backups` the original stays in `normalise-identity/original`.
