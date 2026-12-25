# Sprite atlas identities

The `atlases` setup stage (`pin_atlases.py`) builds the sprite atlases in the Editor and assigns their identities. The list of
atlases comes from `spriteatlas_spec.json`, which is generated from the dump; no identity table is used.

- Atlases with an existing GUID (including orphaned metadata) keep it. New ones get UUIDv5 of `Lustre.SpriteAtlas:` + the
  case-folded target path.
- Targets that differ only in case, colliding GUIDs and an asset without valid metadata are refused.
- The Editor build must report exactly the expected set of atlases. On failure the previous atlas assets and metadata are
  restored. Extra atlases from a mod layer are left alone.

The `placeholders` stage then points the exported placeholders at the real atlases. In the player, Unity 7 sprite lookups go
through `PcPlatform.PcAtlas`'s index.
