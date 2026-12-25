// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 5, batch 1). Spec: specs/LayoutLogObserver.OnRebuildLayout.spec.md
// Sprite measurements come from TMP_SpriteAsset.spriteCharacterTable (sprite character 0), not the legacy sprite list.
using System;
using System.Collections.Generic;
using System.Text;
using SmartPoint.AssetAssistant;
using SmartPoint.Components;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

public partial class LayoutLogObserver : SmartPoint.Components.LayoutCellObserver
{
    public override bool OnRebuildLayout()
    {
        DebugMonitor.LogElement element = cell.value as DebugMonitor.LogElement;

        try
        {
            StringBuilder sb = Sequencer.stringBuilder;
            sb.Length = 0;

            string text = element.condition;
            if (element.reference != null)
            {
                object target = element.reference.Target;
                if (target != null)
                {
                    Func<object> func = target as Func<object>;
                    if (func != null)
                    {
                        target = func();
                    }
                    text = text + ": " + target.ToString();
                }
            }

            if (element.expand)
            {
                if (!string.IsNullOrEmpty(element.stackTrace))
                {
                    text = text + "\n" + element.stackTrace;
                }
            }
            else
            {
                int newline = text.IndexOf('\n');
                if (newline >= 0)
                {
                    text = text.Substring(0, newline + 1);
                }
            }

            int spriteIndex;
            if (element.type == LogType.Log)
            {
                spriteIndex = 2;
            }
            else if (element.type == LogType.Warning)
            {
                spriteIndex = 0;
            }
            else
            {
                spriteIndex = 1;
            }

            _contentText.text = text;
            _contentText.ForceMeshUpdate(false, false);
            string parsed = _contentText.GetParsedText();

            Dictionary<uint, Glyph> glyphs = _contentText.font.glyphLookupTable;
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

            float indentWidth = 0f;
            int indentCount = 0;
            TMP_SpriteAsset spriteAsset = _contentText.spriteAsset;
            if (spriteAsset != null)
            {
                // a.
                TMP_SpriteCharacter sprite = spriteAsset.spriteCharacterTable[0];
                GlyphMetrics spriteMetrics = sprite.glyph.metrics;
                float spriteHeight = spriteMetrics.height;
                float spriteAdvance = spriteMetrics.horizontalAdvance;
                float spriteScale = (_contentText.font.faceInfo.ascentLine / spriteHeight) * sprite.scale;
                width = width - s * (spriteAdvance * spriteScale);

                // b.
                TMP_Character space;
                Glyph spaceGlyph;
                if (chars.TryGetValue(' ', out space) && glyphs.TryGetValue(space.glyphIndex, out spaceGlyph))
                {
                    float sp = spaceGlyph.metrics.horizontalAdvance;
                    float ratio = (float)((spriteScale * spriteAdvance) / sp);
                    indentCount = (int)Math.Ceiling((double)ratio);
                    indentWidth = s * (sp * (float)indentCount);
                }
            }

            if (!element.expand)
            {
                TMP_Character dot;
                Glyph dotGlyph;
                if (chars.TryGetValue('.', out dot) && glyphs.TryGetValue(dot.glyphIndex, out dotGlyph))
                {
                    width = width + (s * dotGlyph.metrics.horizontalAdvance) * -3f;
                }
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
                    if (!element.expand)
                    {
                        sb.Append("...");
                        break;
                    }
                    sb.Append('\n');
                    sb.Append(' ', indentCount);
                    x = indentWidth;
                    continue;
                }

                TMP_Character character;
                Glyph glyph;
                if (!chars.TryGetValue(c, out character) || !glyphs.TryGetValue(character.glyphIndex, out glyph))
                {
                    continue;
                }

                float a = s * glyph.metrics.horizontalAdvance;
                x = x + a;
                if (x < width)
                {
                    sb.Append(c);
                    continue;
                }

                if (!element.expand)
                {
#if !SWITCH
                    // Ours: a first glyph that does not fit leaves nothing to remove (shipped set the
                    // length to -1, threw, and the catch below erased the entry and unsubscribed it).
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
                sb.Append('\n');
                sb.Append(' ', indentCount);
                sb.Append(c);
                x = indentWidth + a;
            }

            _contentText.text = global::PcPlatform.PcGameText.Lit(13965) + spriteIndex.ToString() + ">" + sb.ToString();
            sb.Length = 0;
            return true;
        }
        catch
        {
            cell.erase = true;
            DebugMonitor.Unsubscribe(element.condition);
            return false;
        }
    }
}
