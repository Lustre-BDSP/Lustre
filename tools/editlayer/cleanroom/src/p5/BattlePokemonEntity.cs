// Clean-room implementation (pilot 5, batch 1). Spec: specs/BattlePokemonEntity.SetRenderActive.spec.md
using UnityEngine;

public sealed partial class BattlePokemonEntity : BattleObjectEntity
{
    public void SetRenderActive(bool isActive)
    {
        Renderer[] renderers = _renderers;

        if (isActive)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                GameObject key = renderers[i].gameObject;
                int layer;
                if (_renderObjectMasks.ContainsKey(key))
                {
                    layer = _renderObjectMasks[key];
                }
                else
                {
                    layer = global::Layer.CharacterLayer;
                }
                renderers[i].gameObject.layer = layer;
            }
        }
        else
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].gameObject.layer = global::Layer.NoRendererLayer;
            }
        }

        _shadowCastSystem.IsDraw = isActive;

        if (_isPokeAnimSoundEnable)
        {
            _pokeAnimSound.Enable = isActive;
        }

        if (!isActive)
        {
            ResetAnimation();
        }
    }
}
