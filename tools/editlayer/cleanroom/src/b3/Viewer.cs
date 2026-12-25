// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Viewer.Start (coroutine), Viewer.CreateLoadMenu and Viewer.AddInstanceItem, written only from
// the clean-room batch 3 spec, CreateLoadMenu, AddInstanceItem}.spec.md and its interface.
// Start is a C# iterator: the compiler generates its own state machine (replaces the original <Start>d__45).
// UI texts are the game's own labels (data), written exactly as the specs give them.
// The interface names several types without a namespace; the three using directives below cover the namespaces the
// interfaces do name (SmartPoint.Components: DebugMenu/DebugMenuCell; SmartPoint.AssetAssistant: Sequencer; XLSXContent:
// the table rows). A type declared in the global namespace still wins over these imports.
using SmartPoint.AssetAssistant;
using SmartPoint.Components;
using XLSXContent;

public partial class Viewer
{
    /// <summary>Asset viewer start-up: loads data, builds the debug menus and restores the last background.</summary>
    private System.Collections.IEnumerator Start()
    {
        while (!GameManager.isReady)
        {
            yield return null;
        }

        global::Effect.EffectManager.Instance.LoadDatabase();

        var request = AssetManager.RequestAssetBundle(global::PcPlatform.PcGameText.Lit(17428), true, null, null);
        yield return request;
        var cache = request.assetBundleRequest.cache;
        _statueData = cache.loadedFirstAsset as StatueEffectRawData;
        AssetBundleCache.ReleaseFromAssetBundleChache(cache, false);

        _mapInfo = GameManager.mapInfo;
        _arenaInfo = GameManager.arenaInfo;

        _rootMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(17579), null);
        CreateLoadMenu(_rootMenu);

        _animationMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(17580), _rootMenu);
        _animationMenu.ownerCell.hide = true;
        _settingMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(17581), _rootMenu);
        _settingMenu.ownerCell.hide = true;
        CreateSelectionMenu(_rootMenu);
        CreateCameraMenu(_rootMenu);
        if (ViewerSettings.effectEnable)
        {
            CreateEffectMenu(_rootMenu);
            CreateAudioMenu(_rootMenu);
        }

        // Root menu entries, in order.
        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17582), index => { ViewerSettings.autoRotate = index != 0; },
            () => ViewerSettings.autoRotate ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        _rootMenu.AddItem(global::PcPlatform.PcGameText.Lit(17585), reference =>
        {
            if (_renderSettings != null)
            {
                UnityEngine.Vector3 euler = _camera.transform.eulerAngles;
                _renderSettings[GameManager.currentPeriodOfDay].LightPitch = euler.x;
                _renderSettings[GameManager.currentPeriodOfDay].LightYaw = euler.y;
            }
        }, null, null);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17586), index => { SetTimeZone(index); }, () => ViewerSettings.timeZone,
            new string[] { global::PcPlatform.PcGameText.Lit(17587), global::PcPlatform.PcGameText.Lit(17588), global::PcPlatform.PcGameText.Lit(17589), global::PcPlatform.PcGameText.Lit(17590), global::PcPlatform.PcGameText.Lit(17591), global::PcPlatform.PcGameText.Lit(17592) }, null, null);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17593), index => { SetWeather((global::Dpr.Battle.View.Systems.BtlvWeather)index); }, () => (int)_weather,
            new string[] { global::PcPlatform.PcGameText.Lit(17594), global::PcPlatform.PcGameText.Lit(17595), global::PcPlatform.PcGameText.Lit(17596), global::PcPlatform.PcGameText.Lit(11356), global::PcPlatform.PcGameText.Lit(17597), global::PcPlatform.PcGameText.Lit(17598) }, null, null);

        _rootMenu.AddSlider(global::PcPlatform.PcGameText.Lit(17599), () => EnvironmentController.globalLightPower,
            value => { EnvironmentController.globalLightPower = value; }, 0f, 1f);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17600),
            index => { EnvironmentController.global.shaderMode = (EnvironmentController.ShaderMode)index; },
            () => (int)EnvironmentController.global.shaderMode,
            System.Enum.GetNames(typeof(EnvironmentController.ShaderMode)), null, null);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17601), index => { ViewerSettings.saveField = index != 0; },
            () => ViewerSettings.saveField ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17602), index => { ViewerSettings.appendOpenMode = index != 0; },
            () => ViewerSettings.appendOpenMode ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        // INVERTED flag.
        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17603), index => { ViewerSettings.hideBoundingBox = index == 0; },
            () => ViewerSettings.hideBoundingBox ? 0 : 1, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17604), index => { ViewerSettings.autoFit = index != 0; },
            () => ViewerSettings.autoFit ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        if (!ViewerSettings.effectEnable)
        {
            _effectMenuAdd = _rootMenu.AddItem(global::PcPlatform.PcGameText.Lit(17605), reference =>
            {
                CreateEffectMenu(_rootMenu);
                CreateAudioMenu(_rootMenu);
                _effectMenuAdd.hide = true;
            }, null, null);
        }

        _effectMenuBoot = _rootMenu.AddSelector(global::PcPlatform.PcGameText.Lit(17606), index => { ViewerSettings.effectEnable = index != 0; },
            () => ViewerSettings.effectEnable ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(17583), global::PcPlatform.PcGameText.Lit(17584) }, null, null);

        _rootMenu.AddItem(global::PcPlatform.PcGameText.Lit(17607), reference => { ViewerSettings.Save(); }, null, null);

        if (SceneBrowser.CanBack())
        {
            _rootMenu.AddItem(global::PcPlatform.PcGameText.Lit(17608), reference => { SceneBrowser.GoBack(); }, null, null);
        }

        _simpleCamera = GetComponent<SimpleCamera>();
        _camera = GetComponent<UnityEngine.Camera>();
        DebugMenu.SetRoot(_rootMenu);

        // Reload the last background: a zone row first, else an arena row, else nothing.
        string fieldBundleName = ViewerSettings.fieldAssetBundleName;
        if (ViewerSettings.saveField && !string.IsNullOrEmpty(fieldBundleName))
        {
            var zone = System.Array.Find(_mapInfo.ZoneData, row => row.AssetBundleName == fieldBundleName);
            if (zone != null)
            {
                OnRequestField(zone);
            }
            else
            {
                var arena = System.Array.Find(_arenaInfo.ArenaData, row => row.GroundAssetBundleName == fieldBundleName);
                if (arena != null)
                {
                    OnRequestField(arena);
                }
            }
        }

        SetTimeZone(ViewerSettings.timeZone);
        DebugMenu.visible = true;
        ViewerSettings.camera = _camera;
    }

    /// <summary>Builds the "load model data" menu tree.</summary>
    private void CreateLoadMenu(DebugMenu.MenuInstance parentMenu)
    {
        // Pokemon list.
        _pokemonInfos = new System.Collections.Generic.List<Viewer.PokemonInfo>();
        var pokemonNames = new System.Collections.Generic.List<string>();
        foreach (var model in _pokemonData.Model)
        {
            int slot = model.Index - 1;
            Viewer.PokemonInfo info;
            if (_pokemonInfos.Count > slot)
            {
                info = _pokemonInfos[slot];
            }
            else
            {
                // Appended (assumes models come grouped by ascending Index).
                info = new Viewer.PokemonInfo();
                _pokemonInfos.Add(info);
            }

            if (info.variations == null)
            {
                info.index = slot;
                info.variations = new System.Collections.Generic.List<global::ScriptableObjectFormat.PokemonData.ModelData>();
                info.currentVariation = 0;
                pokemonNames.Add(string.Format(global::PcPlatform.PcGameText.Lit(18553), model.Name, model.Index));
            }

            info.variations.Add(model);
        }

        string[] pokemonNameArray = pokemonNames.ToArray();
        string loadInformation = global::PcPlatform.PcGameText.Lit(17621);

        // Menus.
        DebugMenu.MenuInstance loadMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18554), parentMenu);
        DebugMenu.MenuInstance fieldResourceMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18555), loadMenu);
        DebugMenu.MenuInstance fieldBackgroundMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18556), fieldResourceMenu);

        var zones = System.Array.FindAll(GameManager.mapInfo.ZoneData, row => !string.IsNullOrEmpty(row.AssetBundleName));

        // Towns.
        DebugMenu.MenuInstance townMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18557), null);
        foreach (var zone in zones)
        {
            if (zone.MapType == MapType.MAPTYPE_TOWN)
            {
                townMenu.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18558), zone.ZoneID.ToString(), zone.Caption), OnRequestField, zone, null);
            }
        }

        fieldBackgroundMenu.AddMenu(townMenu);

        // Roads.
        DebugMenu.MenuInstance roadMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18559), null);
        foreach (var zone in zones)
        {
            if (zone.MapType == MapType.MAPTYPE_ROAD)
            {
                roadMenu.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18558), zone.ZoneID.ToString(), zone.Caption), OnRequestField, zone, null);
            }
        }

        fieldBackgroundMenu.AddMenu(roadMenu);

        // Caves: grouped by key (first-seen order); the empty key goes straight into the cave menu.
        DebugMenu.MenuInstance caveMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18560), null);
        var caveGroups = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<MapInfo.SheetZoneData>>();
        foreach (var zone in zones)
        {
            if (zone.MapType != MapType.MAPTYPE_CAVE)
            {
                continue;
            }

            int colon = zone.Caption.IndexOf(':');
            string key = colon > 0
                ? string.Format(global::PcPlatform.PcGameText.Lit(18558), zone.ZoneID.ToString().Substring(0, 3), zone.Caption.Substring(0, colon))
                : string.Empty;
            if (!caveGroups.TryGetValue(key, out var group))
            {
                group = new System.Collections.Generic.List<MapInfo.SheetZoneData>();
                caveGroups.Add(key, group);
            }

            group.Add(zone);
        }

        foreach (var pair in caveGroups)
        {
            DebugMenu.MenuInstance target = !string.IsNullOrEmpty(pair.Key) ? DebugMenu.Create(pair.Key, caveMenu) : caveMenu;
            foreach (var zone in pair.Value)
            {
                int colon = zone.Caption.IndexOf(':');
                string caption = colon > 0 ? zone.Caption.Substring(colon + 1) : zone.Caption;
                target.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18558), zone.ZoneID.ToString(), caption), OnRequestField, zone, null);
            }
        }

        fieldBackgroundMenu.AddMenu(caveMenu);

        // Rooms: grouped the same way, key = caption before ':' else "<a game text>"; every group gets a sub-menu.
        DebugMenu.MenuInstance roomMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18561), null);
        var roomGroups = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<MapInfo.SheetZoneData>>();
        foreach (var zone in zones)
        {
            if (zone.MapType != MapType.MAPTYPE_ROOM)
            {
                continue;
            }

            int colon = zone.Caption.IndexOf(':');
            string key = colon > 0 ? zone.Caption.Substring(0, colon) : global::PcPlatform.PcGameText.Lit(18562);
            if (!roomGroups.TryGetValue(key, out var group))
            {
                group = new System.Collections.Generic.List<MapInfo.SheetZoneData>();
                roomGroups.Add(key, group);
            }

            group.Add(zone);
        }

        foreach (var pair in roomGroups)
        {
            DebugMenu.MenuInstance target = DebugMenu.Create(pair.Key, roomMenu);
            foreach (var zone in pair.Value)
            {
                int colon = zone.Caption.IndexOf(':');
                string caption = colon > 0 ? zone.Caption.Substring(colon + 1) : zone.Caption;
                target.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18558), zone.ZoneID.ToString(), caption), OnRequestField, zone, null);
            }
        }

        fieldBackgroundMenu.AddMenu(roomMenu);

        // Underground, landmarks, secret bases.
        DebugMenu.MenuInstance undergroundMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18563), null);
        DebugMenu.MenuInstance landmarkMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18564), null);
        DebugMenu.MenuInstance secretBaseMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18565), null);
        foreach (var zone in zones)
        {
            if (zone.MapType != MapType.MAPTYPE_UNDERGROUND)
            {
                continue;
            }

            string zoneName = zone.ZoneID.ToString();
            if (!zoneName.StartsWith("UG"))
            {
                continue;
            }

            if (zoneName.StartsWith(global::PcPlatform.PcGameText.Lit(18567)))
            {
                string caption = zone.Caption.Replace(global::PcPlatform.PcGameText.Lit(18564), "").Replace("_", " ").Substring(3).Trim();
                landmarkMenu.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18568), zoneName.Substring(7), caption), OnRequestField, zone, null);
            }
            else if (zoneName.StartsWith(global::PcPlatform.PcGameText.Lit(18569)))
            {
                secretBaseMenu.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18568), zoneName.Substring(12), zone.Caption), OnRequestField, zone, null);
            }
            else
            {
                string caption = zone.Caption.Replace(global::PcPlatform.PcGameText.Lit(18570), " ").Replace("_", " ").Substring(3).Trim();
                undergroundMenu.AddItem(string.Format(global::PcPlatform.PcGameText.Lit(18568), zoneName.Substring(2), caption), OnRequestField, zone, null);
            }
        }

        fieldBackgroundMenu.AddMenu(undergroundMenu);
        fieldBackgroundMenu.AddMenu(landmarkMenu);
        fieldBackgroundMenu.AddMenu(secretBaseMenu);

        // Field characters: reference = (Label, bundle path) value tuple.
        DebugMenu.MenuInstance fieldCharacterMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18571), fieldResourceMenu);
        foreach (var character in _characterData.Field)
        {
            fieldCharacterMenu.AddItem(character.Label, OnRequestCharacter, (character.Label, global::PcPlatform.PcGameText.Lit(5253) + character.AssetBundleName), null);
        }

        // Field Pokemon.
        DebugMenu.MenuInstance fieldPokemonMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18572), fieldResourceMenu);
        fieldPokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18573), index => { OnSelectPokemonChanged(index, 0); }, () => _currentPokemonIndex,
            pokemonNameArray, OnRequestFieldPokemon, reference => loadInformation);
        fieldPokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18574), index => { OnShinyColorChanged(index, 0); },
            () => _pokemonInfos[_currentPokemonIndex].shinyColor ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(18575), global::PcPlatform.PcGameText.Lit(18576) },
            OnRequestFieldPokemon, reference => loadInformation);
        fieldPokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18577), index => { OnSelectVariationChanged(index, 0); },
            () => _pokemonInfos[_currentPokemonIndex].currentVariation, () => _pokemonInfos[_currentPokemonIndex].GetVariationNames(),
            OnRequestFieldPokemon, reference => loadInformation);
        fieldPokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18578), index =>
        {
            if (Viewer.PokemonInfo.GetLocation(_currentPokemonIndex) != index)
            {
                OnSelectPokemonChanged(Viewer.PokemonInfo.LocationRanges[index].start - 1, 0);
            }
        }, () => Viewer.PokemonInfo.GetLocation(_currentPokemonIndex + 1), () => Viewer.PokemonInfo.Locations, null, null);

        var petrifyNames = new System.Collections.Generic.List<string>();
        petrifyNames.Add(global::PcPlatform.PcGameText.Lit(18575));
        foreach (var materialData in petrifyData.materialDatas)
        {
            if (!string.IsNullOrEmpty(materialData.name))
            {
                petrifyNames.Add(materialData.name);
            }
        }

        fieldPokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18579), index => { _pokemonInfos[_currentPokemonIndex].petrify = index; },
            () => _pokemonInfos[_currentPokemonIndex].petrify, petrifyNames.ToArray(), OnRequestFieldPokemon, reference => loadInformation);

        // Statue spinner on the field resource menu.
        fieldResourceMenu.AddSpinner(global::PcPlatform.PcGameText.Lit(18580), () => _currentStatueIndex, value =>
        {
            _currentStatueIndex = value;
            if (!ViewerSettings.appendOpenMode)
            {
                OnRequestStatue(null);
            }
        }, 0, _statueData.table.Length - 1, OnRequestStatue, value => value.ToString(), reference => loadInformation);

        _fieldPokemonMenu = fieldPokemonMenu;

        // Battle resources.
        DebugMenu.MenuInstance battleResourceMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18581), loadMenu);
        DebugMenu.MenuInstance battleBackgroundMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18556), battleResourceMenu);
        foreach (var arena in _arenaInfo.ArenaData)
        {
            battleBackgroundMenu.AddItem(arena.Caption, OnRequestField, arena, null);
        }

        DebugMenu.MenuInstance battleCharacterMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18571), battleResourceMenu);
        foreach (var character in _characterData.Battle)
        {
            battleCharacterMenu.AddItem(character.Label, OnRequestCharacter, (character.Label, global::PcPlatform.PcGameText.Lit(5254) + character.AssetBundleName), null);
        }

        // Battle Pokemon: the first four selectors with mode 1 and OnRequestBattlePokemon (no "<a game text>").
        DebugMenu.MenuInstance battlePokemonMenu = DebugMenu.Create(global::PcPlatform.PcGameText.Lit(18572), battleResourceMenu);
        battlePokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18573), index => { OnSelectPokemonChanged(index, 1); }, () => _currentPokemonIndex,
            pokemonNameArray, OnRequestBattlePokemon, reference => loadInformation);
        battlePokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18574), index => { OnShinyColorChanged(index, 1); },
            () => _pokemonInfos[_currentPokemonIndex].shinyColor ? 1 : 0, new string[] { global::PcPlatform.PcGameText.Lit(18575), global::PcPlatform.PcGameText.Lit(18576) },
            OnRequestBattlePokemon, reference => loadInformation);
        battlePokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18577), index => { OnSelectVariationChanged(index, 1); },
            () => _pokemonInfos[_currentPokemonIndex].currentVariation, () => _pokemonInfos[_currentPokemonIndex].GetVariationNames(),
            OnRequestBattlePokemon, reference => loadInformation);
        battlePokemonMenu.AddSelector(global::PcPlatform.PcGameText.Lit(18578), index =>
        {
            if (Viewer.PokemonInfo.GetLocation(_currentPokemonIndex) != index)
            {
                OnSelectPokemonChanged(Viewer.PokemonInfo.LocationRanges[index].start - 1, 1);
            }
        }, () => Viewer.PokemonInfo.GetLocation(_currentPokemonIndex + 1), () => Viewer.PokemonInfo.Locations, null, null);

        _battlePokemonMenu = battlePokemonMenu;
    }

    /// <summary>Registers a loaded model: list entry, placement, camera target and its per-type debug menus.</summary>
    private void AddInstanceItem(string label, UnityEngine.GameObject instance)
    {
        _animationMenu.ownerCell.hide = false;
        _settingMenu.ownerCell.hide = false;

        // Reference = the value tuple (label, instance).
        _instanceMenu.SetCurrentCell(_instanceMenu.AddItem(label, OnRemoveModel, (label, instance), null));

        // On the ground, no rotation.
        UnityEngine.Vector3 origin = UnityEngine.Vector3.zero;
        UnityEngine.Vector3 position = origin;
        position.y += CollisionUtility.CollideGround(origin, 5f, Layer.Ground);
        instance.transform.position = position;
        instance.transform.eulerAngles = UnityEngine.Vector3.zero;

        if (_selectedObjectLabel != null)
        {
            _selectedObjectLabel.text = label;
        }

        ViewerSettings.cameraTarget = instance.transform;
        ViewerSettings.lastSelectionName = instance.name;

        BaseEntity entity = instance.GetComponent<BaseEntity>();
        var playable = entity != null ? entity.GetAnimationPlayer() : null;

        // Setting menu, by entity type.
        if (entity is FieldCharacterEntity character)
        {
            DebugMenu.MenuInstance menu = DebugMenu.Create(label, null);
            menu.AddSelector(global::PcPlatform.PcGameText.Lit(18505), index => { character.SetEyePattern(index); }, () => character.eyePatternIndex,
                new string[] { "0", "1", "2", "3", "4", "5" }, null, null);
            menu.AddSelector(global::PcPlatform.PcGameText.Lit(18506), index => { character.SetMouthPattern(index); }, () => character.mouthPatternIndex,
                new string[] { "0", "1", "2", "3" }, null, null);

            ColorVariation colorVariation = instance.GetComponent<ColorVariation>();
            if (colorVariation != null)
            {
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18507), index => { colorVariation.ColorIndex = index; }, () => colorVariation.ColorIndex,
                    new string[] { "1", "2", "3", "4" }, null, null);
            }

            if (character.watchRender != null)
            {
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18508), index => { character.watchVisibility = index != 0; }, () => character.watchVisibility ? 1 : 0,
                    new string[] { global::PcPlatform.PcGameText.Lit(18509), global::PcPlatform.PcGameText.Lit(18510) }, null, null);
            }

            if (character is FieldPlayerEntity player)
            {
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18511), index => { player.ChangeVariation(index); }, () => player.currentVariation,
                    new string[] { global::PcPlatform.PcGameText.Lit(17594), global::PcPlatform.PcGameText.Lit(18512) }, null, null);

                if (player.bicycleColors.Length >= 2)
                {
                    string[] colorNames = new string[player.bicycleColors.Length];
                    for (int i = 0; i < colorNames.Length; i++)
                    {
                        colorNames[i] = (i + 1).ToString();
                    }

                    menu.AddSelector(global::PcPlatform.PcGameText.Lit(18513), index => { player.bicycleColorIndex = index; }, () => player.bicycleColorIndex,
                        colorNames, null, null);
                }

                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18514), index => { player.hatVariation = index; }, () => player.hatVariation,
                    new string[] { global::PcPlatform.PcGameText.Lit(18510), global::PcPlatform.PcGameText.Lit(18509) }, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18515), index => { player.shoesVariation = index; }, () => player.shoesVariation,
                    new string[] { global::PcPlatform.PcGameText.Lit(18516), global::PcPlatform.PcGameText.Lit(18517) }, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18518), index => { player.rodVariation = index - 1; }, () => player.rodVariation + 1,
                    new string[] { global::PcPlatform.PcGameText.Lit(18509), global::PcPlatform.PcGameText.Lit(6709), global::PcPlatform.PcGameText.Lit(6710), global::PcPlatform.PcGameText.Lit(6711) }, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18519), index => { player.podVisibility = index != 0; }, () => player.podVisibility ? 1 : 0,
                    new string[] { global::PcPlatform.PcGameText.Lit(18509), global::PcPlatform.PcGameText.Lit(18510) }, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(8257), index => { player.beadaruVisibility = index != 0; }, () => player.beadaruVisibility ? 1 : 0,
                    new string[] { global::PcPlatform.PcGameText.Lit(18509), global::PcPlatform.PcGameText.Lit(18510) }, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(8255), index => { player.mukuhawkVisibility = index != 0; }, () => player.mukuhawkVisibility ? 1 : 0,
                    new string[] { global::PcPlatform.PcGameText.Lit(18509), global::PcPlatform.PcGameText.Lit(18510) }, null, null);
            }

            if (playable != null)
            {
                playable.forceLoop = true;

                // Clip lists.
                var indices = new System.Collections.Generic.List<int>();
                var indices2 = new System.Collections.Generic.List<int>();
                var clipNames = new System.Collections.Generic.List<string>();
                for (int c = 0; c < playable.clips.Length; c++)
                {
                    indices2.Add(indices.Count);
                    if (playable.clips[c] != null)
                    {
                        indices.Add(c);
                        clipNames.Add(playable.clips[c].name);
                    }
                }

                var clip = playable.currentPlayable;
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18520), index =>
                {
                    playable.Play(indices[index]);
                    menu.Reload();
                }, () => indices2[playable.currentIndex], clipNames.ToArray(), reference =>
                {
                    if (reference is int clipIndex)
                    {
                        playable.Play(indices[clipIndex]);
                    }
                }, null);
                menu.AddSlider(global::PcPlatform.PcGameText.Lit(18521), () => (float)UnityEngine.Playables.PlayableExtensions.GetSpeed(clip),
                    value => { UnityEngine.Playables.PlayableExtensions.SetSpeed(clip, value); }, 0f, 1f);
            }

            _instanceSettingLookup.Add(instance, _settingMenu.AddMenu(menu));
        }
        else if (entity is FieldPokemonEntity)
        {
            DebugMenu.MenuInstance menu = DebugMenu.Create(label, null);
            if (playable != null)
            {
                playable.forceLoop = true;

                // Clip lists.
                var indices = new System.Collections.Generic.List<int>();
                var indices2 = new System.Collections.Generic.List<int>();
                var clipNames = new System.Collections.Generic.List<string>();
                for (int c = 0; c < playable.clips.Length; c++)
                {
                    indices2.Add(indices.Count);
                    if (playable.clips[c] != null)
                    {
                        indices.Add(c);
                        clipNames.Add(playable.clips[c].name);
                    }
                }

                menu.AddSelector(global::PcPlatform.PcGameText.Lit(18520), index =>
                {
                    playable.Play(indices[index]);
                    menu.Reload();
                }, () => indices2[playable.currentIndex], clipNames.ToArray(), reference =>
                {
                    if (reference is int clipIndex)
                    {
                        playable.Play(indices[clipIndex]);
                    }
                }, null);
                menu.AddSpinner(global::PcPlatform.PcGameText.Lit(18522),
                    () => (int)(UnityEngine.Playables.PlayableExtensions.GetTime(playable.currentPlayable) * 30),
                    value => { UnityEngine.Playables.PlayableExtensions.SetTime(playable.currentPlayable, (double)(float)(value / 30f)); }, // single-precision quotient, then widened (round 2, V1)
                    0, (int)(playable.currentPlayable.GetAnimationClip().length * 30), null, null, null);
            }

            _instanceSettingLookup.Add(instance, _settingMenu.AddMenu(menu));
        }

        // Animation menu.
        if (playable != null)
        {
            playable.forceLoop = true;

            // Clip lists (fresh).
            var indices = new System.Collections.Generic.List<int>();
            var indices2 = new System.Collections.Generic.List<int>();
            var clipNames = new System.Collections.Generic.List<string>();
            for (int c = 0; c < playable.clips.Length; c++)
            {
                indices2.Add(indices.Count);
                if (playable.clips[c] != null)
                {
                    indices.Add(c);
                    clipNames.Add(playable.clips[c].name);
                }
            }

            _instancePlayableLookup[instance] = _animationMenu.AddSelector(label, index => { playable.Play(indices[index], 0.2f); },
                () => indices2[playable.currentIndex], clipNames.ToArray(),
                reference => { playable.Play(indices[(int)reference], 0.2f); }, null);
        }
        else if (entity is BattleCharacterEntity battleEntity)
        {
            // A BattleCharacterEntity without an animation player adds nothing.
            var battlePlayer = battleEntity.GetAnimationPlayer();
            if (battlePlayer != null)
            {
                DebugMenu.MenuInstance menu = DebugMenu.Create(label, null);

                // Base layer.
                var baseLayer = battlePlayer.GetAnimationLayer(global::Dpr.Playables.BattleAnimationPlayer.LayerIndex.BaseLayer);
                baseLayer.IsForceLoop = true;
                var baseIndices = new System.Collections.Generic.List<int>();
                var baseNames = new System.Collections.Generic.List<string>();
                int basePosition = 0;
                foreach (var layerClip in baseLayer.Clips)
                {
                    if (layerClip != null)
                    {
                        baseIndices.Add(basePosition);
                        baseNames.Add(layerClip.name);
                    }

                    basePosition++;
                }

                string[] baseNameArray = baseNames.ToArray();
                menu.AddItem(global::PcPlatform.PcGameText.Lit(18523), null, null, null);
                menu.AddSelector(global::PcPlatform.PcGameText.Lit(3209), index => { baseLayer.Play(baseIndices[index]); }, () => baseLayer.CurrentIndex,
                    baseNameArray, reference => { baseLayer.Play(baseIndices[(int)reference]); },
                    reference => string.Join("\n", baseNameArray));
                menu.AddSlider(global::PcPlatform.PcGameText.Lit(18524), () => baseLayer.AnimationSpeed, value => { baseLayer.AnimationSpeed = value; }, 0f, 5f);

                // Eye layer.
                var eyeLayer = battlePlayer.GetAnimationLayer(global::Dpr.Playables.BattleAnimationPlayer.LayerIndex.EyeLayer);
                eyeLayer.IsForceLoop = true;
                eyeLayer.Weight = 0f;
                var eyeIndices = new System.Collections.Generic.List<int>();
                var eyeNames = new System.Collections.Generic.List<string>();
                int eyePosition = 0;
                foreach (var layerClip in eyeLayer.Clips)
                {
                    if (layerClip != null)
                    {
                        eyeIndices.Add(eyePosition);
                        eyeNames.Add(layerClip.name);
                    }

                    eyePosition++;
                }

                if (eyeNames.Count > 0)
                {
                    string[] eyeNameArray = eyeNames.ToArray();
                    menu.AddItem(global::PcPlatform.PcGameText.Lit(18526), null, null, null);
                    menu.AddSelector(global::PcPlatform.PcGameText.Lit(3209), index => { eyeLayer.Play(eyeIndices[index]); }, () => eyeLayer.CurrentIndex,
                        eyeNameArray, reference => { eyeLayer.Play(eyeIndices[(int)reference]); },
                        reference => string.Join("\n", eyeNameArray));
                    menu.AddSlider(global::PcPlatform.PcGameText.Lit(18527), () => eyeLayer.Weight, value => { eyeLayer.Weight = value; }, 0f, 1f);
                    menu.AddSlider(global::PcPlatform.PcGameText.Lit(18524), () => eyeLayer.AnimationSpeed, value => { eyeLayer.AnimationSpeed = value; }, 0f, 5f);
                }
                else
                {
                    menu.AddItem(global::PcPlatform.PcGameText.Lit(18525), null, null, null);
                }

                _instancePlayableLookup[instance] = _animationMenu.AddMenu(menu);
            }
        }
        else
        {
            PokemonPlayable pokePlayable = instance.GetComponentInChildren<PokemonPlayable>();
            PokemonAnime pokeAnime = instance.GetComponentInChildren<PokemonAnime>();
            if (pokePlayable != null)
            {
                pokePlayable._avatarMask = pokeAnime.avatarMask;
                pokePlayable.CreatePlayables();

                // Skip null clips and loop01 clips.
                var pokeIndices = new System.Collections.Generic.List<int>();
                var pokeNames = new System.Collections.Generic.List<string>();
                for (int c = 0; c < pokePlayable.clips.Count; c++)
                {
                    UnityEngine.AnimationClip pokeClip = pokePlayable.clips[c];
                    if (pokeClip != null && !pokeClip.name.Contains(global::PcPlatform.PcGameText.Lit(18528)))
                    {
                        pokeIndices.Add(c);
                        pokeNames.Add(pokeClip.name);
                    }
                }

                // The first clip name containing a state name is renamed to that state name.
                foreach (string state in pokeAnime.mStates)
                {
                    for (int n = 0; n < pokeNames.Count; n++)
                    {
                        if (pokeNames[n].Contains(state))
                        {
                            pokeNames[n] = state;
                            break;
                        }
                    }
                }

                _instancePlayableLookup[instance] = _animationMenu.AddSelector(label,
                    index => { pokePlayable.ChangeAnimation(pokeIndices[index]); }, () => pokePlayable.animationIndex,
                    pokeNames.ToArray(), reference => { pokePlayable.PlayAnimation(pokeIndices[(int)reference]); }, null);
            }
        }

        // Camera.
        if (playable != null)
        {
            playable.Play(0);
            playable.Evalute();

#if !SWITCH
            // Ours: one-shot, unsubscribed first, also when the instance no longer exists.
#else
            // One-shot: unsubscribes only when the instance still exists.
#endif
            Sequencer.TickCallback onEndOfFrame = null;
            onEndOfFrame = deltaTime =>
            {
#if !SWITCH
                Sequencer.onEndOfFrame -= onEndOfFrame;
#endif
                if (instance != null)
                {
                    _simpleCamera.SetTarget(instance, ViewerSettings.autoFit);
                    if (ViewerSettings.autoFit)
                    {
                        _simpleCamera.FitBox();
                    }

#if SWITCH
                    Sequencer.onEndOfFrame -= onEndOfFrame;
#endif
                }
            };
            Sequencer.onEndOfFrame += onEndOfFrame;
        }
        else
        {
            _simpleCamera.SetTarget(instance, ViewerSettings.autoFit);
            if (ViewerSettings.autoFit)
            {
                _simpleCamera.FitBox();
            }
        }
    }
}
