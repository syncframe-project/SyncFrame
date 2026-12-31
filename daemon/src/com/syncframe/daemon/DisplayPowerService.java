package com.syncframe.daemon;

import android.os.IBinder;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.reflect.Method;

public final class DisplayPowerService {

    private String origAccelRot = "";
    private String origUserRot = "";
    private String origTimeout = "";
    private String origStayOn = "";
    private boolean snapshotTaken = false;
    private boolean panelTurnedOff = false;

    private static String readSetting(String ns, String key) {
        try {
            Process p = new ProcessBuilder("settings", "get", ns, key).redirectErrorStream(true).start();
            try (BufferedReader br = new BufferedReader(new InputStreamReader(p.getInputStream()))) {
                String line = br.readLine();
                p.waitFor();
                if (line == null || "null".equalsIgnoreCase(line.trim())) return "";
                return line.trim();
            }
        } catch (Throwable t) {
            return "";
        }
    }

    private static void writeSetting(String ns, String key, String val) {
        if (val == null || val.isEmpty()) return;
        try {
            Process p = new ProcessBuilder("settings", "put", ns, key, val).start();
            p.waitFor();
        } catch (Throwable ignored) {
        }
    }

    public synchronized void captureSnapshot() {
        if (snapshotTaken) return;
        origAccelRot = readSetting("system", "accelerometer_rotation");
        origUserRot  = readSetting("system", "user_rotation");
        origTimeout  = readSetting("system", "screen_off_timeout");
        origStayOn   = readSetting("global", "stay_on_while_plugged_in");
        snapshotTaken = true;
    }

    public synchronized boolean setDisplayPowerMode(boolean screenOn) {
        int mode = screenOn ? 2 : 0; // POWER_MODE_NORMAL=2, POWER_MODE_OFF=0
        IBinder token = getMainDisplayToken();
        if (token == null) return false;

        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method setPower = sc.getMethod("setDisplayPowerMode", IBinder.class, int.class);
            setPower.invoke(null, token, mode);
            panelTurnedOff = !screenOn;
            return true;
        } catch (Throwable ignored) {
            return false;
        }
    }

    public synchronized boolean isPanelOff() {
        return panelTurnedOff;
    }

    public synchronized void restoreAll() {
        if (panelTurnedOff) {
            setDisplayPowerMode(true);
            panelTurnedOff = false;
        }
        if (!snapshotTaken) return;
        writeSetting("system", "accelerometer_rotation", origAccelRot);
        writeSetting("system", "user_rotation", origUserRot);
        writeSetting("system", "screen_off_timeout", origTimeout);
        writeSetting("global", "stay_on_while_plugged_in", origStayOn);
        snapshotTaken = false;
    }

    private static IBinder getMainDisplayToken() {
        // 1. Android 14-17: com.android.server.display.DisplayControl.getPhysicalDisplayIds()
        try {
            Class<?> dc = Class.forName("com.android.server.display.DisplayControl");
            Method getIds = dc.getMethod("getPhysicalDisplayIds");
            long[] ids = (long[]) getIds.invoke(null);
            if (ids != null && ids.length > 0) {
                Method getTok = dc.getMethod("getPhysicalDisplayToken", long.class);
                IBinder tok = (IBinder) getTok.invoke(null, ids[0]);
                if (tok != null) return tok;
            }
        } catch (Throwable ignored) {}

        // 2. Android 12-13: SurfaceControl.getPhysicalDisplayIds() / getPhysicalDisplayToken(long)
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method getIds = sc.getMethod("getPhysicalDisplayIds");
            long[] ids = (long[]) getIds.invoke(null);
            if (ids != null && ids.length > 0) {
                Method getTok = sc.getMethod("getPhysicalDisplayToken", long.class);
                IBinder tok = (IBinder) getTok.invoke(null, ids[0]);
                if (tok != null) return tok;
            }
        } catch (Throwable ignored) {}

        // 3. Fallback: SurfaceControl.getInternalDisplayToken()
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method getInt = sc.getMethod("getInternalDisplayToken");
            return (IBinder) getInt.invoke(null);
        } catch (Throwable ignored) {}

        return null;
    }
}
