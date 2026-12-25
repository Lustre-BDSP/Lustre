"""native/silent_sound: the stand-in sound library built from an authored declaration file and driven as Wwise's Unity integration
drives it, frame by frame. Needs clang; no Wwise file, no Unity, no download."""
import ctypes as c
import importlib.util
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / "native/silent_sound/build.py"
IN = '[M(X.UnmanagedType.LPStr)]string'
P = "global::System.IntPtr"
# (return type, name, parameter types): the integration's shape in our own words, with overload numbers of our own choosing
DECLARED = [("bool", "IsInitialized", ""), ("int", "Init", P), ("void", "Term", ""), ("uint", "GetBufferTick", ""), ("uint", "GetMajorMinorVersion", ""),
            ("uint", "GetIDFromString", IN), ("int", "LoadBank__SWIG_0", IN + ",out uint"), ("int", "LoadBank__SWIG_7", IN + "," + P + "," + P + ",out uint"),
            ("int", "UnloadBank__SWIG_0", "uint," + P), ("int", "PrepareBank__SWIG_0", "int,uint"), ("int", "LoadAndDecodeBank", IN + ",bool,out uint"),
            ("uint", "PostEvent__SWIG_4", "uint,ulong,uint," + P + "," + P), ("uint", "PostEvent__SWIG_9", IN + ",ulong"),
            ("uint", "GetEventIDFromPlayingID", "uint"), ("int", "GetPlayingIDsFromGameObject", "ulong,ref uint,uint[]"),
            ("void", "StopPlayingID__SWIG_3", "uint"), ("void", "StopAll__SWIG_1", ""), ("void", "CancelEventCallback", "uint"),
            ("void", "CancelEventCallbackCookie", P), ("void", "CancelEventCallbackGameObject", "ulong"), ("int", "GetSourcePlayPosition__SWIG_1", "uint,out int"),
            ("int", "GetRTPCValue__SWIG_0", "uint,ulong,uint,out float,ref int"), ("int", "GetState__SWIG_0", "uint,out uint"), (P, "GetCurrentLanguage", ""),
            ("int", "AkCallbackSerializer_Init", P + ",uint"), ("void", "AkCallbackSerializer_Term", ""), (P, "AkCallbackSerializer_Lock", ""), ("void", "AkCallbackSerializer_Unlock", ""),
            (P, "AkSerializedCallbackHeader_pPackage_get", P), (P, "AkSerializedCallbackHeader_pNext_get", P), ("int", "AkSerializedCallbackHeader_eType_get", P),
            (P, "AkSerializedCallbackHeader_GetData", P), ("ulong", "AkCallbackInfo_gameObjID_get", P), ("uint", "AkEventCallbackInfo_playingID_get", P),
            ("uint", "AkEventCallbackInfo_eventID_get", P), (P, "AkEventCallbackInfo_SWIGUpcast", P), (P, "AkDurationCallbackInfo_SWIGUpcast", P),
            ("float", "AkDurationCallbackInfo_fDuration_get", P), ("float", "AkDurationCallbackInfo_fEstimatedDuration_get", P),
            ("uint", "AkBankCallbackInfo_bankID_get", P), ("int", "AkBankCallbackInfo_loadResult_get", P),
            # not answered by silent.c: made by build.py
            ("int", "SetSwitch__SWIG_0", "uint,uint,ulong"), ("int", "Something_get", P), (P, "new_AkThing", ""), ("float", "Volume_get", P), ("void", "delete_AkThing", P)]
END, DURATION, BANK = 1, 8, 0x40000000


@unittest.skipUnless(shutil.which("clang") and sys.platform.startswith("linux") and platform.machine() == "x86_64", "Needs Linux and an installed clang")
class SilentSoundTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        api = Path(cls.temp.name) / "API"
        (api / "Generated/Linux").mkdir(parents=True)
        cls.api, cls.lines = api, []
        for kind, name, parameters in DECLARED:
            kinds = [p for p in parameters.split(",") if p]
            cls.lines.append('  [X.DllImport("AkSoundEngine", EntryPoint="CSharp_%s")]\n  public static extern %s CSharp_%s(%s);\n' % (
                name, kind, name, ", ".join("%s jarg%d" % (k, i + 1) for i, k in enumerate(kinds))))
        cls.write(cls.lines)
        (api / "Generated/Linux/AkSoundEngine_Linux.cs").write_text("return (AKRESULT)AkSoundEnginePINVOKE.CSharp_SetSwitch__SWIG_0(a, b, c);\n")
        made = cls.build()
        if made.returncode:
            raise AssertionError(made.stderr + made.stdout)
        cls.lib = c.CDLL(str(Path(cls.temp.name) / "out/libAkSoundEngine.so"))
        for kind, name, _ in DECLARED:
            f = getattr(cls.lib, "CSharp_" + name)
            f.restype = {"void": None, "float": c.c_float, P: c.c_void_p, "ulong": c.c_uint64, "int": c.c_int, "bool": c.c_int}.get(kind, c.c_uint32)

    @classmethod
    def write(cls, lines):
        (cls.api / "Generated/Linux/AkSoundEnginePINVOKE_Linux.cs").write_text("".join(lines))

    @classmethod
    def build(cls):
        return subprocess.run([sys.executable, "-I", str(BUILD), "--api", str(cls.api), "--target", "linux64", "--out", str(Path(cls.temp.name) / "out")],
                              capture_output=True, text=True)

    def frame(self):
        """One LateUpdate of the integration: the callbacks as (package, type, id, event, object)."""
        l, got = self.lib, []
        at = l.CSharp_AkCallbackSerializer_Lock()
        while at:
            data = c.c_void_p(l.CSharp_AkSerializedCallbackHeader_GetData(c.c_void_p(at)))
            kind = l.CSharp_AkSerializedCallbackHeader_eType_get(c.c_void_p(at))
            number = l.CSharp_AkBankCallbackInfo_bankID_get(data) if kind == BANK else l.CSharp_AkEventCallbackInfo_playingID_get(data)
            got.append((l.CSharp_AkSerializedCallbackHeader_pPackage_get(c.c_void_p(at)), kind, number, l.CSharp_AkEventCallbackInfo_eventID_get(data),
                        l.CSharp_AkCallbackInfo_gameObjID_get(data)))
            at = l.CSharp_AkSerializedCallbackHeader_pNext_get(c.c_void_p(at))
        l.CSharp_AkCallbackSerializer_Unlock()
        return got

    def post(self, event, thing, package, flags=END):
        return self.lib.CSharp_PostEvent__SWIG_4(event, c.c_uint64(thing), flags, c.c_void_p(1), c.c_void_p(package))

    def until_end(self, limit=100):
        for n in range(1, limit):
            got = self.frame()
            if got:
                return n, got
        self.fail("no end within %d frames" % limit)

    def test_starts_and_names(self):
        self.assertEqual(self.lib.CSharp_IsInitialized(), 0)
        self.assertEqual(self.lib.CSharp_Init(None), 1)
        self.assertEqual(self.lib.CSharp_IsInitialized(), 1)
        hashed = 2166136261
        for b in b"play_test_01":
            hashed = hashed * 16777619 % 2**32 ^ b
        self.assertEqual(self.lib.CSharp_GetIDFromString(b"Play_TEST_01"), hashed)
        self.assertNotEqual(self.lib.CSharp_GetBufferTick(), self.lib.CSharp_GetBufferTick())

    def test_a_bank_is_loaded_and_reported_next_frame(self):
        bank = c.c_uint32()
        self.assertEqual(self.lib.CSharp_LoadBank__SWIG_7(b"Init.bnk", c.c_void_p(1), c.c_void_p(77), c.byref(bank)), 1)
        self.assertEqual(bank.value, self.lib.CSharp_GetIDFromString(b"init"))
        self.assertEqual(self.frame(), [(77, BANK, bank.value, 0, 0)])
        self.assertEqual(self.frame(), [])
        self.assertEqual(self.lib.CSharp_AkBankCallbackInfo_loadResult_get(None), 1)

    def test_an_event_plays_for_a_moment_and_ends_once(self):
        playing = self.post(500, 9, 1234, END | DURATION)
        self.assertEqual(self.lib.CSharp_GetEventIDFromPlayingID(playing), 500)
        count, ids = c.c_uint32(4), (c.c_uint32 * 4)()
        self.lib.CSharp_GetPlayingIDsFromGameObject(c.c_uint64(9), c.byref(count), ids)
        self.assertEqual((count.value, ids[0]), (1, playing))
        self.assertEqual(self.frame(), [(1234, DURATION, playing, 500, 9)])
        n, got = self.until_end()
        self.assertEqual(got, [(1234, END, playing, 500, 9)])
        self.assertGreater(n, 20)
        self.assertEqual(self.lib.CSharp_GetEventIDFromPlayingID(playing), 0)
        self.assertEqual([self.frame() for _ in range(60)], [[]] * 60)

    def test_stopping_and_cancelling(self):
        playing = self.post(1, 2, 3)
        self.lib.CSharp_StopPlayingID__SWIG_3(playing)
        self.assertEqual(self.frame(), [(3, END, playing, 1, 2)])
        playing = self.post(1, 2, 3)
        self.lib.CSharp_CancelEventCallback(playing)
        self.assertEqual([self.frame() for _ in range(60)], [[]] * 60)

    def test_more_events_than_there_is_room_for_all_end(self):
        posted = {self.post(i, 5, 10000 + i): 10000 + i for i in range(700)}
        ended = {}
        for _ in range(100):
            for package, kind, playing, _, _ in self.frame():
                self.assertEqual(kind, END)
                self.assertNotIn(playing, ended)
                ended[playing] = package
        self.assertEqual(ended, posted)

    def test_the_rest_does_nothing_politely(self):
        self.assertEqual(self.lib.CSharp_SetSwitch__SWIG_0(1, 2, c.c_uint64(3)), 1)          # (an AKRESULT: success)
        self.assertEqual(self.lib.CSharp_Something_get(None), 0)
        self.assertTrue(self.lib.CSharp_new_AkThing())
        self.assertEqual(self.lib.CSharp_Volume_get(None), 0)

    def test_another_integration_is_refused(self):
        try:
            self.write([line for line in self.lines if "CSharp_GetBufferTick" not in line])
            made = self.build()
            self.assertNotEqual(made.returncode, 0)
            self.assertIn("GetBufferTick", made.stderr)
        finally:
            self.write(self.lines)


if __name__ == "__main__":
    unittest.main()
