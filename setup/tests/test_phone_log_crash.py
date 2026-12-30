"""A crash in the Android app ends it (native/android_app/lustre_phone.c): its handler stands in front of Unity's, which calls the one it found, and that is ours again. The two must
not call each other for ever, or the app stands still instead of ending. What the system makes its own report of has to be the crash itself: where it was, or which system call was
forbidden. The same for an iPhone's (native/ios_app/LustrePhone.m), of which only the handler can be compiled here. Compiled for this computer with a few lines in the place of jni.h."""
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

NATIVE = Path(__file__).resolve().parents[2] / "native"
SOURCE = NATIVE / "android_app" / "lustre_phone.c"
IPHONE = """#include <dlfcn.h>
#include <execinfo.h>
#include <signal.h>
#include <stdatomic.h>
#include <string.h>
#include <unistd.h>
#define pthread_main_np() 1
"""
JNI = """#pragma once
#include <stddef.h>
struct names; typedef const struct names *JNIEnv; typedef void *jclass, *jstring; typedef int jint; typedef unsigned char jboolean;
struct names { const char *(*GetStringUTFChars)(JNIEnv *, jstring, jboolean *); void (*ReleaseStringUTFChars)(JNIEnv *, jstring, const char *); };
#define JNIEXPORT
#define JNICALL
"""
PROGRAM = """
#include <errno.h>
#include <linux/filter.h>
#include <linux/seccomp.h>
#include <signal.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>
#include <sys/prctl.h>
#include <sys/resource.h>
#include <sys/syscall.h>
#include <unistd.h>
#ifndef SYS_SECCOMP                    // (older headers do not have the name)
#define SYS_SECCOMP 1
#endif
void lustre_phone_watch(void);
static struct sigaction found[65]; static int times;
static void unity(int s, siginfo_t *i, void *c) { if (++times > 5) _exit(3); if (found[s].sa_flags & SA_SIGINFO) found[s].sa_sigaction(s, i, c); else signal(s, SIG_DFL); }
// (in the place of the system's: 42 when it is told what really happened)
static void report(int s, siginfo_t *i, void *c) { _exit((s == SIGSYS ? i->si_code == SYS_SECCOMP && i->si_syscall == SYS_getppid : i->si_addr == (void *)8) ? 42 : 43); }
int main(int n, char **v)
{
    struct rlimit none = { 0, 0 }; setrlimit(RLIMIT_CORE, &none);
    int told = n > 1 && !strcmp(v[1], "told"), forbidden = n > 1 && !strcmp(v[1], "forbidden");
    if (told || forbidden)
    {
        struct sigaction r; memset(&r, 0, sizeof r); r.sa_sigaction = report; r.sa_flags = SA_SIGINFO;
        sigaction(SIGSEGV, &r, NULL); sigaction(SIGSYS, &r, NULL);
    }
    lustre_phone_watch();
    struct sigaction a; memset(&a, 0, sizeof a); a.sa_sigaction = unity; a.sa_flags = SA_SIGINFO;
    sigaction(SIGSEGV, &a, &found[SIGSEGV]); sigaction(SIGABRT, &a, &found[SIGABRT]);
    lustre_phone_watch();
    if (forbidden)
    {
        struct sock_filter f[] = { BPF_STMT(BPF_LD | BPF_W | BPF_ABS, offsetof(struct seccomp_data, nr)), BPF_JUMP(BPF_JMP | BPF_JEQ | BPF_K, SYS_getppid, 0, 1),
                                   BPF_STMT(BPF_RET | BPF_K, SECCOMP_RET_TRAP), BPF_STMT(BPF_RET | BPF_K, SECCOMP_RET_ALLOW) };
        struct sock_fprog all = { 4, f };
        if (prctl(PR_SET_NO_NEW_PRIVS, 1, 0, 0, 0) || prctl(PR_SET_SECCOMP, SECCOMP_MODE_FILTER, &all)) return 44;
        syscall(SYS_getppid);
        return 0;                               // (it went on as if nothing had been)
    }
    if (n > 1 && !told) abort();
    *(volatile int *)8 = 1;
    return 0;
}
"""


@unittest.skipUnless(sys.platform.startswith("linux") and (shutil.which("cc") or shutil.which("gcc")), "Needs Linux and a C compiler")
class PhoneLogCrashTests(unittest.TestCase):
    def program(self, folder, source):
        at = Path(folder)
        (at / "jni.h").write_text(JNI)
        (at / "program.c").write_text(PROGRAM)
        built = subprocess.run([shutil.which("cc") or shutil.which("gcc"), "-w", "-D_GNU_SOURCE", "-I", folder, "-o", at / "program", at / "program.c", source, "-ldl"],
                               capture_output=True, text=True)
        if built.returncode and "strlcpy" in built.stderr:
            self.skipTest("This C library has no strlcpy")
        self.assertEqual(built.returncode, 0, built.stderr)
        return lambda *more: subprocess.run([at / "program", *more], timeout=30).returncode

    def test_a_crash_ends_the_app(self):
        with tempfile.TemporaryDirectory() as folder:
            run = self.program(folder, SOURCE)
            self.assertEqual((run(), run("abort")), (-11, -6))
            self.assertEqual(run("told"), 42)
            blocked = run("forbidden")
            if blocked == 44:
                self.skipTest("No system call can be forbidden here")
            self.assertEqual(blocked, 42)

    def test_an_iphones_crash(self):
        text = (NATIVE / "ios_app" / "LustrePhone.m").read_text(encoding="utf-8")
        handler = text[text.index("static int file = -1;"):text.index("static void thrown(")]
        watch = re.search(r"^void lustre_phone_watch\(void\)\n\{.*?^\}\n", text, re.M | re.S).group(0).replace("NSSetUncaughtExceptionHandler(thrown);", "")
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder, "iphone.c")
            source.write_text(IPHONE + handler + watch)
            run = self.program(folder, source)
            self.assertEqual((run(), run("abort"), run("told")), (-11, -6, 42))


if __name__ == "__main__":
    unittest.main()
