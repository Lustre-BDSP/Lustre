"""emulator_collector.py <exported Gradle project>: a test app whose garbage collector works in an Android emulator that translates ARM code.

IL2CPP's collector stops the other threads with a signal and looks for objects on their stacks. What a thread holds in its registers is there too, because the kernel puts them
on that stack with the signal. The translation in Google's x86-64 emulator keeps them on a stack of its own, where the collector does not look: an object held in a register only is
given away while it is in use. Here the collector's signal handler copies the registers to the thread's stack. The project compiles IL2CPP from the Unity project it was exported
from; that one is left alone, and this project gets a copy of its own (<project>/il2cpp_emulator).

FOR TESTS IN AN EMULATOR ONLY. Build the project afterwards with product.py --debuggable: the APK is written, and then refused (android_app.py check, TEST_COLLECTOR), as it is meant to be.
"""
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "setup", "lib"))
from android_app import TEST_COLLECTOR  # noqa: E402

COPY = """  volatile word lustre_held[31 + 65];
  {
    const ucontext_t *u = (const ucontext_t *)context;
    const unsigned *fp = (const unsigned *)u->uc_mcontext.__reserved;
    int i;
    for (i = 0; i < 31; i++) lustre_held[i] = (word)u->uc_mcontext.regs[i];
    for (i = 0; i < 65; i++) lustre_held[31 + i] = fp[0] == 0x46508001u ? ((const word *)(fp + 4))[i] : 0;
  }
  __asm__ volatile("" : : "r"(lustre_held), "r"(lustre_emulator_only) : "memory");
"""


def once(text, old, new):
    if text.count(old) != 1:
        sys.exit("emulator_collector: this Unity's collector is written differently: " + old.strip())
    return text.replace(old, new)


def collector(text):
    if TEST_COLLECTOR.decode() in text:
        return text
    include, stored = '#include "private/pthread_support.h"\n', "  GC_store_stack_ptr(me);\n\n# ifdef THREAD_SANITIZER"
    text = once(text, include, include + '#include <ucontext.h>\nstatic const char lustre_emulator_only[] = "%s";\n' % TEST_COLLECTOR.decode())
    # (what is read of the stack starts at the copy: the place GC_store_stack_ptr notes lies above it once the linker has put its helper into the handler)
    first, rest = stored.split("\n", 1)
    text = once(text, stored, COPY + first + "\n  AO_store((volatile AO_t *)&me->stop_info.stack_ptr, (AO_t)lustre_held);\n" + rest)
    waited = "           && AO_load(&GC_stop_count) == my_stop_count);\n"
    return once(text, waited, waited + '  __asm__ volatile("" : : "r"(lustre_held) : "memory");\n')


def change(path, how):
    with open(path, encoding="utf-8") as f:
        text = f.read()
    new, part = how(text), path + ".part"                # (nothing is touched when `how` gives up)
    with open(part, "w", encoding="utf-8", newline="\n") as f:
        f.write(new)
    shutil.copymode(path, part)
    os.replace(part, path)


def own_compiler(project):
    """A copy of the IL2CPP the project is compiled with, and the project pointed at it."""
    gradle, own = os.path.join(project, "unityLibrary", "build.gradle"), os.path.join(project, "il2cpp_emulator")
    with open(gradle, encoding="utf-8") as f:
        text = f.read()
    found = re.search(r'def command = "([^"$]+?)/il2cpp/bin/Release/', text)
    if found is None:
        sys.exit("emulator_collector: this Unity writes unityLibrary/build.gradle differently")
    if found.group(1) != own:
        for old in (own, own + ".part"):                 # (a copy that was cut short, or of the compiler of an earlier export)
            if os.path.lexists(old):
                shutil.rmtree(old)
        subprocess.run(["cp", "-a", *(["--reflink=auto"] if sys.platform == "linux" else []), found.group(1), own + ".part"], check=True)
        os.rename(own + ".part", own)
        change(gradle, lambda t: t.replace(found.group(1), own))
    return own


if __name__ == "__main__":
    where = os.path.abspath(sys.argv[1])
    change(os.path.join(own_compiler(where), "external", "bdwgc", "pthread_stop_world.c"), collector)
    change(os.path.join(where, "launcher", "src", "main", "res", "values", "strings.xml"),
           lambda t: re.sub(r'(<string name="app_name">)[^<]*', r"\1EMULATOR TEST", t))
    print("emulator_collector: %s is for tests in an emulator only now" % where)
