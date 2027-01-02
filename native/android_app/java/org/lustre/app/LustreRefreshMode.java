package org.lustre.app;

/** Select a mode at the current resolution that can pace the chosen FPS evenly. */
final class LustreRefreshMode {
    static int choose(int fps, float[] rates) {
        int best = -1;
        for (int i = 0; i < rates.length; i++) {
            float hz = rates[i];
            if (hz <= 0 || (fps > 0 && !divides(fps, hz))) continue;
            if (best < 0 || (fps == 0 ? hz > rates[best] : hz < rates[best])) best = i;
        }
        return best;
    }

    private static boolean divides(int fps, float hz) {
        int multiple = Math.round(hz / fps);
        // Android can report 59.94 or 119.88 for nominal 60 or 120 Hz.
        return multiple >= 1 && Math.abs(hz - (float)multiple * fps) <= 0.5f;
    }
}
