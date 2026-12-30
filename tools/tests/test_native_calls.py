"""setup/lib/native_calls.py: a phone project that lacks a native library or function its C++ calls is refused, with the name."""
import importlib.util
from pathlib import Path
import shutil
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("native_calls", ROOT / "setup/lib/native_calls.py")
native_calls = importlib.util.module_from_spec(spec)
spec.loader.exec_module(native_calls)

BY_NAME = 'il2cppPInvokeFunc = il2cpp_codegen_resolve_pinvoke<PInvokeFunc>(IL2CPP_NATIVE_STRING("%s"), "%s", IL2CPP_CALL_C);\n'
OTHERWISE = "#if FORCE_PINVOKE_INTERNAL || FORCE_PINVOKE_SDL3_INTERNAL\nIL2CPP_EXTERN_C int32_t CDECL SDL_Init(uint32_t);\n#endif\n"
LINKED = "IL2CPP_EXTERN_C int32_t CDECL lustre_kraken(uint8_t*, uint32_t, uint8_t*, uint32_t);\n"


class NativeCallTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.root)

    def write(self, name, data):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data if isinstance(data, bytes) else data.encode())

    def test_android_looks_for_the_library_and_the_function(self):
        self.write("unityLibrary/src/main/Il2CppOutputProject/Source/il2cppOutput/arm64/Lustre.Player.cpp",
                   BY_NAME % ("lustre_kraken", "lustre_kraken") + BY_NAME % ("SDL3", "SDL_Init") + BY_NAME % ("lustre_shader_msl", "lm_translate") + BY_NAME % ("libSystem.Native", "SystemNative_Read"))
        self.assertEqual(native_calls.problems(self.root, "android"), ["library not in the project: lustre_kraken (lustre_kraken)"])
        lib = (ROOT / "Assets/Plugins/Android/arm64-v8a/liblustre_kraken.so").read_bytes()
        self.write("unityLibrary/build/lib/arm64-v8a/liblustre_kraken.so", lib)           # (Gradle's copy of an earlier build does not count)
        self.write("unityLibrary/src/main/jniLibs/x86_64/liblustre_kraken.so", lib)       # (nor one for another processor)
        self.assertEqual(len(native_calls.problems(self.root, "android")), 1)
        self.write("unityLibrary/src/main/jniLibs/arm64-v8a/liblustre_kraken.so", lib)
        self.assertEqual(native_calls.problems(self.root, "android"), [])
        self.write("unityLibrary/src/main/Il2CppOutputProject/Source/il2cppOutput/arm64/Lustre.Player__1.cpp", BY_NAME % ("lustre_kraken", "lustre_other"))
        self.assertEqual(native_calls.problems(self.root, "android"), ["lustre_kraken has no lustre_other"])

    def test_ios_looks_in_libraries_and_sources(self):
        cpp = "Il2CppOutputProject/Source/il2cppOutput/arm64/Lustre.Player.cpp"
        self.write(cpp, LINKED + OTHERWISE + "IL2CPP_EXTERN_C int32_t DEFAULT_CALL lustre_phone_heat();\nIL2CPP_EXTERN_C void DEFAULT_CALL _exit(int32_t);\n")
        self.assertEqual(native_calls.problems(self.root, "ios"),
                         ["function in no library of the project: lustre_kraken", "function in no library of the project: lustre_phone_heat"])
        self.write("Libraries/liblustre_kraken.a", (ROOT / "Assets/Plugins/iOS/liblustre_kraken.a").read_bytes())
        self.write("Il2CppOutputProject/Source/il2cppOutput/arm64/Lustre.Player__1.cpp", "IL2CPP_EXTERN_C intptr_t CDECL lm_translate(uint32_t*);\n")
        self.assertEqual(len(native_calls.problems(self.root, "ios")), 2)                 # (the Metal translator: an iPhone needs it)
        self.write("Libraries/liblustre_shader_msl.a", (ROOT / "native/shader_msl/prebuilt/ios-arm64/liblustre_shader_msl.a").read_bytes())
        self.write("Libraries/LustrePhone.m", (ROOT / "native/ios_app/LustrePhone.m").read_bytes())
        self.assertEqual(native_calls.problems(self.root, "ios"), [])

    def test_a_folder_without_the_code_is_no_pass(self):
        self.assertEqual(len(native_calls.problems(self.root, "ios")), 1)


if __name__ == "__main__":
    unittest.main()
