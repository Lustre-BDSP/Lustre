#!/usr/bin/env python3
"""Stage shaders: install the recovered shaders over AssetRipper's placeholder .shader files.

Phone builds only. Desktop players convert the game's shaders themselves (setup/runtime_shader_sources, installed by
shader_convert.py) and ship no shader pack. Phones still read the pack, which is built from the shaders this stage installs.
Remove this stage, and the base stage's shader files, once phones run the converter.

The game ships its shaders only as compiled Switch (NVN / Maxwell) programs; AssetRipper exports placeholders. setup/data/shaders/
holds the shader source this project recovered from those programs (one file per shader name, 75 names) and shaders.tsv the 85
asset paths they belong at. Each placeholder's BODY is replaced; its .meta is never touched (same GUID, materials keep their links).
Fails if a listed path is missing, if a target is neither a placeholder nor already installed, or if any placeholder remains.
With BDSP_STAGE_FRESH=1 (setup.py re-runs the stage after its version was bumped) an earlier recovered version is replaced too.

  python -I setup/stages/shaders.py
"""
import hashlib
import os
import re
import sys
import tempfile

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402


# Shaders these rules single out are named by the SHA-256 (hex, UTF-8) of their name: no game text in this file.
SHADER_DECL = re.compile(rb'Shader "([^"\n]*)"')


def is_shader(body, sha256s, first=False):
    """Whether the body declares one of these shaders (first: only its opening declaration counts)."""
    if first:
        m = SHADER_DECL.match(body.lstrip())
        names = [m.group(1)] if m else []
    else:
        names = SHADER_DECL.findall(body)
    return any(hashlib.sha256(n).hexdigest() in sha256s for n in names)


SRC = os.path.join(paths.SETUP_DATA, "shaders")
PLACEHOLDER = b"DummyShaderTextExporter"


# Universal Render Pipeline (the project's Packages/manifest.json lists com.unity.render-pipelines.universal): the recovered
# shaders keep their code - the built-in lighting variables they read are set by PcPlatform.PcBuiltinLighting - and only their pass
# tags change to the ones URP draws: ForwardBase -> UniversalForward, ShadowCaster's upper-case spelling -> ShadowCaster (URP
# compares pass tags case-sensitively). ForwardAdd passes (extra per-pixel lights) stay as they are: URP does not draw them.
URP_HEADER = (b"// uDPR: Universal Render Pipeline version of the recovered shader - pass tags ForwardBase -> UniversalForward,\n"
              b"// ShadowCaster spelled as URP compares it, the screen-space shadow texture / keyword under URP's names, a DepthOnly\n"
              b"// copy of each ShadowCaster pass; the code is otherwise unchanged (setup/stages/shaders.py).\n")
URP_TAGS = [(re.compile(rb'"LightMode"\s*=\s*"FORWARDBASE"', re.I), b'"LightMode"="UniversalForward"'),
            (re.compile(rb'"LightMode"\s*=\s*"SHADOWCASTER"', re.I), b'"LightMode"="ShadowCaster"'),
            # the main light's screen-space shadows: the built-in pipeline's _ShadowMapTexture behind SHADOWS_SCREEN is URP's
            # _ScreenSpaceShadowmapTexture behind _MAIN_LIGHT_SHADOWS_SCREEN (the renderer's Screen Space Shadows feature, BdspUrp)
            (re.compile(rb'\b_ShadowMapTexture\b'), b'_ScreenSpaceShadowmapTexture'),
            (re.compile(rb'\bSHADOWS_SCREEN\b'), b'_MAIN_LIGHT_SHADOWS_SCREEN'),
            # per-renderer "Receive Shadows": the built-in pipeline gave a renderer with receiveShadows off the program without
            # SHADOWS_SCREEN; URP enables the screen-shadow keyword for the whole pass. Those renderers carry RECEIVE_OFF_BIT in
            # their rendering-layer mask (receive_shadows_bits below) and read the screen-space shadow as fully lit.
            (re.compile(rb'tex2D\(_ScreenSpaceShadowmapTexture,'), b'pc_ScreenShadow('),
            (re.compile(rb'^([ \t]*)sampler2D _ScreenSpaceShadowmapTexture;', re.M),
             rb'\g<0>\n\1float4 unity_RenderingLayer;    // uDPR: x = the rendering-layer mask of the renderer (setup/stages/shaders.py)\n'
             rb'\1float4 pc_ScreenShadow(float2 uv) { return (asuint(unity_RenderingLayer.x) & 0x80000000u) != 0u ? float4(1.0, 1.0, 1.0, 1.0)'
             rb' : tex2D(_ScreenSpaceShadowmapTexture, uv); }'),
            # GrabPass does not exist in URP (every one logged "ApplyGrabPassMainThread can't be called from a job thread"). The
            # water shaders (Map/Water, Map/Wave, WaterSimulation/WaterSurface) sample the grab as _BackgroundTexture; they draw
            # with the main camera after its opaques, so URP's opaque texture (the scene after opaques; the asset requires it) is
            # their background. Map/Fog and Map/FlowMap declare a grab they never sample. The two encounter wipes and the UI blur are
            # full-screen effects on their own cameras: they read _PcScreenGrab (FULLSCREEN_GRAB below).
            (re.compile(rb'^[ \t]*GrabPass[ \t]*\{[^}\n]*\}[ \t]*\r?\n', re.M), b''),
            # Map/Water scales its refraction offset by the grab's texel size, _BackgroundTexture_TexelSize: the rename below
            # does not reach it (\b sees "_BackgroundTexture_" as one word) and nothing sets it, so under URP the offset was 0 -
            # no refraction at all. The grab was the screen: its texel = one screen pixel,
            # 1 / _ScreenParams.xy (not URP's opaque texture's own texel - BdspUrp downsamples that 2x).
            (re.compile(rb'^([ \t]*)float4 _BackgroundTexture_TexelSize;', re.M),
             rb'\1float4 _ScreenParams;    // uDPR: the grab texture was the screen - its texel size is a screen pixel (setup/stages/shaders.py)'),
            (re.compile(rb'\b_BackgroundTexture_TexelSize\.x\b'), b'(_ScreenParams.z - 1.0)'),
            (re.compile(rb'\b_BackgroundTexture_TexelSize\.y\b'), b'(_ScreenParams.w - 1.0)'),
            (re.compile(rb'\b_BackgroundTexture\b'), b'_CameraOpaqueTexture')]


def uses_urp():
    try:
        return "com.unity.render-pipelines.universal" in open(os.path.join(paths.PROJECT, "Packages", "manifest.json"),
                                                                encoding="utf-8").read()
    except OSError:
        return False


# URP's depth pre-pass (the camera depth texture, which its screen-space shadows are resolved from) draws each object's
# "DepthOnly" pass; the built-in pipeline drew its camera depth with the object's ShadowCaster pass. So under URP every
# ShadowCaster pass gets a DepthOnly copy right after it - the same code, as the built-in pipeline used it. Without it the
# depth texture stays at the far plane and the main light's shadows come out empty.
# The same opaque / cut-out shaders also get URP's per-object motion vector pass (ObjectMotionVectorFallback's MOTIONVECTORS,
# by UsePass): URP draws an object's motion only from a MotionVectors pass, which none of the recovered shaders has, so a moving
# character or animated Pokemon reached a temporal upscaler (FSR 3 / 4, STP ...) as camera motion only. The fallback moves the
# mesh by its object matrices and, for skinned meshes, by Unity's previous skinned positions (every renderer of the game has
# per-object / skinned motion vectors on); vertex-shader animation (swaying grass) stays camera motion, as before.
SHADOW_TAG = re.compile(rb'"LightMode"="ShadowCaster"')
MOTION_PASS = b'UsePass "Hidden/Universal Render Pipeline/ObjectMotionVectorFallback/MOTIONVECTORS"'
# The Pokemon's own shaders (standard, bump, petrify, petrify fire) have no ShadowCaster pass (their shadows are separate
# shadow-cast objects): they get the motion pass after their forward pass.
MOTION_SHADERS = {"ced868d4dd1337b2e589c13cb59750017735efa893bf1481c10e40caa30d61c5", "89311c6a014f16d393c19d3a0919fd50dc3be5eeb085959a66712a3ff46a5793", "2e7205a43740213573e90dac6abdab23cfdd5eb0d9f84c5f9952b56d99d60a98", "60c72274dd06a392edaf14655cda168ee14145f01d797afb61fef859bf2d04de"}
FORWARD_TAG = re.compile(rb'"LightMode"="UniversalForward"')


def add_depth_only(body):
    motion_after_forward = is_shader(body, MOTION_SHADERS) and not SHADOW_TAG.search(body)
    lines = body.split(b"\n")
    out, i = [], 0
    while i < len(lines):
        if lines[i].strip() == b"Pass {":
            indent = lines[i][:len(lines[i]) - len(lines[i].lstrip())]
            cr = b"\r" if lines[i].endswith(b"\r") else b""        # the recovered files use CRLF
            j = i + 1
            while j < len(lines) and lines[j].rstrip(b"\r") != indent + b"}":
                j += 1
            block = lines[i:j + 1]
            out += block
            if motion_after_forward and any(FORWARD_TAG.search(l) for l in block[:6]):
                out.append(indent + MOTION_PASS + b"    // uDPR: per-object motion vectors (setup/stages/shaders.py)" + cr)
            if any(SHADOW_TAG.search(l) for l in block[:6]):
                copy = []
                for l in block:
                    if l.strip().startswith(b"Name "):
                        l = re.sub(rb'Name\s+"[^"]*"', b'Name "DepthOnly"', l)
                    if SHADOW_TAG.search(l):
                        l = SHADOW_TAG.sub(b'"LightMode"="DepthOnly"', l)
                    copy.append(l)
                    if l.strip() == b"Pass {":
                        copy.append(indent + b"\t// uDPR: URP's depth pre-pass - a copy of the ShadowCaster pass above (setup/stages/shaders.py)" + cr)
                        copy.append(indent + b"\tZWrite On" + cr)
                        copy.append(indent + b"\tColorMask R" + cr)
                out += copy
                out.append(indent + MOTION_PASS + b"    // uDPR: per-object motion vectors (setup/stages/shaders.py)" + cr)
            i = j + 1
            continue
        out.append(lines[i])
        i += 1
    return b"\n".join(out)


# Full-screen effects drawn over the finished picture (the two encounter wipes: the encounter cut-out fade on the Fader
# canvas; the UI blur: the starter demo, the Poketch egg app): their grab was the screen. Under URP they read _PcScreenGrab, the
# compositor's finished picture (field or battle, after its post-processing) that PcPlatform.PcUrpCameras publishes each frame.
# DemoSceneManager's camera when a demo shows it full screen (the starter briefcase). The blur's tap spacing reads the grab's size
# (_GrabTexture_TexelSize -> _PcScreenGrab_TexelSize, also published there; unset, the blur was none).
FULLSCREEN_GRAB = {"ee48470aaf1570d7b8f9b1e811b8a1a30c526c052439c6a18150492fdff648f9", "fda694eba148200d5e635b1b3179612b620a108dddddfaff350107b9800ce9a7", "de64279d6e921a5fcc408df8dd320af255351fd9cd6b860d48aafa447f67cf1e"}
UI_BLUR = {"de64279d6e921a5fcc408df8dd320af255351fd9cd6b860d48aafa447f67cf1e"}
FULLSCREEN_GRAB_NAMES = re.compile(rb'\b_(BackgroundTexture|GrabTexture)(\b|(?=_TexelSize\b))')


# The UI blur grabbed twice: blurX drew the horizontal blur of the screen over the screen, and blurY's grab took that result. Here
# both read the same picture, and blurY (opaque, drawn last) showed a vertical blur only - so blurY samples the picture through
# blurX's own 9 taps (offsets 0, +-3, +-6, +-9, +-12 x _Size x texel x vertex alpha / w; weights 0.18 .. 0.05, summing to 1).
BLUR_X = (b"static float pc_blurDx;    // uDPR: blurX's tap spacing in UV (setup/stages/shaders.py BLUR_X)\n"
          b"float4 pc_ScreenGrabX(float2 uv) {\n"
          b"\tfloat4 c = pc_ScreenGrab(uv) * 0.18;\n"
          b"\tc += (pc_ScreenGrab(uv + float2(3.0 * pc_blurDx, 0.0)) + pc_ScreenGrab(uv - float2(3.0 * pc_blurDx, 0.0))) * 0.15;\n"
          b"\tc += (pc_ScreenGrab(uv + float2(6.0 * pc_blurDx, 0.0)) + pc_ScreenGrab(uv - float2(6.0 * pc_blurDx, 0.0))) * 0.12;\n"
          b"\tc += (pc_ScreenGrab(uv + float2(9.0 * pc_blurDx, 0.0)) + pc_ScreenGrab(uv - float2(9.0 * pc_blurDx, 0.0))) * 0.09;\n"
          b"\tc += (pc_ScreenGrab(uv + float2(12.0 * pc_blurDx, 0.0)) + pc_ScreenGrab(uv - float2(12.0 * pc_blurDx, 0.0))) * 0.05;\n"
          b"\treturn c;\n}\n")
BLUR_Y_SPACING = re.compile(rb'^([ \t]*)temp_0 = _Size \* _PcScreenGrab_TexelSize\.y;[ \t]*(\r?\n)', re.M)
# The blur image is always drawn; at radius 0 (vertex alpha or _Size 0) it was a plain copy of the grabbed screen. Under URP
# the grab is only right when it is the picture under the image: a demo camera's (PcUrpCameras.SetScreenPicture,
# _PcScreenGrabUnderUI = 1) - not the compositor's picture under overlay UI such as the Poketch Day-Care Checker, whose canvas URP
# draws after every camera. Both passes discard at radius 0 or with that flag off (the Poketch app then shows no blur).
BLUR_SPACING = re.compile(rb'^([ \t]*)temp_0 = _Size \* _PcScreenGrab_TexelSize\.[xy];[ \t]*(\r?\n)', re.M)
BLUR_SKIP = b"if (_PcScreenGrabUnderUI < 0.5 || temp_0 * i.t1.w == 0.0) discard;    // uDPR: setup/stages/shaders.py BLUR_SPACING"


def blur_two_pass(body):
    at = body.find(b'Name "blurY"')
    if at < 0:
        return body
    head, tail = body[:at], body[at:]
    m = re.search(rb'^([ \t]*)float4 pc_ScreenGrab\(float2 uv\).*?(\r?\n)', tail, re.M)
    assert m and BLUR_Y_SPACING.search(tail) and len(BLUR_SPACING.findall(body)) == 2, "UI blur: passes not as expected"
    ind, nl = m.group(1), m.group(2)
    helper = b"".join(ind + line + nl for line in BLUR_X.rstrip(b"\n").split(b"\n"))
    tail = tail[:m.end()] + helper + tail[m.end():]
    tail = tail.replace(b"pc_ScreenGrab( nvn_nan0(", b"pc_ScreenGrabX( nvn_nan0(")
    tail = BLUR_Y_SPACING.sub(lambda k: k.group(0) + k.group(1) + b"pc_blurDx = _Size * _PcScreenGrab_TexelSize.x * i.t1.w / i.t0.w;"
                              + k.group(2), tail, count=1)
    body = head + tail
    body = BLUR_SPACING.sub(lambda k: k.group(0) + k.group(1) + BLUR_SKIP + k.group(2), body)
    return re.sub(rb'^([ \t]*)sampler2D _PcScreenGrab;(\r?\n)', rb'\g<0>\1float _PcScreenGrabUnderUI;\2', body, flags=re.M)


# Texture LOD for upscaling (PcPlatform.PcUpscaling): below render scale 1 the 3D view is drawn smaller than the screen, and the
# GPU picks texture mips for that smaller size - detail an upscaler cannot bring back (URP's own shaders take _GlobalMipBias for
# it). Each program's tex2D samples with _PcMipBias, which PcUrpCameraFeature sets per camera: 0 at full size (the game as made),
# log2(scale) when the camera is only stretched, one level lower again under a temporal upscaler (as URP does).
MIP_BIAS = (b"\n// uDPR: texture LOD bias for render scale / upscaling (setup/stages/shaders.py MIP_BIAS)\nfloat _PcMipBias;\n"
            b"#define tex2D(s, t) tex2Dbias(s, float4((t).xy, 0.0, _PcMipBias))\n")
PROGRAM_START = re.compile(rb'^([ \t]*)(CGPROGRAM|HLSLPROGRAM)[ \t]*(\r?\n)', re.M)


def mip_bias(body):
    return PROGRAM_START.sub(lambda m: m.group(0) + MIP_BIAS.replace(b"\n", m.group(3)), body)


# The glow (2026-11-26, user: "fix those mons then if they contradict pokemon home since that's the look we are replicating
# consistently"): the shipped Mitake bump shader - the one Pokemon models use - and its petrify twin scale the emission mask
# by _EmissionScale (always 1 on BDSP's materials) and never read _EmissionMaskVal, the value every material carries, the
# EmissionMaskVal FLOAT nodes animate (Chinchou, Lanturn, Mareep's line, Ampharos, Giratina, Rotom... 51 nodes) and
# BDSP's own Standard1st / GroundEffect1st shaders and all of HOME's (MT/Bump, MT/Standard1st...) multiply by. So those
# glowed at full all the time where HOME shows them dark at rest (_EmissionMaskVal 0, HOME's values = BDSP's) and pulsing
# in their motions. Rewritten to scale by _EmissionScale * _EmissionMaskVal - HOME's look, BDSP's own data.
EMISSION_MASK_VAL_SHADERS = {"ced868d4dd1337b2e589c13cb59750017735efa893bf1481c10e40caa30d61c5", "2e7205a43740213573e90dac6abdab23cfdd5eb0d9f84c5f9952b56d99d60a98"}   # (the bump shader and its petrify twin)


def emission_mask_val(body):
    if not is_shader(body, EMISSION_MASK_VAL_SHADERS, first=True) or b"_EmissionMaskVal" in body:
        return body
    body, n_prop = re.subn(rb'^([ \t]*)(\[PowerSlider\(3\.0\)\] _EmissionScale \("EmissionMaskVal",[^\n]*\n)',
                           rb'\1[PowerSlider(3.0)] _EmissionScale ("EmissionScale", Range(0, 32)) = 1\n'
                           rb'\1[PowerSlider(3.0)] _EmissionMaskVal ("EmissionMaskVal", Range(0, 32)) = 1\n', body, count=1, flags=re.M)
    body, n_uni = re.subn(rb'^([ \t]*)float _EmissionScale;', rb'\g<0>\n\1float _EmissionMaskVal;    // uDPR: setup/stages/shaders.py',
                          body, flags=re.M)
    body, n_use = re.subn(rb'\* _EmissionScale;', b'* (_EmissionScale * _EmissionMaskVal);', body)
    if not (n_prop == 1 and n_uni >= 1 and n_use >= 1):
        sys.exit("shaders: the emission rewrite no longer matches (%d / %d / %d)" % (n_prop, n_uni, n_use))
    return body


def for_pipeline(body, urp):
    if not urp:
        return body
    if is_shader(body, FULLSCREEN_GRAB):
        body = FULLSCREEN_GRAB_NAMES.sub(b'_PcScreenGrab', body)
        # the picture is a render texture, stored the other way up from the built-in pipeline's grab texture the recovered
        # UV maths was made for (RenderDoc / test x_urp_fade: the fade showed the field upside down): sampled with v flipped
        body = re.sub(rb'tex2D\(_PcScreenGrab,', b'pc_ScreenGrab(', body)
        body = re.sub(rb'^([ \t]*)sampler2D _PcScreenGrab;', rb'\g<0>\n\1float4 pc_ScreenGrab(float2 uv) { return tex2D(_PcScreenGrab,'
                      rb' float2(uv.x, 1.0 - uv.y)); }    // uDPR: setup/stages/shaders.py', body, flags=re.M)
        if is_shader(body, UI_BLUR):
            body = blur_two_pass(body)
    for pat, rep in URP_TAGS:
        body = pat.sub(rep, body)
    return URP_HEADER + mip_bias(add_depth_only(body))


# Delphis/Map/Standard's cascade mode is a KeywordEnum (_Cascade: Single, SingleSpec, Multi, BlendUV0, BlendUV1, Emission, Mask),
# but the shader has programs for no BlendUV1 keyword: the shipped game has none. A BlendUV1 material (_Cascade 4; Twinleaf's
# path ground M_C_001_Ground_01_03_18 / _05_12) so asks for a variant without any cascade keyword, and Unity takes the closest
# one it has. On the built-in pipeline that is the BlendUV0 program (RenderDoc, Twinleaf: the path pixels come from program 25,
# DIRECTIONAL SHADOWS_SCREEN _CASCADE_BLENDUV0); URP's tie-break picks the _CASCADE_MASK program, which draws black. So such
# materials get _CASCADE_BLENDUV0 - the program the built-in pipeline drew them with - whatever the pipeline.
MAP_STANDARD = "Delphis/Map/Standard"
CASCADE_KEYWORDS = {"_CASCADE_SINGLE", "_CASCADE_MULTI", "_CASCADE_BLENDUV0", "_CASCADE_EMISSION", "_CASCADE_MASK",
                    "_CASCADE_SINGLE_SPEC"}
CASCADE_BLENDUV1 = 4
CASCADE_FALLBACK = "_CASCADE_BLENDUV0"


def material_keywords(text):
    """(keywords, format) of a .mat: the old `m_ShaderKeywords: a b` line or the newer m_ValidKeywords / m_InvalidKeywords lists."""
    m = re.search(r"^  m_ShaderKeywords:(.*)$", text, re.M)
    if m:
        return set(m.group(1).split()), "old"
    kws = set()
    for name in ("m_ValidKeywords", "m_InvalidKeywords"):
        m = re.search(r"^  %s:(?: \[\])?\r?\n((?:  - .*\r?\n)*)" % name, text, re.M)
        if m:
            kws |= {l.strip()[2:].strip() for l in m.group(1).splitlines() if l.strip()}
    return kws, "new"


def add_keyword(text, kw, fmt):
    if fmt == "old":
        return re.sub(r"^(  m_ShaderKeywords:)(.*)$", lambda m: m.group(1) + (" " if m.group(2).strip() else " ") +
                      " ".join(m.group(2).split() + [kw]), text, count=1, flags=re.M)
    nl = "\r\n" if "\r\n" in text else "\n"
    if re.search(r"^  m_ValidKeywords: \[\]\r?$", text, re.M):
        return re.sub(r"^  m_ValidKeywords: \[\]\r?$", "  m_ValidKeywords:" + nl + "  - " + kw, text, count=1, flags=re.M)
    return re.sub(r"^(  m_ValidKeywords:\r?)$", lambda m: m.group(1) + nl + "  - " + kw, text, count=1, flags=re.M)


def cascade_fallback(rows):
    rel = next((r[0] for r in rows if r[1] == MAP_STANDARD), None)
    if rel is None:
        return 0
    meta = os.path.join(paths.ASSETS, *rel.split("/")) + ".meta"
    guid = re.search(r"^guid: *([0-9a-f]{32})", open(meta, encoding="utf-8").read(), re.M).group(1)
    ref = re.compile(r"^  m_Shader: \{fileID: *-?\d+, *guid: *" + guid + r"\b", re.M)
    fixed = 0
    for dp, dn, fn in os.walk(paths.ASSETS):
        dn[:] = [d for d in dn if d not in ("StreamingAssets",)]
        for f in fn:
            if not f.endswith(".mat"):
                continue
            path = os.path.join(dp, f)
            text = open(path, encoding="utf-8", newline="").read()
            if not ref.search(text):
                continue
            m = re.search(r"^    - _Cascade: *([0-9.eE+-]+)\r?$", text, re.M)
            if not m or int(float(m.group(1))) != CASCADE_BLENDUV1:
                continue
            kws, fmt = material_keywords(text)
            if kws & CASCADE_KEYWORDS:
                continue
            new = add_keyword(text, CASCADE_FALLBACK, fmt)
            if new == text:
                sys.exit("could not add %s to %s" % (CASCADE_FALLBACK, path))
            with open(path, "w", encoding="utf-8", newline="") as o:
                o.write(new)
            fixed += 1
    return fixed


# The renderers whose "Receive Shadows" is off (characters, most map props: m_ReceiveShadows 0 in the exported prefabs and
# scenes) get bit 31 of m_RenderingLayerMask: the per-object value the URP shaders read (unity_RenderingLayer.x, see URP_TAGS).
# Harmless for the built-in pipeline, which has no rendering layers. The game changes receiveShadows at run time only in its
# debug viewer.
RECEIVE_OFF_BIT = 0x80000000
RENDERER_DOC = re.compile(r"(?m)^(?=--- !u!)")


def receive_shadows_bits():
    files = changed = renderers = 0
    for dp, dn, fn in os.walk(paths.ASSETS):
        dn[:] = [d for d in dn if d not in ("StreamingAssets",)]
        for f in fn:
            if not (f.endswith(".prefab") or f.endswith(".unity")):
                continue
            path = os.path.join(dp, f)
            text = open(path, encoding="utf-8", errors="surrogateescape", newline="").read()
            if "m_ReceiveShadows: 0" not in text:
                continue
            files += 1
            docs = RENDERER_DOC.split(text)
            dirty = False
            for i, d in enumerate(docs):
                if not re.search(r"^  m_ReceiveShadows: 0\r?$", d, re.M):
                    continue
                m = re.search(r"^(  m_RenderingLayerMask: )(\d+)(\r?)$", d, re.M)
                if not m:
                    continue
                renderers += 1
                mask = int(m.group(2))
                if mask & RECEIVE_OFF_BIT:
                    continue
                docs[i] = d[:m.start()] + m.group(1) + str(mask | RECEIVE_OFF_BIT) + m.group(3) + d[m.end():]
                dirty = True
            if dirty:
                with open(path, "w", encoding="utf-8", errors="surrogateescape", newline="") as o:
                    o.write("".join(docs))
                changed += 1
    return renderers, files, changed


def sha1(b):
    return hashlib.sha1(b).hexdigest()


def main():
    installed = already = updated = 0
    fresh = os.environ.get("BDSP_STAGE_FRESH") == "1"
    rows = [l.rstrip("\r\n").split("\t") for l in open(os.path.join(SRC, "shaders.tsv"), encoding="utf-8")][1:]
    urp = uses_urp()
    print("shaders: for the %s" % ("Universal Render Pipeline" if urp else "built-in render pipeline"))
    for rel, name, fname, want in rows:
        dst = os.path.join(paths.ASSETS, *rel.split("/"))
        if not os.path.isfile(dst):
            sys.exit("missing exported shader %s (%s)" % (rel, name))
        body = open(dst, "rb").read()
        new = open(os.path.join(SRC, fname), "rb").read()
        if sha1(new) != want:
            sys.exit("setup/data/shaders/%s does not match shaders.tsv" % fname)
        new = for_pipeline(emission_mask_val(new), urp)
        if body == new:
            already += 1
            continue
        if PLACEHOLDER not in body:
            if not fresh:
                sys.exit("%s is not an AssetRipper placeholder - not overwritten" % rel)
            updated += 1                     # an earlier recovered version (stage version bump, or the other pipeline)
        meta = dst + ".meta"
        meta_before = open(meta, "rb").read() if os.path.exists(meta) else None
        # Replace in one step: a failed write leaves the old file (the placeholder), so the stage can run again.
        f = tempfile.NamedTemporaryFile(dir=os.path.dirname(dst), prefix=".lustre-shader-", delete=False)
        try:
            with f:
                f.write(new)
            os.chmod(f.name, os.stat(dst).st_mode & 0o7777)   # keep the old file's mode, not the temp file's 0600
            os.replace(f.name, dst)
        finally:
            if os.path.exists(f.name):
                os.unlink(f.name)
        if (open(meta, "rb").read() if os.path.exists(meta) else None) != meta_before:
            sys.exit("the .meta of %s changed" % rel)
        installed += 1
    left = []
    for dp, dn, fn in os.walk(paths.ASSETS):
        dn[:] = [d for d in dn if d not in ("StreamingAssets",)]
        for f in fn:
            if f.endswith(".shader") and PLACEHOLDER in open(os.path.join(dp, f), "rb").read():
                left.append(os.path.relpath(os.path.join(dp, f), paths.ASSETS))
    print("shaders: %d installed (%d of them replacing an earlier version), %d already installed, %d placeholders left" % (
        installed, updated, already, len(left)))
    print("shaders: %d BlendUV1 map material(s) given %s (the program the built-in pipeline drew them with)" % (
        cascade_fallback(rows), CASCADE_FALLBACK))
    print("shaders: %d renderer(s) with Receive Shadows off marked in their rendering-layer mask (%d files, %d rewritten)" %
          receive_shadows_bits())
    if left:
        for p in left[:20]:
            print("  placeholder without a recovered shader: " + p)
        sys.exit(1)


if __name__ == "__main__":
    main()
