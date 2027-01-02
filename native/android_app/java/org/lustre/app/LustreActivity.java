package org.lustre.app;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.hardware.display.DisplayManager;
import android.os.Build;
import android.os.PowerManager;
import android.util.Log;
import android.view.Display;
import android.view.KeyEvent;
import android.view.WindowManager;
import com.unity3d.player.UnityPlayerActivity;

/** Unity's activity, except that Android's "back" (the gesture or the button) is the game's B: sent as the keys Backspace and X, which PcBindings knows together. */
public class LustreActivity extends UnityPlayerActivity {
    private static final String TAG = "LustreRefresh";
    private int requestedFps = -1;
    private boolean watchingRefresh;
    private int originalMode;
    private float originalRate;
    private PowerManager power;
    private DisplayManager displays;

    private final BroadcastReceiver powerChanges = new BroadcastReceiver() {
        @Override public void onReceive(Context context, Intent intent) { applyRefreshPreference(); }
    };
    private final PowerManager.OnThermalStatusChangedListener thermalChanges = status -> applyRefreshPreference();
    private final DisplayManager.DisplayListener displayChanges = new DisplayManager.DisplayListener() {
        @Override public void onDisplayAdded(int id) { }
        @Override public void onDisplayRemoved(int id) { }
        @Override public void onDisplayChanged(int id) {
            Display display = renderDisplay();
            if (display != null && display.getDisplayId() == id) applyRefreshPreference();
        }
    };

    /** A window preference only. Android may decline it under its display, power or thermal policy. */
    public void requestRefreshRate(int fps) {
        runOnUiThread(() -> {
            requestedFps = fps;
            applyRefreshPreference();
        });
    }

    @Override protected void onResume() {
        super.onResume();
        WindowManager.LayoutParams attributes = getWindow().getAttributes();
        originalMode = attributes.preferredDisplayModeId;
        originalRate = attributes.preferredRefreshRate;
        watchingRefresh = true;
        power = getSystemService(PowerManager.class);
        displays = getSystemService(DisplayManager.class);
        IntentFilter filter = new IntentFilter(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED);
        if (Build.VERSION.SDK_INT >= 33) registerReceiver(powerChanges, filter, Context.RECEIVER_NOT_EXPORTED);
        else registerReceiver(powerChanges, filter);
        if (power != null) power.addThermalStatusListener(getMainExecutor(), thermalChanges);
        if (displays != null) displays.registerDisplayListener(displayChanges, null);
        applyRefreshPreference();
    }

    @Override protected void onPause() {
        watchingRefresh = false;
        if (displays != null) displays.unregisterDisplayListener(displayChanges);
        if (power != null) power.removeThermalStatusListener(thermalChanges);
        unregisterReceiver(powerChanges);
        setRefreshPreference(originalMode, originalRate);
        super.onPause();
    }

    @SuppressWarnings("deprecation")  // API 29 uses the activity's WindowManager
    private Display renderDisplay() {
        return Build.VERSION.SDK_INT >= 30 ? getDisplay() : getWindowManager().getDefaultDisplay();
    }

    private void applyRefreshPreference() {
        if (!watchingRefresh || requestedFps < 0) return;
        Display display = renderDisplay();
        boolean limited = power != null && (power.isPowerSaveMode()
                || power.getCurrentThermalStatus() >= PowerManager.THERMAL_STATUS_SEVERE);
        if (display == null || limited) {
            setRefreshPreference(originalMode, originalRate);
            return;
        }
        Display.Mode current = display.getMode();
        Display.Mode[] supported = display.getSupportedModes();
        float[] rates = new float[supported.length];
        for (int i = 0; i < supported.length; i++) {
            Display.Mode mode = supported[i];
            if (mode.getPhysicalWidth() == current.getPhysicalWidth()
                    && mode.getPhysicalHeight() == current.getPhysicalHeight()) rates[i] = mode.getRefreshRate();
        }
        int picked = LustreRefreshMode.choose(requestedFps, rates);
        if (picked < 0) {
            setRefreshPreference(originalMode, originalRate);
            return;
        }
        Display.Mode mode = supported[picked];
        // From Android 14 the window can request just the refresh rate. On older releases
        // request the supported mode explicitly, with the current physical resolution.
        if (Build.VERSION.SDK_INT >= 34) setRefreshPreference(0, mode.getRefreshRate());
        else setRefreshPreference(mode.getModeId(), 0);
    }

    private void setRefreshPreference(int mode, float rate) {
        WindowManager.LayoutParams attributes = getWindow().getAttributes();
        if (attributes.preferredDisplayModeId == mode && attributes.preferredRefreshRate == rate) return;
        attributes.preferredDisplayModeId = mode;
        attributes.preferredRefreshRate = rate;
        getWindow().setAttributes(attributes);
        Log.i(TAG, "FPS preference " + requestedFps + ", window mode " + mode + ", preferred Hz " + rate);
    }

    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        if (e.getKeyCode() == KeyEvent.KEYCODE_BACK) {
            super.dispatchKeyEvent(key(e, KeyEvent.KEYCODE_DEL, 0));                    // (where a name is typed it takes a letter away; the game knows no such key)
            e = key(e, KeyEvent.KEYCODE_X, KeyEvent.META_CTRL_ON | KeyEvent.META_CTRL_LEFT_ON);        // (with Ctrl: the key alone, no letter x)
        }
        return super.dispatchKeyEvent(e);
    }

    private static KeyEvent key(KeyEvent e, int code, int meta) {
        return new KeyEvent(e.getDownTime(), e.getEventTime(), e.getAction(), code, e.getRepeatCount(), meta, e.getDeviceId(), 0, 0, e.getSource());
    }
}
