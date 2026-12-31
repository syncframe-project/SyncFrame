package com.syncframe.daemon;

import android.os.IBinder;
import dalvik.system.PathClassLoader;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.reflect.InvocationTargetException;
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
    private static String cachedLoadTrace = "";

    private static String describeThrowable(Throwable t) {
        if (t instanceof InvocationTargetException && t.getCause() != null) {
            t = t.getCause();
        }
        String msg = t.getMessage();
        return t.getClass().getSimpleName() + (msg != null && !msg.isEmpty() ? (":" + msg) : "");
    }

    private static void ensureAndroidServersNativeLib(ClassLoader loader) {
        // 1. Official Android ART internal binding: Runtime.getRuntime().loadLibrary0(ClassLoader, "android_servers")
        try {
            Method m = Runtime.class.getDeclaredMethod("loadLibrary0", ClassLoader.class, String.class);
            m.setAccessible(true);
            m.invoke(Runtime.getRuntime(), loader, "android_servers");
            return;
        } catch (Throwable ignored) {}

        // 2. Fallback direct shared-object load
        for (String path : new String[]{"/system/lib64/libandroid_servers.so", "/system/lib/libandroid_servers.so"}) {
            try {
                System.load(path);
                return;
            } catch (Throwable ignored) {}
        }
    }

    public static synchronized Class<?> loadDisplayControlClass() {
        if (cachedDisplayControlClass != null) return cachedDisplayControlClass;
        StringBuilder trace = new StringBuilder();

        // 1. Direct load
        try {
            cachedDisplayControlClass = Class.forName("com.android.server.display.DisplayControl");
            return cachedDisplayControlClass;
        } catch (Throwable t) {
            trace.append("direct:").append(describeThrowable(t)).append(";");
        }

        // 2. Android 14-17 official scrcpy recipe: ClassLoaderFactory(targetSdk=0, isNamespaceShared=true) + loadLibrary0("android_servers")
        try {
            Class<?> clf = Class.forName("com.android.internal.os.ClassLoaderFactory");
            Method create = clf.getDeclaredMethod(
                    "createClassLoader",
                    String.class, String.class, String.class,
                    ClassLoader.class, int.class, boolean.class, String.class);
            create.setAccessible(true);
            ClassLoader loader = (ClassLoader) create.invoke(
                    null,
                    "/system/framework/services.jar",
                    null,
                    null,
                    ClassLoader.getSystemClassLoader(),
                    0,
                    true,
                    null);
            if (loader != null) {
                ensureAndroidServersNativeLib(loader);
                cachedDisplayControlClass = Class.forName("com.android.server.display.DisplayControl", true, loader);
                return cachedDisplayControlClass;
            }
        } catch (Throwable t) {
            trace.append("clf:").append(describeThrowable(t)).append(";");
        }

        // 3. Fallback: PathClassLoader with /system/lib64
        try {
            PathClassLoader loader = new PathClassLoader(
                    "/system/framework/services.jar",
                    "/system/lib64:/system/lib",
                    ClassLoader.getSystemClassLoader());
            ensureAndroidServersNativeLib(loader);
            cachedDisplayControlClass = Class.forName("com.android.server.display.DisplayControl", true, loader);
            return cachedDisplayControlClass;
        } catch (Throwable t) {
            trace.append("pcl:").append(describeThrowable(t)).append(";");
        }

        cachedLoadTrace = trace.toString();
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
        StringBuilder errs = new StringBuilder();
        IBinder token = getMainDisplayToken(errs);

        if (token != null) {
            try {
                Class<?> sc = Class.forName("android.view.SurfaceControl");
                Method setPower = sc.getDeclaredMethod("setDisplayPowerMode", IBinder.class, int.class);
                setPower.setAccessible(true);
                setPower.invoke(null, token, mode);
                panelTurnedOff = !screenOn;
                lastError = "";
                return true;
            } catch (Throwable t) {
                errs.append("SC:").append(describeThrowable(t)).append(";");
            }

            try {
                Class<?> dc = loadDisplayControlClass();
                if (dc != null) {
                    Method setPower = dc.getDeclaredMethod("setDisplayPowerMode", IBinder.class, int.class);
                    setPower.setAccessible(true);
                    setPower.invoke(null, token, mode);
                    panelTurnedOff = !screenOn;
                    lastError = "";
                    return true;
                }
            } catch (Throwable t) {
                errs.append("DC:").append(describeThrowable(t)).append(";");
            }
        }

        // Android 15-17 DisplayManagerGlobal fallback
        try {
            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            for (Method m : dmgCls.getDeclaredMethods()) {
                if ("setDisplayPowerMode".equals(m.getName()) && m.getParameterTypes().length == 2) {
                    m.setAccessible(true);
                    m.invoke(dmg, 0, mode);
                    panelTurnedOff = !screenOn;
                    lastError = "";
                    return true;
                }
            }
        } catch (Throwable t) {
            errs.append("DMG:").append(describeThrowable(t)).append(";");
        }

        // Append available power/token methods for instant Android 17 diagnostics if ROM changed signatures
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            StringBuilder found = new StringBuilder("availSC[");
            for (Method m : sc.getDeclaredMethods()) {
                String n = m.getName();
                if (n.contains("Power") || n.contains("PhysicalDisplay")) found.append(n).append(",");
            }
            found.append("]");
            errs.append(found);
        } catch (Throwable ignored) {}

        lastError = errs.toString();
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
        return getMainDisplayToken(null);
    }

    private static IBinder getMainDisplayToken(StringBuilder errs) {
        try {
            Class<?> dc = loadDisplayControlClass();
            if (dc != null) {
                Method getIds = dc.getDeclaredMethod("getPhysicalDisplayIds");
                getIds.setAccessible(true);
                long[] ids = (long[]) getIds.invoke(null);
                if (ids != null && ids.length > 0) {
                    Method getTok = dc.getDeclaredMethod("getPhysicalDisplayToken", long.class);
                    getTok.setAccessible(true);
                    IBinder tok = (IBinder) getTok.invoke(null, ids[0]);
                    if (tok != null) return tok;
                }
            } else if (errs != null && !cachedLoadTrace.isEmpty()) {
                errs.append("loadDC[").append(cachedLoadTrace).append("];");
            }
        } catch (Throwable t) {
            if (errs != null) errs.append("dcTok:").append(describeThrowable(t)).append(";");
        }

        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method getIds = sc.getDeclaredMethod("getPhysicalDisplayIds");
            getIds.setAccessible(true);
            long[] ids = (long[]) getIds.invoke(null);
            if (ids != null && ids.length > 0) {
                Method getTok = sc.getDeclaredMethod("getPhysicalDisplayToken", long.class);
                getTok.setAccessible(true);
                IBinder tok = (IBinder) getTok.invoke(null, ids[0]);
                if (tok != null) return tok;
            }
        } catch (Throwable t) {
            if (errs != null) errs.append("scIds:").append(describeThrowable(t)).append(";");
        }

        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method getInt = sc.getDeclaredMethod("getInternalDisplayToken");
            getInt.setAccessible(true);
            IBinder tok = (IBinder) getInt.invoke(null);
            if (tok != null) return tok;
        } catch (Throwable t) {
            if (errs != null) errs.append("scInt:").append(describeThrowable(t)).append(";");
        }

        return null;
    }
}
