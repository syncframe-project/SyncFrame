package com.syncframe.daemon;

import android.os.IBinder;
import android.os.SystemClock;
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
    private String origShowIme = "";
    private String origBrightMode = "";
    private String origBrightness = "";
    private boolean snapshotTaken = false;
    private boolean stayAwakeActive = false;
    private boolean panelTurnedOff = false;
    private boolean usedDimFallback = false;
    private String lastError = "";
    private String activeMethod = "none";

    private static Class<?> cachedDisplayControlClass;
    private static String cachedLoadTrace = "";
    private Object powerManagerService;

    public static String describeThrowable(Throwable t) {
        if (t instanceof InvocationTargetException && t.getCause() != null) t = t.getCause();
        String msg = t.getMessage();
        return t.getClass().getSimpleName() + (msg != null && !msg.isEmpty() ? (":" + msg) : "");
    }

    private static void ensureAndroidServersNativeLib(Class<?> targetClass, ClassLoader loader) {
        try {
            Method m = Runtime.class.getDeclaredMethod("loadLibrary0", Class.class, String.class);
            m.setAccessible(true);
            m.invoke(Runtime.getRuntime(), targetClass, "android_servers");
            return;
        } catch (Throwable ignored) {}
        try {
            Method m = Runtime.class.getDeclaredMethod("loadLibrary0", ClassLoader.class, String.class);
            m.setAccessible(true);
            m.invoke(Runtime.getRuntime(), loader, "android_servers");
            return;
        } catch (Throwable ignored) {}
        for (String path : new String[]{"/system/lib64/libandroid_servers.so", "/system/lib/libandroid_servers.so"}) {
            try { System.load(path); return; } catch (Throwable ignored) {}
        }
    }

    public static synchronized Class<?> loadDisplayControlClass() {
        if (cachedDisplayControlClass != null) return cachedDisplayControlClass;
        StringBuilder trace = new StringBuilder();
        try {
            cachedDisplayControlClass = Class.forName("com.android.server.display.DisplayControl");
            return cachedDisplayControlClass;
        } catch (Throwable t) { trace.append("direct:").append(describeThrowable(t)).append(";"); }
        try {
            Class<?> clf = Class.forName("com.android.internal.os.ClassLoaderFactory");
            Method create = clf.getDeclaredMethod(
                    "createClassLoader",
                    String.class, String.class, String.class,
                    ClassLoader.class, int.class, boolean.class, String.class);
            create.setAccessible(true);
            ClassLoader loader = (ClassLoader) create.invoke(
                    null, "/system/framework/services.jar", null, null,
                    ClassLoader.getSystemClassLoader(), 0, true, null);
            if (loader != null) {
                Class<?> cls = Class.forName("com.android.server.display.DisplayControl", true, loader);
                ensureAndroidServersNativeLib(cls, loader);
                cachedDisplayControlClass = cls;
                return cachedDisplayControlClass;
            }
        } catch (Throwable t) { trace.append("clf:").append(describeThrowable(t)).append(";"); }
        try {
            PathClassLoader loader = new PathClassLoader(
                    "/system/framework/services.jar", "/system/lib64:/system/lib",
                    ClassLoader.getSystemClassLoader());
            Class<?> cls = Class.forName("com.android.server.display.DisplayControl", true, loader);
            ensureAndroidServersNativeLib(cls, loader);
            cachedDisplayControlClass = cls;
            return cachedDisplayControlClass;
        } catch (Throwable t) { trace.append("pcl:").append(describeThrowable(t)).append(";"); }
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
        } catch (Throwable t) { return ""; }
    }

    private static boolean writeSetting(String ns, String key, String val) {
        if (val == null || val.isEmpty()) return false;
        try {
            Process p = new ProcessBuilder("settings", "put", ns, key, val).start();
            return p.waitFor() == 0;
        } catch (Throwable ignored) { return false; }
    }

    private static void deleteSetting(String ns, String key) {
        try {
            Process p = new ProcessBuilder("settings", "delete", ns, key).start();
            p.waitFor();
        } catch (Throwable ignored) {}
    }

    public synchronized void captureSnapshot() {
        if (snapshotTaken) return;
        origAccelRot   = readSetting("system", "accelerometer_rotation");
        origUserRot    = readSetting("system", "user_rotation");
        origTimeout    = readSetting("system", "screen_off_timeout");
        origStayOn     = readSetting("global", "stay_on_while_plugged_in");
        origShowIme    = readSetting("secure", "show_ime_with_hard_keyboard");
        origBrightMode = readSetting("system", "screen_brightness_mode");
        origBrightness = readSetting("system", "screen_brightness");
        snapshotTaken = true;
    }

    public synchronized void enableStayAwakeAndHideSoftIme() {
        captureSnapshot();
        if (!stayAwakeActive) {
            writeSetting("global", "stay_on_while_plugged_in", "7");
            writeSetting("system", "screen_off_timeout", "1800000"); // 30 min while mirroring
            writeSetting("secure", "show_ime_with_hard_keyboard", "0"); // Suppress phone soft keyboard while PC keyboard is active
            stayAwakeActive = true;
        }
        pulseUserActivity();
    }

    public void pulseUserActivity() {
        try {
            if (powerManagerService == null) {
                Class<?> sm = Class.forName("android.os.ServiceManager");
                IBinder b = (IBinder) sm.getMethod("getService", String.class).invoke(null, "power");
                if (b != null) {
                    Class<?> stub = Class.forName("android.os.IPowerManager$Stub");
                    powerManagerService = stub.getMethod("asInterface", IBinder.class).invoke(null, b);
                }
            }
            if (powerManagerService != null) {
                long now = SystemClock.uptimeMillis();
                for (Method m : powerManagerService.getClass().getMethods()) {
                    if (!"userActivity".equals(m.getName())) continue;
                    Class<?>[] pt = m.getParameterTypes();
                    if (pt.length == 4 && pt[0] == int.class && pt[1] == long.class) {
                        m.invoke(powerManagerService, 0, now, 0, 0);
                        return;
                    } else if (pt.length == 3 && pt[0] == long.class) {
                        m.invoke(powerManagerService, now, 0, 0);
                        return;
                    }
                }
            }
        } catch (Throwable ignored) {}
    }

    public synchronized boolean setDisplayPowerMode(boolean screenOn) {
        captureSnapshot();
        if (!screenOn) enableStayAwakeAndHideSoftIme();
        int mode = screenOn ? 2 : 0;
        StringBuilder errs = new StringBuilder();

        if (screenOn && usedDimFallback) {
            writeSetting("system", "screen_brightness", origBrightness.isEmpty() ? "140" : origBrightness);
            if (!origBrightMode.isEmpty()) writeSetting("system", "screen_brightness_mode", origBrightMode);
            usedDimFallback = false;
            panelTurnedOff = false;
            activeMethod = "OledDimRestore";
            lastError = "";
            return true;
        }

        IBinder token = getMainDisplayToken(errs);
        if (token != null) {
            try {
                Class<?> sc = Class.forName("android.view.SurfaceControl");
                Method setPower = sc.getDeclaredMethod("setDisplayPowerMode", IBinder.class, int.class);
                setPower.setAccessible(true);
                setPower.invoke(null, token, mode);
                panelTurnedOff = !screenOn;
                usedDimFallback = false;
                activeMethod = "SurfaceControl";
                lastError = "";
                return true;
            } catch (Throwable t) { errs.append("SC:").append(describeThrowable(t)).append(";"); }

            try {
                Class<?> dc = loadDisplayControlClass();
                if (dc != null) {
                    Method setPower = dc.getDeclaredMethod("setDisplayPowerMode", IBinder.class, int.class);
                    setPower.setAccessible(true);
                    setPower.invoke(null, token, mode);
                    panelTurnedOff = !screenOn;
                    usedDimFallback = false;
                    activeMethod = "DisplayControl";
                    lastError = "";
                    return true;
                }
            } catch (Throwable t) { errs.append("DC:").append(describeThrowable(t)).append(";"); }
        }

        if (!screenOn) {
            origBrightMode = readSetting("system", "screen_brightness_mode");
            origBrightness = readSetting("system", "screen_brightness");
            writeSetting("system", "screen_brightness_mode", "0");
            if (writeSetting("system", "screen_brightness", "0")) {
                panelTurnedOff = true;
                usedDimFallback = true;
                activeMethod = "OledMinDim";
                lastError = "hwBlocked(" + errs.toString() + ")";
                return true;
            }
        } else {
            writeSetting("system", "screen_brightness", origBrightness.isEmpty() ? "140" : origBrightness);
            if (!origBrightMode.isEmpty()) writeSetting("system", "screen_brightness_mode", origBrightMode);
            panelTurnedOff = false;
            usedDimFallback = false;
            activeMethod = "OledDimRestore";
            lastError = "";
            return true;
        }

        lastError = errs.toString();
        return false;
    }

    public synchronized boolean isPanelOff() { return panelTurnedOff; }
    public synchronized String getLastError() { return lastError; }
    public synchronized String getActiveMethod() { return activeMethod; }

    public synchronized void restoreAll() {
        if (panelTurnedOff) {
            setDisplayPowerMode(true);
            panelTurnedOff = false;
        }
        if (!snapshotTaken) return;
        if (!origAccelRot.isEmpty()) writeSetting("system", "accelerometer_rotation", origAccelRot);
        if (!origUserRot.isEmpty())  writeSetting("system", "user_rotation", origUserRot);
        if (!origTimeout.isEmpty())  writeSetting("system", "screen_off_timeout", origTimeout);
        if (!origStayOn.isEmpty())   writeSetting("global", "stay_on_while_plugged_in", origStayOn);
        else deleteSetting("global", "stay_on_while_plugged_in");
        if (!origShowIme.isEmpty())  writeSetting("secure", "show_ime_with_hard_keyboard", origShowIme);
        else writeSetting("secure", "show_ime_with_hard_keyboard", "1");
        if (!origBrightness.isEmpty()) writeSetting("system", "screen_brightness", origBrightness);
        if (!origBrightMode.isEmpty()) writeSetting("system", "screen_brightness_mode", origBrightMode);
        try { new ProcessBuilder("wm", "size", "reset").start().waitFor(); } catch (Throwable ignored) {}
        try { new ProcessBuilder("wm", "density", "reset").start().waitFor(); } catch (Throwable ignored) {}
        stayAwakeActive = false;
        snapshotTaken = false;
    }

    public static IBinder getMainDisplayToken() { return getMainDisplayToken(null); }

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
