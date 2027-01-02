# External script identities

The `normalise` setup stage resolves the external scripts the export actually references from the export and the builder's
installed SDKs; no reference table is used (`setup/lib/script_identity.py`).

- The export's `.cs.meta` gives the GUID the export used; the type name and namespace identify the SDK type.
- UI, TextMeshPro and Timeline resolve against the configured Editor's built-in package sources, whose names and versions must
  match `Packages/packages-lock.json`. No project `Library`, first import or network access is needed.
- Wwise types resolve against the builder's integration and the project's Deployment `.meta` files.
- `DOTweenSettings` resolves to the DOTween DLL's metadata, with the same GUID choice as the DOTween Pro installer: an existing
  identity is kept, a fresh setup reads it from the builder's own purchase. With the free DOTween: the installed DLL's metadata.

A missing SDK type, conflicting GUIDs, mismatched package versions or an unsupported serialized DOTween type stop the stage
before any file changes. Game scripts keep their class-derived identities. Other serialized DLL types need a route added here.
