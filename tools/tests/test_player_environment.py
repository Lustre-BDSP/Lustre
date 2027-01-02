"""Compatible player option names through real C# code in an authored host; no Unity or game inputs."""
import lzma
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK; nothing is downloaded")
class PlayerEnvironmentTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        sdks = subprocess.run([DOTNET, "--list-sdks"], env=env, capture_output=True, text=True, check=True).stdout
        matches = re.findall(r"^(\S+) \[(.+)\]$", sdks, re.MULTILINE)
        if not matches:
            raise unittest.SkipTest("No installed .NET SDK")
        version, directory = matches[-1]
        sdk = Path(directory) / version
        packs = sorted((sdk.parent.parent / "packs/Microsoft.NETCore.App.Ref").glob(version.split(".")[0] + ".*/ref/net*"))
        if not packs:
            raise unittest.SkipTest("No installed SDK reference pack")
        runtime_output = subprocess.run([DOTNET, "--list-runtimes"], env=env, capture_output=True, text=True, check=True).stdout
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + version.split(".")[0] + r"\.\S+) \[", runtime_output, re.MULTILINE)
        if not runtimes:
            raise unittest.SkipTest("No installed SDK runtime")
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.folder = Path(cls.temp.name)
        cls.program = cls.folder / "PlayerEnvironmentChecks.dll"
        source = ROOT / "Assets/Scripts/_Ours/Player/PcPlatform"
        sources = [Path(__file__).with_name("PlayerEnvironmentChecks.cs")] + [source / (name + ".cs") for name in
                   ("PcEnvironment", "PcArgs", "PcFilePicker", "PcPickedCopy", "PcShare", "PcPrepareGc", "PcMemory", "PcPace", "PcProgress", "PcMegaScratch", "AlphaRules", "AlphaEyes", "AlphaIcon")]
        sources += [Path(__file__).with_name("AlphaChecks.cs"), Path(__file__).with_name("PaceChecks.cs"), Path(__file__).with_name("ProgressChecks.cs"), source.parent / "Converter/ShaderCount.cs"]
        sources += [source.parent.parent / "PcPlatform/PcAudioRecovery.cs", Path(__file__).with_name("LinuxAudioChecks.cs")]
        sources += [source.parent.parent / "Mega/MegaTable.cs", source.parent.parent / "Mega/UltraZMove.cs",
                    Path(__file__).with_name("ZMoveChecks.cs"), source.parent.parent / "Mega/GimmickChoice.cs", Path(__file__).with_name("GimmickChoiceChecks.cs")]
        sources += [source.parent / "Converter/TeraMedia.cs", source.parent / "Converter/TeraMask.cs", source.parent / "Converter/TeraFaintLayers.cs", source.parent / "Converter/TeraFaintActions.cs", source.parent / "Converter/TeraFaintRecall.cs", source.parent / "Converter/TeraFaintBall.cs", source.parent / "Converter/TeraScene.cs", Path(__file__).with_name("TeraMediaChecks.cs")]
        sources += [source.parent.parent / "Species/TeraBattle.cs", Path(__file__).with_name("TeraBattleChecks.cs"), source.parent.parent / "Species/TeraTypeRecord.cs", source.parent.parent / "Species/TeraWildRules.cs", Path(__file__).with_name("TeraTypeChecks.cs")]
        sources += [ROOT / "tools/editlayer/manual/src/m199_NatDexPairSync.cs", Path(__file__).with_name("NatDexPairChecks.cs")]
        sources += [source.parent / "Converter" / (name + ".cs") for name in ("SourceFiles", "WwiseVorbis", "WwiseCodebooks", "TrinityArchive", "MegaSources", "SexLooks", "TrinityModel", "TrinityMotion",
                          "TrinityHomeGrade", "TrinityColorFits", "TrinityViewFits", "TrinityParticles", "ParticlePositionField", "ParticleImpulse", "TrinityParticleBanks", "StripeTrail", "TrinityTimeline",
                          "UltraEffects", "UltraSound", "UltraWeather", "UltraSurfaces", "UltraDrawOrder", "Etc", "TrinityPresentation", "SvScreenPost", "ZaPostChain", "TrinityTrainer", "TrainerSkin",
                          "Json", "SceneProbeMath", "TrinityTexture", "TrinityFace", "Bin", "Bc", "Il2CppSetOption", "TrinityBattleModel", "MegaImport", "MegaItems", "TeraShards", "GimmickIcons", "LumiOriginals", "MegaMessages",
                          "NatDexImport", "NatDexContents", "NatDexProgress", "ImportSteps", "NatDexVariants", "MotionVariants", "LivelyMotions", "NatDexSurface", "NatDexVoice", "NatDexFormPeople", "AlphaSounds", "NatDexTables", "NatDexLabels", "NatDexMoves", "RaidScenes", "NatDexMoveMedia", "OrderUpMaterials", "NatDexItems", "NatDexEncounters", "NatDexEvolution", "NatDexFossilImport", "NatDexScripts", "NatDexNewest", "NatDexBalance", "GfPack", "GfModel", "BchModel", "BchMotion", "AlolaArchive", "AlolaMotion", "AlolaModel", "SerializedFile",
                          "UnityFs", "TypeTree", "TypeValue", "Lzma", "Lz4", "CommonStrings", "MoveBundleUpgrade", "CurlNoise", "IShaderRewriter")]
        sources += [source.parent / "Converter/GalarScreen.cs", source.parent / "Converter/GalarRadial.cs", source.parent / "Converter/HisuiPost.cs", source.parent / "Converter/HisuiLook.cs", source.parent / "Converter/HisuiFraming.cs", source.parent / "Converter/HisuiShake.cs", source.parent / "Converter/GalarAttachment.cs",
                    source.parent / "Converter/GalarLocators.cs", source.parent / "Converter/GalarScale.cs", source.parent / "Converter/GalarRim.cs", Path(__file__).with_name("GalarSignatureChecks.cs"),
                    source.parent / "Converter/GalarGlare.cs", Path(__file__).with_name("GalarGlareChecks.cs"),
                    Path(__file__).with_name("GalarScreenChecks.cs"), Path(__file__).with_name("ParticleMipChecks.cs")]
        sources += [Path(__file__).with_name("NatDexChecks.cs"), Path(__file__).with_name("MegaItemChecks.cs")]
        sources += [source.parent / "Converter/TrueSize.cs", source.parent / "Converter/LargeFraming.cs", Path(__file__).with_name("TrueSizeChecks.cs"),
                    Path(__file__).with_name("SexLooksChecks.cs")]
        sources += [source.parent.parent / "Multiplayer/MpWire.cs", source.parent.parent / "Multiplayer/MpTeamRules.cs", Path(__file__).with_name("MpRuleChecks.cs")]
        sources += [Path(__file__).with_name("KrakenChecks.cs"), Path(__file__).with_name("SourceFileChecks.cs"), Path(__file__).with_name("ImportRecoveryChecks.cs"), Path(__file__).with_name("WwiseSoundChecks.cs")]
        sources += [source / "PcLivelyMind.cs", Path(__file__).with_name("LivelyChecks.cs")]
        sources += [source / "RiftTable.cs", source / "RiftRules.cs", source / "RiftSpots.cs", source / "RiftWords.cs", source / "RaidWords.cs", Path(__file__).with_name("RiftChecks.cs")]
        sources += [source / "PcNatDexSources.cs", source / "PcSettingsIni.cs", source / "PcMove.cs", Path(__file__).with_name("NatDexMemoryChecks.cs")]
        sources += [source.parent / "Converter/ParticleSeed.cs", Path(__file__).with_name("ParticleEngineChecks.cs")]
        sources += [source.parent / "Converter/PackFile.cs", source.parent / "Converter/PackFiles.cs", source.parent / "Converter/MountedCopy.cs", source.parent / "Converter/PackUpdate.cs", source.parent / "Converter/HeldFiles.cs", source.parent / "Converter/InPlace.cs", source.parent / "Converter/DataPlaces.cs", source.parent / "Converter/DataDisk.cs", source.parent.parent / "PcPlatform/PcSaveFiles.cs",
                    source.parent.parent / "PcPlatform/PcSaveWriter.cs", source.parent / "Converter/SetupLock.cs",
                    source.parent.parent / "Species/ZukanFormEx.cs", Path(__file__).with_name("SaveRecoveryChecks.cs")]
        sources.append(ROOT / "setup/runtime_shader_sources/convert/ParticleTarget.cs")
        sources.sort(key=str)            # (as Unity compiles them: the values of a class in several files start in this order)
        response = cls.folder / "compile.rsp"
        response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", '-out:"' + str(cls.program) + '"'] +
                                      ['-r:"' + str(p) + '"' for p in packs[-1].glob("*.dll")] +
                                      ['"' + str(p) + '"' for p in sources]) + "\n")
        result = subprocess.run([DOTNET, str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)],
                                env=env, capture_output=True, text=True)
        if result.returncode:
            raise AssertionError("Player option fixture did not compile: " + result.stdout[:2000] + result.stderr[:1000])
        library = {"linux": "Linux/x86_64/liblustre_kraken.so", "win32": "Windows/x86_64/lustre_kraken.dll", "darwin": "macOS/liblustre_kraken.dylib"}.get(sys.platform)
        if library:                                                      # (KrakenChecks)
            shutil.copy(ROOT / "Assets/Plugins" / library, cls.folder)
            (cls.folder / "made_blocks.test").write_bytes(lzma.decompress((ROOT / "native/kraken/test/made_blocks.test.xz").read_bytes()))
        import json
        cls.program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))
        cls.base_env = {key: value for key, value in env.items() if not key.startswith(("LUSTRE_", "UDPR_")) and key != "AUTHORED_FOREIGN_OPTION"}
        cls.base_env["COLOUR_FITS"] = str(ROOT / "Assets/StreamingAssets/Lustre/colours")

    def run_case(self, mode="lookup", current=None, legacy=None, suffix="MANAGED_ENV_TEST", args=(), lines=None):
        env = dict(self.base_env)
        for prefix, value in (("LUSTRE_", current), ("UDPR_", legacy)):
            if value is not None:
                env[prefix + suffix] = value
        argv = [DOTNET, str(self.program), mode]
        if mode in ("android", "desktop"):
            folder = self.folder / self.id().split(".")[-1]
            folder.mkdir(exist_ok=True)
            (folder / "args.txt").write_text("\n".join(lines or ()) + "\n")
            argv.append(str(folder))
        result = subprocess.run(argv + list(args), env=env, capture_output=True, encoding="utf-8")
        self.assertEqual(result.returncode, 0, result.stderr[:1500])
        return result.stdout

    def test_every_net_of_the_import_asks_what_ends_it(self):
        """A catch of the National Dex import that takes an IOException asks SourceFiles.Stops: a full drive, a drive taken out or a missing
        decoder must never pass for one more thing to leave out."""
        folder = ROOT / "Assets/Scripts/_Ours/Player/Converter"
        # (memory only; the in-game checks of an installed layer; the drive's free space)
        fine = ("(memory only)", "(in the game too)", "return long.MaxValue;", "UnauthorizedAccessException) { }")
        bad = []
        for pattern in ("NatDex*", "Galar*", "Hisui*", "Alpha*", "Tera*", "Lively*", "Mega*", "Ultra*", "TrueSize*", "OrderUp*", "SexLooks*"):
            for file in folder.glob(pattern + ".cs"):
                text = file.read_text(encoding="utf-8")
                for m in re.finditer(r"catch \((?:Exception|IOException|FileNotFoundException)(?: \w+)?\)[^{]*\{[^\n]*", text):
                    if re.search(r"(?:^catch \(|is |or )(?:IOException|FileNotFoundException)", m[0]) and "Stops(" not in m[0] and not any(f in m[0] for f in fine):
                        bad.append("%s:%d" % (file.name, text.count("\n", 0, m.start()) + 1))
        self.assertEqual(bad, [])

    def test_a_missing_record_of_a_game_is_a_fault_of_its_file(self):
        """LINQ's Single and First throw InvalidOperationException, which no part of the import does without. Records.Only and Foremost do."""
        folder = ROOT / "Assets/Scripts/_Ours/Player/Converter"
        bad = []
        for pattern in ("Tera*", "SvScreenPost", "HisuiLook", "TrinityPresentation", "NatDexMoveMedia"):
            for file in folder.glob(pattern + ".cs"):
                text = file.read_text(encoding="utf-8")
                bad += ["%s:%d" % (file.name, text.count("\n", 0, m.start()) + 1) for m in re.finditer(r"\.Single\(|\.First\([a-z]+ *=>", text)
                        if not text[:m.start()].endswith("found")]      # (a set this file counted itself)
        self.assertEqual(bad, [])

    def test_every_converter_type_starts_alone(self):
        self.assertEqual(self.run_case("type-starts").strip(), "ok")

    def test_every_flag_the_player_reads_is_one_it_knows(self):
        """PcArgs passes by what is not in its list, so a flag that is read but not listed does nothing (--loose was one)."""
        listed = set(re.findall(r'\{ "(--[a-z0-9-]+)"', (ROOT / "Assets/Scripts/_Ours/Player/PcPlatform/PcArgs.cs").read_text(encoding="utf-8")))
        read = {}
        for folder in ("Assets/Scripts/_Ours", "tools/editlayer"):
            for f in (ROOT / folder).rglob("*.cs"):
                for name in re.findall(r'PcArgs\.(?:Get|Has|All)\("(--[a-z0-9-]*[a-z0-9])"', f.read_text(encoding="utf-8-sig", errors="replace")):
                    read.setdefault(name, f.name)
        self.assertGreater(len(read), 20)
        self.assertEqual({k: v for k, v in read.items() if k not in listed}, {})

    def test_save_recovery(self):
        self.assertEqual(self.run_case("save_recovery", args=[str(self.folder / "recovery")]), "ok")

    def test_a_save_survives_every_kill(self):
        """The game killed at any moment of a save: the next start has a whole save with its side files, none older than the player was told."""
        import random, time
        chance, folder, told = random.Random(5), str(self.folder / "killed"), 0
        for kill in range(int(os.environ.get("LUSTRE_TEST_KILLS", "12"))):
            with subprocess.Popen([DOTNET, str(self.program), "save_endless", folder, str(told + 1)], env=self.base_env, stdout=subprocess.PIPE, text=True) as game:
                first = game.stdout.readline()
                self.assertTrue(first.startswith("saved "), first)
                time.sleep(chance.uniform(0, 0.12))
                game.kill()
                lines = (first + game.stdout.read()).splitlines()
            told = max(int(l.split()[1]) for l in lines if l.startswith("saved ") and l.split()[1:])
            told = int(self.run_case("save_after", args=[folder, str(told)]))

    def test_progress_bar_never_stands_still_or_goes_back(self):
        self.assertEqual(self.run_case("pace"), "ok")
        self.assertEqual(self.run_case("progress"), "ok")

    def test_alpha_pokemon_rules_and_eyes(self):
        self.assertEqual(self.run_case("alpha"), "ok")

    def test_lively_pokemon(self):
        self.assertEqual(self.run_case("lively", args=[str(self.folder / "lively")]), "ok")

    def test_rifts(self):
        self.assertEqual(self.run_case("rifts"), "ok")

    def test_linux_audio_recovery(self):
        self.assertEqual(self.run_case("linux_audio_recovery"), "ok")

    def test_tera_media(self):
        self.assertEqual(self.run_case("tera_media"), "ok")

    def test_trainer_outfit_prefetch_identity(self):
        self.assertEqual(self.run_case("trainer_outfit"), "ok")

    def test_battle_scratch_lifetime(self):
        self.assertEqual(self.run_case("battle_scratch"), "50331640->0")

    def test_particle_engine_rules(self):
        self.assertEqual(self.run_case("particle_engine"), "ok")

    def test_natdex_pair_sync(self):
        self.assertEqual(self.run_case("natdex_pair_sync"), "ok")

    def test_tera_battle_rules(self):
        self.assertEqual(self.run_case("tera_battle"), "ok")

    def test_national_dex_remembered_dumps_and_output_stamp(self):
        self.assertEqual(self.run_case("natdex_memory"), "ok")

    def test_national_dex_form_relocation(self):
        self.assertEqual(self.run_case("natdex"), "aligned")

    def test_synthetic_mega_forms(self):
        import struct
        root = self.folder / "synthetic"
        personal = root / "pokelib/personal"
        changes = root / "pokelib/mega_evolution"
        personal.mkdir(parents=True)
        changes.mkdir()
        data = bytearray(9 * 84)
        struct.pack_into("<H", data, 6 * 84 + 28, 7)
        data[7 * 84:7 * 84 + 6] = bytes(range(1, 7))
        data[8 * 84] = 27
        (personal / "personal_total.bin").write_bytes(data)
        rule = changes / "mega_006.bin"
        rule.write_bytes(struct.pack("<HH4xHH4x", 1, 1, 2, 1))
        self.assertEqual(self.run_case("forms", args=[str(root)]), "1/660/1,2,3,5,6,4|2/678/27,0,0,0,0,0")
        rule.write_bytes(bytes(15))
        self.assertEqual(self.run_case("forms", args=[str(root)]), "invalid")

    def test_companion_block_framing_visibility_and_uv_timing(self):
        self.assertEqual(self.run_case("companion"), "ok")

    def test_emission_holds_endpoints_and_preserves_bright_keys(self):
        self.assertEqual(self.run_case("emission"), "0|1|2|1")

    def test_camera_easing_and_single_frame_cut(self):
        self.assertEqual(self.run_case("camera"), "0|0|1|16|16|7|1")

    def test_bond_material_motion_and_packed_mask(self):
        self.assertEqual(self.run_case("bond-motion"), "0|0|1|2|times|51|119|32")

    def test_shared_weather_textures_and_invalid_offsets(self):
        self.assertEqual(self.run_case("weather"), "2|1|2|1|offset|size")

    def test_z_gesture_player_slots_and_camera(self):
        self.assertEqual(self.run_case("z-gesture"), "7|8|9|range|6|1|82|lens")

    def test_ultra_effect_back_references_and_truncation(self):
        self.assertEqual(self.run_case("ultra"), "4|18|274|invalid|invalid|invalid")

    def test_particle_loop_scale_lifetime_and_invalid_sections(self):
        self.assertEqual(self.run_case("particles"), "4|1|6|end|short|trail=3|cycle")

    def test_motion_duplicate_keys_and_bounds(self):
        self.assertEqual(self.run_case("motion"), "4|8|10|12")

    def test_color_fit_matches_body_on_face_but_protects_iris_and_alpha(self):
        self.assertEqual(self.run_case("color-fit"), "51,176,215,255,51,176,215,123,255,255,255,99")

    def test_retail_home_grade_preserves_face_detail_and_alpha(self):
        self.assertEqual(self.run_case("retail-color"), "0,41,132,255,0,41,132,123,255,255,255,99")

    def test_source_species_form_and_fallback_match_python_fit(self):
        self.assertEqual(self.run_case("color-table"), "ok")
        self.assertEqual(self.run_case("color-sources"), "0,217,233|116,129,162|57,183,224|65,165,206|80,154,243|")

    def test_probe_face_order_and_truncation(self):
        expected = [4 * face + block for face in range(6) for block in (0, 2, 1, 3)]
        self.assertEqual(self.run_case("probe"), ",".join(map(str, expected)) + "|truncated")

    def test_texture_tint_and_truncation(self):
        self.assertEqual(self.run_case("surface"), "255|0|0|255|truncated")

    def test_trinity_shared_vtable(self):
        self.assertEqual(self.run_case("trinity"), "1234|0|truncated")

    def test_unset_legacy_and_current_precedence(self):
        self.assertEqual(self.run_case(), "UNSET")
        self.assertEqual(self.run_case(legacy="old"), "VALUE:old")
        self.assertEqual(self.run_case(current="current", legacy="old"), "VALUE:current")
        for value in ("", "0", "-12", "folder with 'quotes' $() é", "a=b"):
            with self.subTest(value=value):
                self.assertEqual(self.run_case(current=value, legacy="old"), "VALUE:" + value)
                self.assertEqual(self.run_case(legacy=value), "VALUE:" + value)

    def test_picker_legacy_current_and_cancel(self):
        self.assertEqual(self.run_case("picker", legacy="authored save", suffix="PICK_FILE"),
                         "True|authored save|LUSTRE_PICK_FILE|")
        self.assertEqual(self.run_case("picker", current="-", legacy="old save", suffix="PICK_FILE"),
                         "True|CANCEL|LUSTRE_PICK_FILE|")

    def test_gc_override_and_restore(self):
        self.assertEqual(self.run_case("gc", suffix="PREPARE_GC"), "manual:64|Manual|123|restored:True")
        self.assertEqual(self.run_case("gc", legacy="slice:7", suffix="PREPARE_GC"), "slice:7|Enabled|7000000|restored:True")
        self.assertEqual(self.run_case("gc", current="default", legacy="manual:128", suffix="PREPARE_GC"),
                         "default|Enabled|123|restored:True")

    def test_android_file_preserves_assignment_values_and_flags(self):
        self.assertEqual(self.run_case("android", lines=["LUSTRE_MANAGED_ENV_TEST=file=a b", "--data=authored", "--set=x=1",
                                                       "--set=y=2", "AUTHORED_FOREIGN_OPTION=ignored"]),
                         "authored|VALUE:file=a b|sets:2|foreign:UNSET")

    def test_android_legacy_file_and_command_line_precedence(self):
        lines = ["UDPR_MANAGED_ENV_TEST=file", "--data=authored"]
        self.assertEqual(self.run_case("android", lines=lines), "authored|VALUE:file|sets:0|foreign:UNSET")
        self.assertEqual(self.run_case("android", lines=lines, args=["LUSTRE_MANAGED_ENV_TEST=current"]),
                         "authored|VALUE:current|sets:0|foreign:UNSET")
        self.assertEqual(self.run_case("android", lines=lines, args=["UDPR_MANAGED_ENV_TEST=legacy command"]),
                         "authored|VALUE:legacy command|sets:0|foreign:UNSET")

    def test_desktop_does_not_apply_android_assignments(self):
        self.assertEqual(self.run_case("desktop", lines=["LUSTRE_MANAGED_ENV_TEST=file"],
                                      args=["LUSTRE_MANAGED_ENV_TEST=command", "--data=cli"]),
                         "cli|UNSET|sets:0|foreign:UNSET")


    def test_settings_are_read_and_written_in_turns(self):
        """On Windows a file cannot be replaced while a thread reads it: every read of settings.ini goes through PcSettingsIni.Lines, which holds
        the lock the writer holds."""
        folder = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player"
        reads = [(f.name, line.strip()) for f in sorted(folder.rglob("*.cs")) for line in f.read_text(encoding="utf-8").splitlines()
                 if re.search(r"(?:ReadAllLines|ReadAllText|OpenRead|StreamReader)\([^)]*SettingsPath", line)]
        self.assertEqual([name for name, _ in reads], ["PcSettingsIni.cs"], reads)
        self.assertTrue(reads[0][1].startswith("lock (FileLock) return "), reads)


if __name__ == "__main__":
    unittest.main()
