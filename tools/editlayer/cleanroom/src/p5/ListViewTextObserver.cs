// Clean-room implementation (pilot 5, batch 1). Spec: specs/ListViewTextObserver.OnRebuildLayout.spec.md
// Sprite measurements come from TMP_SpriteAsset.spriteCharacterTable (sprite character 0), not the legacy sprite list.
using System.Collections.Generic;
using System.Text;
using SmartPoint.AssetAssistant;
using SmartPoint.Components;
using TMPro;
using UnityEngine.TextCore;

public partial class ListViewTextObserver : SmartPoint.Components.LayoutCellObserver
{
    public override bool OnRebuildLayout()
    {
        Item item = cell.value as Item;

        StringBuilder sb = Sequencer.stringBuilder;
        sb.Length = 0;

        _contentText.text = item.text;
        _contentText.ForceMeshUpdate(true, false);
        string parsed = _contentText.GetParsedText();

        Dictionary<uint, TMP_Character> chars = _contentText.font.characterLookupTable;
        float s = _contentText.font.faceInfo.scale;

        float width;
        if (scrollView.startAxis == LayoutScrollView.StartAxis.Horizontal)
        {
            width = scrollView.wrapPoint - 8f;
        }
        else
        {
            width = scrollView.clientRect.width - 8f;
        }

        TMP_SpriteAsset spriteAsset = _contentText.spriteAsset;
        if (spriteAsset != null)
        {
            TMP_SpriteCharacter sprite = spriteAsset.spriteCharacterTable[0];
            GlyphMetrics spriteMetrics = sprite.glyph.metrics;
            float spriteHeight = spriteMetrics.height;
            float spriteAdvance = spriteMetrics.horizontalAdvance;
            float spriteScale = (_contentText.font.faceInfo.ascentLine / spriteHeight) * sprite.scale;
            width = width - s * (spriteAdvance * spriteScale);
            // The game's unused ' ' / '.' lookups are omitted (no effect).
        }

        float x = 0f;
        for (int i = 0; i < parsed.Length; i++)
        {
            char c = parsed[i];
            if (c == '\r')
            {
                continue;
            }
            if (c == '\n')
            {
                sb.Append("...");
            }

            TMP_Character character;
            if (!chars.TryGetValue(c, out character))
            {
                continue;
            }

            float a = s * character.glyph.metrics.horizontalAdvance;
            float next = x + a;
            if (next >= width)
            {
#if !SWITCH
                // Ours: a first glyph that does not fit leaves nothing to remove (shipped set the length
                // to -1 and threw, ending the list's layout pass).
                if (sb.Length > 0)
                {
                    sb.Length = sb.Length - 1;
                }
#else
                sb.Length = sb.Length - 1;
#endif
                sb.Append("...");
                break;
            }
            x = next;
            sb.Append(c);
        }

        _contentText.text = " " + sb.ToString();
        sb.Length = 0;
        return true;
    }
}
