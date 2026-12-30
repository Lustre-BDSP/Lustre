package org.lustre.app;

import android.app.ActivityManager;
import android.app.Application;
import android.app.ApplicationExitInfo;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.PackageInfo;
import android.os.Build;
import android.os.PowerManager;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.PrintWriter;
import java.io.StringWriter;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/** The first code of the app: opens the log before Unity is loaded, and notes how Android says the runs before ended. */
public class LustreApp extends Application {
    static native void begin(String folder);
    static native void log(String line);
    static native void told(int heat, boolean saving);

    /** The app's own folder, which needs no permission: Android/data/(app)/files; Unity's persistentDataPath is the same. */
    static File folder(Context c) {
        File f = c.getExternalFilesDir(null);
        return f != null ? f : c.getFilesDir();
    }

    @Override public void onCreate() {
        super.onCreate();
        if (!getPackageName().equals(getProcessName())) return;          // (LustreShare has a process of its own and only reads the log)
        try {
            System.loadLibrary("lustre_phone");
            begin(folder(this).getPath());
        } catch (Throwable t) { android.util.Log.e("Lustre", "no log", t); return; }
        String version = "?";
        try { PackageInfo p = getPackageManager().getPackageInfo(getPackageName(), 0); version = p.versionName + " (" + p.getLongVersionCode() + ")"; } catch (Exception e) { }
        log("Lustre " + version + " on " + Build.MANUFACTURER + " " + Build.MODEL + ", Android " + Build.VERSION.RELEASE + " (" + Build.VERSION.SDK_INT + "), pages of " +
            android.system.Os.sysconf(android.system.OsConstants._SC_PAGESIZE) + " bytes, " + new SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.ROOT).format(new Date()));
        Thread.UncaughtExceptionHandler next = Thread.getDefaultUncaughtExceptionHandler();
        Thread.setDefaultUncaughtExceptionHandler((t, e) -> {
            StringWriter s = new StringWriter(); e.printStackTrace(new PrintWriter(s));
            log("CRASH: in Java, thread " + t.getName() + "\n" + s + "END OF THE CRASH");
            if (next != null) next.uncaughtException(t, e);
        });
        try { ends(); } catch (Exception e) { log("how the runs before ended is not known: " + e); }
        try { memory("Android's memory"); } catch (Exception e) { log("the phone's memory is not known: " + e); }
        try { heat(); } catch (Exception e) { log("heat is not known: " + e); }
    }

    static final String[] REASONS = { "unknown", "it ended itself", "stopped by a signal", "NOT ENOUGH MEMORY ON THE PHONE", "CRASH IN JAVA", "CRASH", "IT DID NOT ANSWER (ANR)",
        "it could not start", "a permission changed", "it used too much", "the user closed it", "the user was stopped", "something it needs ended", "other", "frozen in the background" };

    /** How the run before this one ended, for PcStageLog: 1 by an error of its own, 2 in another way, 0 not known (older than Android 11). */
    public static volatile int before;

    /** Android's own word on the last runs, and what it kept of a crash (Android 12 and newer). */
    void ends() throws Exception {
        if (Build.VERSION.SDK_INT < 30) return;
        List<ApplicationExitInfo> all = getSystemService(ActivityManager.class).getHistoricalProcessExitReasons(null, 0, 8);
        int told = 0;
        File trace = new File(folder(this), "Lustre-crash-before.bin");      // (a tombstone, or the threads of an ANR as text: of the last run in the log that has one)
        boolean kept = false;
        for (ApplicationExitInfo x : all) {
            if (!getPackageName().equals(x.getProcessName())) continue;
            int r = x.getReason();
            log("an earlier run ended " + new SimpleDateFormat("HH:mm:ss", Locale.ROOT).format(new Date(x.getTimestamp())) + ": " + (r < REASONS.length ? REASONS[r] : "reason " + r) +
                ", status " + x.getStatus() + ", memory " + (x.getPss() >> 10) + " MB (with shared parts " + (x.getRss() >> 10) + " MB)" + (x.getDescription() != null ? ", " + x.getDescription() : ""));
            if (told++ == 0)
                before = r == ApplicationExitInfo.REASON_CRASH || r == ApplicationExitInfo.REASON_CRASH_NATIVE || r == ApplicationExitInfo.REASON_INITIALIZATION_FAILURE ||
                    r == ApplicationExitInfo.REASON_SIGNALED && x.getStatus() != 9 && x.getStatus() != 15 ? 1 : 2;       // (9 and 15: ended by the phone)
            InputStream in = !kept && (r == ApplicationExitInfo.REASON_CRASH_NATIVE || r == ApplicationExitInfo.REASON_ANR) ? x.getTraceInputStream() : null;
            if (in != null) {
                try (InputStream i = in; FileOutputStream o = new FileOutputStream(trace)) { byte[] b = new byte[65536]; for (int n; (n = i.read(b)) > 0; ) o.write(b, 0, n); }
                kept = true;
                log("(Android's record of that one is " + trace.getName() + ")");
            }
            if (told == 3) break;
        }
        if (!kept) trace.delete();
    }

    /** What the phone has, and below which amount Android begins to end apps. */
    void memory(String what) {
        ActivityManager.MemoryInfo m = new ActivityManager.MemoryInfo();
        getSystemService(ActivityManager.class).getMemoryInfo(m);
        log(what + ": " + (m.totalMem >> 20) + " MB, available " + (m.availMem >> 20) + " MB, it ends apps below " + (m.threshold >> 20) + " MB" + (m.lowMemory ? ", LOW NOW" : ""));
    }

    // (on Android's own thread: it also comes while the game's main thread is busy converting)
    @Override public void onTrimMemory(int level) {
        super.onTrimMemory(level);
        try { if (getPackageName().equals(getProcessName())) memory("ANDROID ASKS FOR MEMORY, level " + level + (level == TRIM_MEMORY_UI_HIDDEN ? " (the app is no longer seen)" : "")); }
        catch (Throwable t) { }                                           // (no log)
    }

    void heat() {
        PowerManager p = getSystemService(PowerManager.class);
        // Android: 0 none, 1 light, 2 moderate, 3 severe, 4 critical, 5 emergency, 6 shutdown; the log: normal, warm, hot, critical
        told(level(p.getCurrentThermalStatus()), p.isPowerSaveMode());
        registerReceiver(new BroadcastReceiver() {
            @Override public void onReceive(Context c, Intent i) { told(level(p.getCurrentThermalStatus()), p.isPowerSaveMode()); }
        }, new IntentFilter(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED));
        p.addThermalStatusListener(s -> { told(level(s), p.isPowerSaveMode()); log("heat: Android says " + s + " of 6"); });
    }

    static int level(int status) { return status <= 0 ? 0 : status <= 2 ? 1 : status == 3 ? 2 : 3; }
}
