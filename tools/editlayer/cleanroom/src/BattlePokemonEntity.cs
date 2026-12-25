// Clean-room implementation (pilot 2, batch 4). Written from specs/BattlePokemonEntity.Awake.spec.md and
// interface/BattlePokemonEntity.interface.md only.
using System.Collections.Generic;
using UnityEngine;

public sealed partial class BattlePokemonEntity
{
    protected override void Awake()
    {
        base.Awake();

        _animator = GetComponent<Animator>();
        _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _animationPlayer.InitializePlayables(_animator);

        _propertyBlock = new MaterialPropertyBlock();

        PokemonVariation = GetComponent<PokemonVariation>();
        PokemonCustomNodeAnim = GetComponent<PokemonCustomNodeAnim>();
        PokemonAnime = GetComponent<PokemonAnime>();
        PokemonPrefabInfo = GetComponent<PokemonPrefabInfo>();
        patcheelPattern = GetComponent<global::Dpr.PatcheelPattern>();

        InitializeRendererInfos();
        _pokeAnimSound.Init(_animationPlayer);
        PokeAnimSoundEnable = true;

        // Ours: the per-renderer layer record, keyed by the renderer's GameObject.
        if (_renderObjectMasks == null)
            _renderObjectMasks = new Dictionary<GameObject, int>();
        _renderObjectMasks.Clear();
        for (int i = 0; i < _renderers.Length; i++)
        {
            GameObject go = _renderers[i].gameObject;
            _renderObjectMasks[go] = go.layer;
        }

        PokemonMaskController.Register(this);
    }
}
