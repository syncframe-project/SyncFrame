package com.syncframe.daemon;

import android.content.Context;
import android.view.Display;
import android.view.Surface;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.reflect.Constructor;
import java.lang.reflect.Method;

public final class VirtualDisplayManager {

    private static final int VD_FLAGS = 1 | 8 | 64 | 256 | 1024;

    private Object virtualDisplay;
    private int displayId = -1;
    private int currentWidth = 1280;
    private int currentHeight = 720;
    private int currentDpi = 160;
    private String lastError = "";

    public synchronized int getDisplayId() { return displayId; }
    public synchronized int getWidth() { return currentWidth; }
    public synchronized int getHeight() { return currentHeight; }
    public synchronized int getDpi() { return currentDpi; }
    public synchronized boolean isActive() { return virtualDisplay != null && displayId > 0; }
    public synchronized String getLastError() { return lastError; }

    public synchronized boolean createForSurface(int width, int height, int dpi, Surface outputSurface, boolean mtkSafe) {
        destroy();
        int w = EncoderProfiles.alignDimension(Math.max(480, Math.min(1920, width)), mtkSafe);
        int h = EncoderProfiles.alignDimension(Math.max(360, Math.min(1440, height)), mtkSafe);
        int d = Math.max(120, Math.min(320, dpi));
        StringBuilder errs = new StringBuilder();

        try {
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameDeX", w, h, d);
            try { bldCls.getMethod("setSurface", Surface.class).invoke(bld, outputSurface); } catch (Throwable ignored) {}
            try { bldCls.getMethod("setFlags", int.class).invoke(bld, VD_FLAGS); } catch (Throwable ignored) {}
            Object cfg = bldCls.getMethod("build").invoke(bld);

            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            Context fakeCtx = FakeContext.get();

            for (Method m : dmgCls.getDeclaredMethods()) {
                if (!"createVirtualDisplay".equals(m.getName())) continue;
                Class<?>[] pt = m.getParameterTypes();
                int cfgIdx = -1;
                for (int i = 0; i < pt.length; ++i) if (pt[i].isAssignableFrom(cfgCls)) { cfgIdx = i; break; }
                if (cfgIdx < 0) continue;
                Object[] args = new Object[pt.length];
                args[cfgIdx] = cfg;
                for (int i = 0; i < pt.length; ++i) {
                    if (i == cfgIdx) continue;
                    if (pt[i] == String.class) args[i] = FakeContext.PACKAGE_NAME;
                    else if (Context.class.isAssignableFrom(pt[i])) args[i] = fakeCtx;
                }
                try {
                    m.setAccessible(true);
                    Object vd = m.invoke(dmg, args);
                    if (vd != null) {
                        virtualDisplay = vd;
                        Display disp = (Display) vd.getClass().getMethod("getDisplay").invoke(vd);
                        displayId = (disp != null) ? disp.getDisplayId() : -1;
                        currentWidth = w; currentHeight = h; currentDpi = d; lastError = "";
                        return displayId > 0;
                    }
                } catch (Throwable t) { errs.append("DMG:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
            }
        } catch (Throwable t) { errs.append("Init:").append(DisplayPowerService.describeThrowable(t)).append(";"); }

        lastError = errs.toString();
        return false;
    }

    public synchronized boolean resize(int width, int height, int dpi, boolean mtkSafe) {
        if (virtualDisplay == null) return false;
        int w = EncoderProfiles.alignDimension(Math.max(480, Math.min(1920, width)), mtkSafe);
        int h = EncoderProfiles.alignDimension(Math.max(360, Math.min(1440, height)), mtkSafe);
        int d = Math.max(120, Math.min(320, dpi));
        try {
            virtualDisplay.getClass().getMethod("resize", int.class, int.class, int.class).invoke(virtualDisplay, w, h, d);
            currentWidth = w; currentHeight = h; currentDpi = d;
            return true;
        } catch (Throwable t) {
            lastError = "resize:" + DisplayPowerService.describeThrowable(t);
            return false;
        }
    }

    public synchronized boolean launchPackageOnVirtualDisplay(String pkg) {
        if (displayId <= 0 || pkg == null || pkg.isEmpty()) return false;
        try {
            String comp = "";
            Process rp = new ProcessBuilder("cmd", "package", "resolve-activity", "--brief", pkg).redirectErrorStream(true).start();
            try (BufferedReader br = new BufferedReader(new InputStreamReader(rp.getInputStream()))) {
                String line;
                while ((line = br.readLine()) != null) {
                    String s = line.trim();
                    if (s.contains("/") && !s.startsWith("priority")) comp = s;
                }
            }
            rp.waitFor();

            Process startProc;
            if (!comp.isEmpty()) {
                startProc = new ProcessBuilder("am", "start", "--display", String.valueOf(displayId), "--windowingMode", "1", "-f", "0x10200000", "-n", comp).start();
            } else {
                startProc = new ProcessBuilder("am", "start", "--display", String.valueOf(displayId), "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", pkg).start();
            }
            return startProc.waitFor() == 0;
        } catch (Throwable t) {
            lastError = "launch:" + DisplayPowerService.describeThrowable(t);
            return false;
        }
    }

    public static void cleanupPackageFromRecents(String pkg) {
        if (pkg == null || pkg.isEmpty()) return;
        try {
            String safe = pkg.replaceAll("[^A-Za-z0-9._]", "");
            if (safe.isEmpty()) return;
            String script =
                "for tid in $(dumpsys activity recents | grep -E 'Recent #[0-9]+:.*\\b" + safe + "\\b' | sed -n 's/.*#\\([0-9][0-9]*\\)[^0-9]*id=\\([0-9][0-9]*\\).*/\\2/p' | head -n 6); do " +
                "cmd activity remove-task $tid 2>/dev/null; am stack remove $tid 2>/dev/null; done; " +
                "am force-stop " + safe + " 2>/dev/null";
            new ProcessBuilder("sh", "-c", script).start().waitFor();
        } catch (Throwable ignored) {}
    }

    public synchronized void destroy() {
        if (virtualDisplay != null) {
            try { virtualDisplay.getClass().getMethod("release").invoke(virtualDisplay); } catch (Throwable ignored) {}
            virtualDisplay = null;
        }
        displayId = -1;
    }

    public synchronized String summary() { return "id=" + displayId + " " + currentWidth + "x" + currentHeight + "@" + currentDpi + "dpi"; }
}
