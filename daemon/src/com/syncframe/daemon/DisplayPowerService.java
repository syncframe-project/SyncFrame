package com.syncframe.daemon;

import android.os.IBinder;
import dalvik.system.PathClassLoader;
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
    private String lastError = "";

    private static Class<?> cachedDisplayControlClass;

    public static synchronized Class<?> loadDisplayControlClass() {
        if (cachedDisplayControlClass != null) return cachedDisplayControlClass;
        try {
            cachedDisplayControlClass = Class.forName("com.android.server.display.DisplayControl");
            return cachedDisplayControlClass;
        } catch (Throwable ignored) {}
        try {
            // Android 14-17: DisplayControl lives in /system/framework/services.jar!
            PathClassLoader loader = new PathClassLoader("/system/framework/services.jar", ClassLoader.getSystemClassLoader());
            cachedDisplayControlClass = loader.loadClass("com.android.server.display.DisplayControl");
            return cachedDisplayControlClass;
        } catch (Throwable ignored) {}
        return null;
    }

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
        } catch (Throwable ignored) {}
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
        lastError = "";
        IBinder token = getMainDisplayToken();
        if (token == null) {
            lastError = "display_token_null";
            return false;
        }

        // 1. Try SurfaceControl.setDisplayPowerMode(IBinder, int)
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method setPower = sc.getMethod("setDisplayPowerMode", IBinder.class, int.class);
            setPower.invoke(null, token, mode);
            panelTurnedOff = !screenOn;
            return true;
        } catch (Throwable t) {
            lastError = "SC:" + t.getClass().getSimpleName();
        }

        // 2. Try DisplayControl.setDisplayPowerMode(IBinder, int) (if relocated)
        try {
            Class<?> dc = loadDisplayControlClass();
            if (dc != null) {
                Method setPower = dc.getMethod("setDisplayPowerMode", IBinder.class, int.class);
                setPower.invoke(null, token, mode);
                panelTurnedOff = !screenOn;
                return true;
            }
        } catch (Throwable t) {
            lastError += "|DC:" + t.getClass().getSimpleName();
        }

        return false;
    }

    public synchronized boolean isPanelOff() { return panelTurnedOff; }
    public synchronized String getLastError() { return lastError; }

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

    public static IBinder getMainDisplayToken() {
        // 1. Android 14-17: DisplayControl loaded from /system/framework/services.jar!
        try {
            Class<?> dc = loadDisplayControlClass();
            if (dc != null) {
                Method getIds = dc.getMethod("getPhysicalDisplayIds");
                long[] ids = (long[]) getIds.invoke(null);
                if (ids != null && ids.length > 0) {
                    Method getTok = dc.getMethod("getPhysicalDisplayToken", long.class);
                    IBinder tok = (IBinder) getTok.invoke(null, ids[0]);
                    if (tok != null) return tok;
                }
            }
        } catch (Throwable ignored) {}

        // 2. Android 12-13: SurfaceControl.getPhysicalDisplayIds()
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

        // 3. Legacy fallback
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            return (IBinder) sc.getMethod("getInternalDisplayToken").invoke(null);
        } catch (Throwable ignored) {}

        return null;
    }
}
