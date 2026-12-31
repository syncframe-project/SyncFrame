package com.syncframe.daemon;

import android.graphics.Rect;
import android.os.IBinder;
import android.view.Surface;
import java.lang.reflect.Method;

public final class VirtualDisplayManager {

    private IBinder displayToken;
    private int currentWidth = 0;
    private int currentHeight = 0;
    private int currentDpi = 240;

    public synchronized boolean createOrResize(int width, int height, int dpi, Surface outputSurface, boolean mtkSafe) {
        int w = EncoderProfiles.alignDimension(width, mtkSafe);
        int h = EncoderProfiles.alignDimension(height, mtkSafe);
        int d = Math.max(120, Math.min(640, dpi));

        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            if (displayToken == null) {
                Method createDisp = sc.getMethod("createDisplay", String.class, boolean.class);
                displayToken = (IBinder) createDisp.invoke(null, "SyncFrameFlex", true);
            }
            if (displayToken != null && outputSurface != null) {
                Method openTx = sc.getMethod("openTransaction");
                Method closeTx = sc.getMethod("closeTransaction");
                Method setSurf = sc.getMethod("setDisplaySurface", IBinder.class, Surface.class);
                Method setProj = sc.getMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class);
                Method setStack = sc.getMethod("setDisplayLayerStack", IBinder.class, int.class);

                openTx.invoke(null);
                try {
                    setSurf.invoke(null, displayToken, outputSurface);
                    Rect rect = new Rect(0, 0, w, h);
                    setProj.invoke(null, displayToken, 0, rect, rect);
                    setStack.invoke(null, displayToken, 0);
                } finally {
                    closeTx.invoke(null);
                }
            }
            currentWidth = w;
            currentHeight = h;
            currentDpi = d;
            return displayToken != null;
        } catch (Throwable ignored) {
            currentWidth = w;
            currentHeight = h;
            currentDpi = d;
            return false;
        }
    }

    public synchronized void destroy() {
        if (displayToken == null) return;
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method destroyDisp = sc.getMethod("destroyDisplay", IBinder.class);
            destroyDisp.invoke(null, displayToken);
        } catch (Throwable ignored) {}
        displayToken = null;
        currentWidth = 0;
        currentHeight = 0;
    }

    public synchronized String summary() {
        return currentWidth + "x" + currentHeight + "@" + currentDpi + "dpi";
    }
}
