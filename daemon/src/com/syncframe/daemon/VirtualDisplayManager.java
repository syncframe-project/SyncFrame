package com.syncframe.daemon;

import android.content.Context;
import android.view.Display;
import android.view.Surface;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.reflect.Constructor;
import java.lang.reflect.Method;
import java.util.concurrent.ConcurrentHashMap;

public final class VirtualDisplayManager {

    public static final int MAX_SLOTS = 3;
    private static final int VD_FLAGS = 1 | 8 | 64 | 256 | 1024;

    private static final class SlotState {
        Object virtualDisplay;
        int displayId = -1;
        int width = 1280;
        int height = 720;
        int dpi = 160;
    }

    private final ConcurrentHashMap<Integer, SlotState> slots = new ConcurrentHashMap<>();
    private volatile int activeFocusedSlot = 0;
    private volatile String lastError = "";

    private SlotState getOrCreateSlot(int slot) {
        int s = Math.max(0, Math.min(MAX_SLOTS - 1, slot));
        SlotState st = slots.get(s);
        if (st == null) { st = new SlotState(); slots.put(s, st); }
        return st;
    }

    public synchronized int getDisplayId() { return getDisplayId(activeFocusedSlot); }
    public synchronized int getDisplayId(int slot) { SlotState st = slots.get(slot); return st != null ? st.displayId : -1; }
    public synchronized int getWidth() { return getWidth(activeFocusedSlot); }
    public synchronized int getWidth(int slot) { SlotState st = slots.get(slot); return st != null ? st.width : 1280; }
    public synchronized int getHeight() { return getHeight(activeFocusedSlot); }
    public synchronized int getHeight(int slot) { SlotState st = slots.get(slot); return st != null ? st.height : 720; }
    public synchronized int getDpi(int slot) { SlotState st = slots.get(slot); return st != null ? st.dpi : 160; }
    public synchronized boolean isActive() { return isActive(activeFocusedSlot); }
    public synchronized boolean isActive(int slot) { SlotState st = slots.get(slot); return st != null && st.virtualDisplay != null && st.displayId > 0; }
    public synchronized String getLastError() { return lastError; }
    public synchronized void setFocusedSlot(int slot) { activeFocusedSlot = Math.max(0, Math.min(MAX_SLOTS - 1, slot)); }

    public synchronized boolean createForSurface(int width, int height, int dpi, Surface outputSurface, boolean mtkSafe) {
        return createForSurface(0, width, height, dpi, outputSurface, mtkSafe);
    }

    public synchronized boolean createForSurface(int slot, int width, int height, int dpi, Surface outputSurface, boolean mtkSafe) {
        int s = Math.max(0, Math.min(MAX_SLOTS - 1, slot));
        destroySlot(s);
        int w = EncoderProfiles.alignDimension(Math.max(960, Math.min(1920, width)), mtkSafe);
        int h = EncoderProfiles.alignDimension(Math.max(600, Math.min(1200, height)), mtkSafe);
        int d = Math.max(130, Math.min(180, dpi));
        StringBuilder errs = new StringBuilder();

        try {
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameDeX_" + s, w, h, d);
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
                        SlotState st = getOrCreateSlot(s);
                        st.virtualDisplay = vd;
                        Display disp = (Display) vd.getClass().getMethod("getDisplay").invoke(vd);
                        st.displayId = (disp != null) ? disp.getDisplayId() : -1;
                        st.width = w; st.height = h; st.dpi = d;
                        activeFocusedSlot = s;
                        lastError = "";
                        return st.displayId > 0;
                    }
                } catch (Throwable t) { errs.append("DMG:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
            }
        } catch (Throwable t) { errs.append("Init:").append(DisplayPowerService.describeThrowable(t)).append(";"); }

        lastError = errs.toString();
        return false;
    }

    public synchronized boolean resize(int width, int height, int dpi, boolean mtkSafe) {
        return resize(activeFocusedSlot, width, height, dpi, mtkSafe);
    }

    public synchronized boolean resize(int slot, int width, int height, int dpi, boolean mtkSafe) {
        SlotState st = slots.get(slot);
        if (st == null || st.virtualDisplay == null) return false;
        int w = EncoderProfiles.alignDimension(Math.max(960, Math.min(1920, width)), mtkSafe);
        int h = EncoderProfiles.alignDimension(Math.max(600, Math.min(1200, height)), mtkSafe);
        int d = Math.max(130, Math.min(180, dpi));
        try {
            st.virtualDisplay.getClass().getMethod("resize", int.class, int.class, int.class).invoke(st.virtualDisplay, w, h, d);
            st.width = w; st.height = h; st.dpi = d;
            return true;
        } catch (Throwable t) {
            lastError = "resize:" + DisplayPowerService.describeThrowable(t);
            return false;
        }
    }

    public synchronized boolean launchPackageOnVirtualDisplay(String pkg) {
        return launchPackageOnVirtualDisplay(activeFocusedSlot, pkg);
    }

    public synchronized boolean launchPackageOnVirtualDisplay(int slot, String pkg) {
        SlotState st = slots.get(slot);
        if (st == null || st.displayId <= 0 || pkg == null || pkg.isEmpty()) return false;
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
                startProc = new ProcessBuilder("am", "start", "--display", String.valueOf(st.displayId), "--windowingMode", "1", "-f", "0x10200000", "-n", comp).start();
            } else {
                startProc = new ProcessBuilder("am", "start", "--display", String.valueOf(st.displayId), "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", pkg).start();
            }
            activeFocusedSlot = slot;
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

    public synchronized void destroySlot(int slot) {
        SlotState st = slots.remove(slot);
        if (st != null && st.virtualDisplay != null) {
            try { st.virtualDisplay.getClass().getMethod("release").invoke(st.virtualDisplay); } catch (Throwable ignored) {}
            st.virtualDisplay = null; st.displayId = -1;
        }
    }

    public synchronized void destroy() { for (int s = 0; s < MAX_SLOTS; ++s) destroySlot(s); }

    public synchronized String summary() {
        StringBuilder sb = new StringBuilder();
        for (int s = 0; s < MAX_SLOTS; ++s) {
            SlotState st = slots.get(s);
            if (st != null && st.displayId > 0) {
                if (sb.length() > 0) sb.append(", ");
                sb.append("slot").append(s).append("=").append(st.displayId).append("(").append(st.width).append("x").append(st.height).append("@").append(st.dpi).append(")");
            }
        }
        return sb.length() > 0 ? sb.toString() : "idle";
    }
}
