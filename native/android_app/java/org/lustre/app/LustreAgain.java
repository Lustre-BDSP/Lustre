package org.lustre.app;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.os.Bundle;
import android.os.Process;

/** Starts Lustre anew: once its game file is in place (the game's code is read when the app starts), at a soft reset, with other mods. It has a process of its own, ends the old one and
 *  opens the app like a tap on its icon. */
public class LustreAgain extends Activity {
    public static void start(Context c) {
        LustreApp.log("starting anew");
        c.startActivity(new Intent(c, LustreAgain.class).putExtra("old", Process.myPid()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK));
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        int old = getIntent().getIntExtra("old", 0);
        if (old > 0 && old != Process.myPid()) Process.killProcess(old);
        startActivity(getPackageManager().getLaunchIntentForPackage(getPackageName()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK));
        finish();
        Process.killProcess(Process.myPid());
    }
}
