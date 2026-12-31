package com.syncframe.daemon;

import android.graphics.Rect;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.net.LocalServerSocket;
import android.net.LocalSocket;
import android.os.IBinder;
import android.view.Surface;
import java.io.BufferedReader;
import java.io.DataOutputStream;
import java.io.InputStreamReader;
import java.lang.reflect.Constructor;
import java.lang.reflect.Method;
import java.nio.ByteBuffer;

/**
 * SyncFrame 2.0 Native Hardware Video Streamer (Phase 3 — Zero scrcpy-server!)
 * Captures the primary Android display via Android 14-17 DisplayManagerGlobal / SurfaceControl reflection,
 * encodes directly on the hardware MediaCodec (H.264 / H.265) and streams framed `SFV2` NALUs
 * over `localabstract:syncframe_video_v2`.
 */
public final class ScreenStreamer {

    public static final String VIDEO_SOCKET_NAME = "syncframe_video_v2";

    private volatile boolean streaming = false;
    private Thread acceptThread;
    private int screenWidth = 1080;
    private int screenHeight = 2400;

    public int getScreenWidth()  { return screenWidth; }
    public int getScreenHeight() { return screenHeight; }
    public boolean isStreaming() { return streaming; }

    public void probePhysicalSize() {
        try {
            Process p = new ProcessBuilder("wm", "size").redirectErrorStream(true).start();
            try (BufferedReader br = new BufferedReader(new InputStreamReader(p.getInputStream()))) {
                String line;
                while ((line = br.readLine()) != null) {
                    int idx = line.indexOf(':');
                    if (idx < 0) continue;
                    String rhs = line.substring(idx + 1).trim();
                    int xIdx = rhs.indexOf('x');
                    if (xIdx > 0) {
                        int w = Integer.parseInt(rhs.substring(0, xIdx).trim());
                        int h = Integer.parseInt(rhs.substring(xIdx + 1).trim());
                        if (w >= 320 && h >= 320) {
                            screenWidth = w;
                            screenHeight = h;
                        }
                    }
                }
            }
            p.waitFor();
        } catch (Throwable ignored) {}
    }

    public synchronized void startServer(final int maxDim, final int bitrateBps, final int fps, final boolean mtkSafe) {
        if (acceptThread != null && acceptThread.isAlive()) return;
        probePhysicalSize();
        streaming = true;
        acceptThread = new Thread(() -> runVideoServerLoop(maxDim, bitrateBps, fps, mtkSafe), "SyncFrameVideo");
        acceptThread.setDaemon(true);
        acceptThread.start();
    }

    public synchronized void stopServer() {
        streaming = false;
    }

    private void runVideoServerLoop(int maxDim, int bitrateBps, int fps, boolean mtkSafe) {
        try (LocalServerSocket server = new LocalServerSocket(VIDEO_SOCKET_NAME)) {
            while (streaming) {
                try (LocalSocket client = server.accept()) {
                    streamToClient(client, maxDim, bitrateBps, fps, mtkSafe);
                } catch (Throwable clientErr) {
                    // Ready for next Mirror client reconnect
                }
            }
        } catch (Throwable fatal) {
            System.err.println("SYNCFRAME_VIDEO_FATAL: " + fatal.getMessage());
        }
    }

    private void streamToClient(LocalSocket client, int maxDim, int bitrateBps, int fps, boolean mtkSafe) throws Exception {
        probePhysicalSize();
        int srcW = screenWidth;
        int srcH = screenHeight;
        double scale = Math.min(1.0, (double) maxDim / Math.max(srcW, srcH));
        int encW = EncoderProfiles.alignDimension((int) Math.round(srcW * scale), mtkSafe);
        int encH = EncoderProfiles.alignDimension((int) Math.round(srcH * scale), mtkSafe);

        MediaCodec codec = MediaCodec.createEncoderByType("video/avc");
        MediaFormat fmt = MediaFormat.createVideoFormat("video/avc", encW, encH);
        fmt.setInteger(MediaFormat.KEY_BIT_RATE, bitrateBps);
        fmt.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
        fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
        fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
        fmt.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 100_000L);
        codec.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
        Surface inputSurface = codec.createInputSurface();
        codec.start();

        Object virtualDisplayHandle = null;
        IBinder scToken = null;
        try {
            // 1. Android 14-17 path: DisplayManagerGlobal.createVirtualDisplay
            virtualDisplayHandle = createMirrorViaDisplayManager(encW, encH, inputSurface);
            // 2. Fallback for Android 11-14: SurfaceControl.createDisplay
            if (virtualDisplayHandle == null) {
                scToken = createMirrorViaSurfaceControl(srcW, srcH, encW, encH, inputSurface);
            }

            DataOutputStream dos = new DataOutputStream(client.getOutputStream());
            MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
            byte[] copyBuf = new byte[512 * 1024];

            while (streaming) {
                int outIdx = codec.dequeueOutputBuffer(info, 25_000L);
                if (outIdx >= 0) {
                    try {
                        if (info.size > 0) {
                            ByteBuffer bb = codec.getOutputBuffer(outIdx);
                            if (bb != null) {
                                bb.position(info.offset);
                                bb.limit(info.offset + info.size);
                                if (copyBuf.length < info.size) copyBuf = new byte[info.size];
                                bb.get(copyBuf, 0, info.size);

                                // SFV2 20-byte header: "SFV2" (4) + len (4) + ptsUs (8) + width (2) + height (2)
                                dos.writeByte('S'); dos.writeByte('F'); dos.writeByte('V'); dos.writeByte('2');
                                dos.writeInt(info.size);
                                dos.writeLong(info.presentationTimeUs);
                                dos.writeShort(encW);
                                dos.writeShort(encH);
                                dos.write(copyBuf, 0, info.size);
                                dos.flush();
                            }
                        }
                    } finally {
                        codec.releaseOutputBuffer(outIdx, false);
                    }
                }
            }
        } finally {
            releaseMirrorHandles(virtualDisplayHandle, scToken);
            try { codec.stop(); } catch (Throwable ignored) {}
            try { codec.release(); } catch (Throwable ignored) {}
            try { inputSurface.release(); } catch (Throwable ignored) {}
        }
    }

    private static Object createMirrorViaDisplayManager(int w, int h, Surface surface) {
        try {
            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            // Try modern Android 14-17 VirtualDisplayConfig.Builder path
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameMirror", w, h, 240);
            try { bldCls.getMethod("setSurface", Surface.class).invoke(bld, surface); } catch (Throwable ignored) {}
            // VIRTUAL_DISPLAY_FLAG_PUBLIC (1) | AUTO_MIRROR (16) = 17
            try { bldCls.getMethod("setFlags", int.class).invoke(bld, 17); } catch (Throwable ignored) {}
            Object cfg = bldCls.getMethod("build").invoke(bld);

            for (Method m : dmgCls.getMethods()) {
                if (!"createVirtualDisplay".equals(m.getName())) continue;
                Class<?>[] pt = m.getParameterTypes();
                // Look for overload accepting VirtualDisplayConfig
                int cfgIdx = -1;
                for (int i = 0; i < pt.length; ++i) {
                    if (pt[i].isAssignableFrom(cfgCls)) { cfgIdx = i; break; }
                }
                if (cfgIdx < 0) continue;
                Object[] args = new Object[pt.length];
                args[cfgIdx] = cfg;
                for (int i = 0; i < pt.length; ++i) {
                    if (i == cfgIdx) continue;
                    if (pt[i] == String.class) args[i] = "com.android.shell";
                }
                try {
                    Object vd = m.invoke(dmg, args);
                    if (vd != null) return vd;
                } catch (Throwable ignored) {}
            }
        } catch (Throwable ignored) {}
        return null;
    }

    private static IBinder createMirrorViaSurfaceControl(int srcW, int srcH, int dstW, int dstH, Surface surface) {
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            IBinder token = (IBinder) sc.getMethod("createDisplay", String.class, boolean.class).invoke(null, "SyncFrameMirror", true);
            if (token == null) return null;
            sc.getMethod("openTransaction").invoke(null);
            try {
                sc.getMethod("setDisplaySurface", IBinder.class, Surface.class).invoke(null, token, surface);
                sc.getMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class)
                        .invoke(null, token, 0, new Rect(0, 0, srcW, srcH), new Rect(0, 0, dstW, dstH));
                sc.getMethod("setDisplayLayerStack", IBinder.class, int.class).invoke(null, token, 0);
            } finally {
                sc.getMethod("closeTransaction").invoke(null);
            }
            return token;
        } catch (Throwable ignored) {
            return null;
        }
    }

    private static void releaseMirrorHandles(Object vd, IBinder scToken) {
        if (vd != null) {
            try { vd.getClass().getMethod("release").invoke(vd); } catch (Throwable ignored) {}
        }
        if (scToken != null) {
            try {
                Class<?> sc = Class.forName("android.view.SurfaceControl");
                sc.getMethod("destroyDisplay", IBinder.class).invoke(null, scToken);
            } catch (Throwable ignored) {}
        }
    }
}
