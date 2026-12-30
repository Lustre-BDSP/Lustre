package org.lustre.app;

import android.view.KeyEvent;
import com.unity3d.player.UnityPlayerActivity;

/** Unity's activity, except that Android's "back" (the gesture or the button) is the game's B: sent as the keys Backspace and X, which PcBindings knows together. */
public class LustreActivity extends UnityPlayerActivity {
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
