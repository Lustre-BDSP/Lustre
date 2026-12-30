# Player conversion and diagnostic options

These developer options accept the `LUSTRE_` prefix. The same suffix with the old `UDPR_` prefix remains a fallback for existing
launchers and test scripts. A present `LUSTRE_` value takes precedence, including an empty value; each consumer keeps its usual
value parsing and default. Saved settings and paths are not rewritten.

| Option | Existing meaning |
|---|---|
| `LUSTRE_PREPARE_WORKERS` | Positive conversion worker count |
| `LUSTRE_PREPARE_ASTC=1` | Keep ASTC textures in a conversion control |
| `LUSTRE_PREPARE_SCRATCH_MB` | Nonnegative scratch size per worker, in MiB |
| `LUSTRE_PREPARE_NOBC=1` | Exercise conversion for a device without BC texture support |
| `LUSTRE_PREPARE_PATHPROBE=1` | Log conversion path diagnostics |
| `LUSTRE_TEXCACHE=0` | Disable the BC-to-ETC2 conversion cache |
| `LUSTRE_CLIPS_AFTER=1` | Defer clip conversion until after bundle conversion |
| `LUSTRE_PREPARE_GC` | Conversion collector override, such as `default`, `slice:7` or `manual:128` |
| `LUSTRE_PREPARE_GC_PEAKS=1` | Log conversion heap measurements |
| `LUSTRE_CLIP_VERIFY=1` | Compare upgraded clips against the slow conversion path |
| `LUSTRE_FIRSTRUN_DUMP` | Start first-run conversion from this local dump folder |
| `LUSTRE_PHONE_CONVERTS=1` | On a phone, or a PC that behaves like one: show "Convert here" also where the converter is switched off (`PcPhoneWays.Converter`) |
| `LUSTRE_PHONE_NEEDS_MB` | Pretend that converting on a phone needs this much free memory |
| `LUSTRE_PICK_FILE` | Answer the file picker with a path; `-` means cancel |
| `LUSTRE_ALLOW_PTRACE=1` | Enable the existing Linux profiling attachment opt-in |

Game-facing diagnostics use the same precedence and fallback:

| Option | Existing meaning |
|---|---|
| `LUSTRE_FSR4_MV_PROBE=1` | Log stack motion-vector diagnostics |
| `LUSTRE_FSR4_CHARA_MV=0` | Disable the character motion-vector override (which player builds skip: see URP.md) |
| `LUSTRE_FSR4_STACK_MV=0` | Disable the stack motion-vector override |
| `LUSTRE_FSR4_NO_JITTER=1` | Render without temporal jitter |
| `LUSTRE_FSR4_LOG=1` | Log FSR frame details |
| `LUSTRE_FSR4_POST_ON_BASE=1` | Keep post-processing on the base camera |
| `LUSTRE_POST_ON_LAST=1` | Force post-processing onto the last overlay |
| `LUSTRE_URP_TRACE_DEPTHCOPY=1` | Log depth-copy diagnostics |
| `LUSTRE_LETTERBOX_TRACE=1` | Log letterbox diagnostics |
| `LUSTRE_POST_OVERFLOW=0` | Disable the existing overflow post-processing override |
| `LUSTRE_FRAME_PROFILE=1` | Enable frame-marker profiling |
| `LUSTRE_FRAME_PROFILE_MS` | Positive frame-marker threshold in milliseconds |
| `LUSTRE_TEX_BENCH=1` | Run the texture upload diagnostic when frame profiling is enabled |
| `LUSTRE_ETC2_BENCH` | Local diagnostic texture folder, with frame profiling enabled |
| `LUSTRE_GC_STRESS` | Positive duration in seconds for the existing GC stress diagnostic |
| `LUSTRE_GC_STRESS_DIR` | Optional local input folder for that diagnostic |
| `LUSTRE_GC_STRESS_SLEEP=1` | Include sleeps in that diagnostic |
| `LUSTRE_EXPORT_DIR` | Override the save-export destination for a test |

Rebuild the player and its edit-layer bundle together when changing game-facing code: the generated game uses the Player
assembly's shared option reader. An older generated DLL retains its older option handling until its bundle is rebuilt.

On Android, put assignments one per line in the existing `args.txt`, alongside the ordinary player arguments:

```text
LUSTRE_PREPARE_WORKERS=2
LUSTRE_PREPARE_GC=default
--data=/path/to/converted-data
```

The Android launch command's `unity` extra also accepts these assignments. Other environment-variable prefixes are not
applied from the file or launch arguments. Desktop environment options come from the launching process as before.
