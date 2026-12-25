#if !SWITCH
// PC platform layer: the sprite list of one SpriteAtlas.
//
// The atlases of this project are the shipped ones rebuilt as editor assets with the sprite packer off: each .spriteatlas lists its
// packed sprites (m_PackedSprites + m_PackedSpriteNamesToIndex) and every sprite keeps its own page texture. Unity 6.7 dropped those
// two fields from the SpriteAtlas format - it loads such an atlas without its sprites and builds it into its bundle alone, so every
// SpriteAtlas.GetSprite of the game finds nothing (white images). The setup (stages/atlas_index.py) writes this index next to each
// atlas (<atlas>.pcatlas.asset) and the build puts it into the atlas's bundle; PcAtlas.GetSprite reads it.
using UnityEngine;

namespace PcPlatform
{
    public class PcSpriteAtlasIndex : ScriptableObject
    {
        public string[] names;
        public Sprite[] sprites;
    }
}
#endif
