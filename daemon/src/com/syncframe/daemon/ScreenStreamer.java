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
import java.io.InputStream;
import java.io.InputStreamReader;
import java.lang.reflect.Constructor;
import java.lang.reflect.Method;
import java.nio.ByteBuffer;

/**
 * SyncFrame 2.0 Modern Hardware Video Streamer (Phase 4.5-A)
 * - Negotiates best hardware codec: AV1 (codecId=3) -> H.265/HEVC (codecId=2) -> H.264 (codecId=1)
 * - Streams framed `SFV3` 24-byte packets over `localabstract:syncframe_video_v2`
 * - Uses shared-namespace DisplayControl (services.jar + libandroid_servers.so) & DisplayManagerGlobal
 */
public final class ScreenStreamer {

    public static final String VIDEO_SOCKET_NAME = "syncframe_video_v2";
    public static final int CODEC_H264 = 1;
    public static final int CODEC_HEVC = 2;
    public static final int CODEC_AV1  = 3;

    private volatile boolean streaming = false;
    private Thread acceptThread;
    private int screenWidth = 1080;
    private int screenHeight = 2400;
    private volatile String activeCapturePath = "idle";
    private volatile String activeCodecLabel = "HEVC";

    public int getScreenWidth()  { return screenWidth; }
    public int getScreenHeight() { return screenHeight; }
    public boolean isStreaming() { return streaming; }
    public String getActiveCapturePath() { return activeCapturePath; }
    public String getActiveCodecLabel()  { return activeCodecLabel; }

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

    public synchronized void startServer(final int maxDim, final int bitrateBps, final int fps, final EncoderProfiles.CodecCaps caps) {
        if (acceptThread != null && acceptThread.isAlive()) return;
        probePhysicalSize();
        streaming = true;
        acceptThread = new Thread(() -> runVideoServerLoop(maxDim, bitrateBps, fps, caps), "SyncFrameVideo");
        acceptThread.setDaemon(true);
        acceptThread.start();
    }

    public synchronized void stopServer() {
        streaming = false;
    }

    private void runVideoServerLoop(int maxDim, int bitrateBps, int fps, EncoderProfiles.CodecCaps caps) {
        try (LocalServerSocket server = new LocalServerSocket(VIDEO_SOCKET_NAME)) {
            while (streaming) {
                try (LocalSocket client = server.accept()) {
                    streamToClient(client, maxDim, bitrateBps, fps, caps);
                } catch (Throwable ignored) {}
            }
        } catch (Throwable fatal) {
            System.err.println("SYNCFRAME_VIDEO_FATAL: " + fatal.getMessage());
        }
    }

    /**
     * SFV3 24-byte Header:
     * [0..3]   "SFV3"
     * [4]      codecId (1=H264, 2=HEVC, 3=AV1)
     * [5]      flags   (bit0=config, bit1=keyframe)
     * [6..7]   reserved (0)
     * [8..11]  payloadLen (BE32)
     * [12..19] ptsUs (BE64)
     * [20..21] width (BE16)
     * [22..23] height (BE16)
     */
    private static void writeSfv3Packet(DataOutputStream dos, int codecId, int flags, byte[] buf, int len, long ptsUs, int w, int h) throws Exception {
        dos.writeByte('S'); dos.writeByte('F'); dos.writeByte('V'); dos.writeByte('3');
        dos.writeByte(codecId);
        dos.writeByte(flags);
        dos.writeShort(0);
        dos.writeInt(len);
        dos.writeLong(ptsUs);
        dos.writeShort(w);
        dos.writeShort(h);
        dos.write(buf, 0, len);
        dos.flush();
    }

    private void streamToClient(LocalSocket client, int maxDim, int bitrateBps, int fps, EncoderProfiles.CodecCaps caps) throws Exception {
        probePhysicalSize();
        int srcW = screenWidth;
        int srcH = screenHeight;
        double scale = Math.min(1.0, (double) maxDim / Math.max(srcW, srcH));
        int encW = EncoderProfiles.alignDimension((int) Math.round(srcW * scale), caps.isMediaTek);
        int encH = EncoderProfiles.alignDimension((int) Math.round(srcH * scale), caps.isMediaTek);

        DataOutputStream dos = new DataOutputStream(client.getOutputStream());

        // Prefer modern hardware codecs: AV1 -> H.265 (HEVC) -> H.264
        String mime = "video/avc";
        int codecId = CODEC_H264;
        if (caps.hasAv1) {
            mime = "video/av01";
            codecId = CODEC_AV1;
            activeCodecLabel = "AV1";
        } else if (caps.hasHevc) {
            mime = "video/hevc";
            codecId = CODEC_HEVC;
            activeCodecLabel = "H.265/HEVC";
        } else {
            activeCodecLabel = "H.264";
        }

        // Attempt 1: Modern Hardware MediaCodec (AV1 / H.265 / H.264) + DisplayControl / DisplayManagerGlobal
        boolean worked = tryMediaCodecSurfaceStream(dos, mime, codecId, srcW, srcH, encW, encH, bitrateBps, fps);
        if (!worked && codecId != CODEC_H264 && streaming) {
            // Retry hardware MediaCodec with H.264 in case ROM restricts HEVC/AV1 surface encoding
            activeCodecLabel = "H.264";
            worked = tryMediaCodecSurfaceStream(dos, "video/avc", CODEC_H264, srcW, srcH, encW, encH, bitrateBps, fps);
        }
        if (!worked && streaming) {
            // Last-resort Android 17 safety fallback
            activeCodecLabel = "H.264 (Rescue)";
            activeCapturePath = "screenrecord-h264";
            runScreenrecordH264Loop(dos, encW, encH, Math.min(bitrateBps, 6_000_000));
        }
    }

    private boolean tryMediaCodecSurfaceStream(DataOutputStream dos, String mime, int codecId,
                                               int srcW, int srcH, int encW, int encH, int bitrateBps, int fps) {
        MediaCodec codec = null;
        Surface inputSurface = null;
        Object virtualDisplay = null;
        IBinder displayToken = null;
        boolean usedDisplayControl = false;

        try {
            codec = MediaCodec.createEncoderByType(mime);
            MediaFormat fmt = MediaFormat.createVideoFormat(mime, encW, encH);
            fmt.setInteger(MediaFormat.KEY_BIT_RATE, bitrateBps);
            fmt.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
            fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
            fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
            fmt.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 80_000L);
            codec.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            inputSurface = codec.createInputSurface();
            codec.start();

            // Path A: Android 14-17 DisplayControl.createDisplay (from services.jar + libandroid_servers.so)
            Class<?> dc = DisplayPowerService.loadDisplayControlClass();
            if (dc != null) {
                try {
                    displayToken = (IBinder) dc.getMethod("createDisplay", String.class, boolean.class)
                            .invoke(null, "SyncFrameMirror", false);
                    if (displayToken != null && bindDisplaySurface(displayToken, inputSurface, srcW, srcH, encW, encH)) {
                        usedDisplayControl = true;
                        activeCapturePath = "DisplayControl+" + activeCodecLabel;
                    } else {
                        displayToken = null;
                    }
                } catch (Throwable ignored) { displayToken = null; }
            }

            // Path B: Android 14-17 DisplayManagerGlobal.createVirtualDisplay(VirtualDisplayConfig)
            if (displayToken == null) {
                virtualDisplay = createMirrorViaDisplayManager(encW, encH, inputSurface);
                if (virtualDisplay != null) {
                    activeCapturePath = "DisplayManager+" + activeCodecLabel;
                }
            }

            // Path C: Legacy SurfaceControl.createDisplay
            if (displayToken == null && virtualDisplay == null) {
                try {
                    Class<?> sc = Class.forName("android.view.SurfaceControl");
                    displayToken = (IBinder) sc.getMethod("createDisplay", String.class, boolean.class)
                            .invoke(null, "SyncFrameMirror", false);
                    if (displayToken != null && bindDisplaySurface(displayToken, inputSurface, srcW, srcH, encW, encH)) {
                        activeCapturePath = "SurfaceControl+" + activeCodecLabel;
                    } else {
                        displayToken = null;
                    }
                } catch (Throwable ignored) { displayToken = null; }
            }

            if (displayToken == null && virtualDisplay == null) return false;

            MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
            byte[] copyBuf = new byte[512 * 1024];
            long startMs = System.currentTimeMillis();
            boolean producedVideoFrame = false;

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

                                int pktFlags = 0;
                                if ((info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) pktFlags |= 1;
                                if ((info.flags & MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0) pktFlags |= 2;

                                writeSfv3Packet(dos, codecId, pktFlags, copyBuf, info.size, info.presentationTimeUs, encW, encH);
                                if ((pktFlags & 1) == 0) producedVideoFrame = true;
                            }
                        }
                    } finally {
                        codec.releaseOutputBuffer(outIdx, false);
                    }
                } else if (!producedVideoFrame && (System.currentTimeMillis() - startMs) > 1500L) {
                    return false;
                }
            }
            return producedVideoFrame;
        } catch (Throwable t) {
            return false;
        } finally {
            if (virtualDisplay != null) {
                try { virtualDisplay.getClass().getMethod("release").invoke(virtualDisplay); } catch (Throwable ignored) {}
            }
            if (displayToken != null) {
                try {
                    if (usedDisplayControl) {
                        Class<?> dc = DisplayPowerService.loadDisplayControlClass();
                        if (dc != null) dc.getMethod("destroyDisplay", IBinder.class).invoke(null, displayToken);
                    } else {
                        Class.forName("android.view.SurfaceControl").getMethod("destroyDisplay", IBinder.class).invoke(null, displayToken);
                    }
                } catch (Throwable ignored) {}
            }
            if (codec != null) {
                try { codec.stop(); } catch (Throwable ignored) {}
                try { codec.release(); } catch (Throwable ignored) {}
            }
            if (inputSurface != null) {
                try { inputSurface.release(); } catch (Throwable ignored) {}
            }
        }
    }

    private static Object createMirrorViaDisplayManager(int w, int h, Surface surface) {
        try {
            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameMirror", w, h, 240);
            try { bldCls.getMethod("setSurface", Surface.class).invoke(bld, surface); } catch (Throwable ignored) {}
            try { bldCls.getMethod("setFlags", int.class).invoke(bld, 17); } catch (Throwable ignored) {}
            Object cfg = bldCls.getMethod("build").invoke(bld);

            for (Method m : dmgCls.getMethods()) {
                if (!"createVirtualDisplay".equals(m.getName())) continue;
                Class<?>[] pt = m.getParameterTypes();
                int cfgIdx = -1;
                for (int i = 0; i < pt.length; ++i) {
                    if (pt[i].isAssignableFrom(cfgCls)) { cfgIdx = i; break; }
                }
                if (cfgIdx < 0) continue;
                Object[] args = new Object[pt.length];
                args[cfgIdx] = cfg;
                for (int i = 0; i < pt.length; ++i) {
                    if (i != cfgIdx && pt[i] == String.class) args[i] = "com.android.shell";
                }
                try {
                    Object vd = m.invoke(dmg, args);
                    if (vd != null) return vd;
                } catch (Throwable ignored) {}
            }
        } catch (Throwable ignored) {}
        return null;
    }

    private static boolean bindDisplaySurface(IBinder token, Surface surface, int srcW, int srcH, int dstW, int dstH) {
        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            sc.getMethod("openTransaction").invoke(null);
            try {
                sc.getMethod("setDisplaySurface", IBinder.class, Surface.class).invoke(null, token, surface);
                sc.getMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class)
                        .invoke(null, token, 0, new Rect(0, 0, srcW, srcH), new Rect(0, 0, dstW, dstH));
                sc.getMethod("setDisplayLayerStack", IBinder.class, int.class).invoke(null, token, 0);
            } finally {
                sc.getMethod("closeTransaction").invoke(null);
            }
            return true;
        } catch (Throwable ignored) {
            return false;
        }
    }

    private void runScreenrecordH264Loop(DataOutputStream dos, int encW, int encH, int bitrateBps) throws Exception {
        byte[] buf = new byte[65536];
        long pts = 0L;
        while (streaming) {
            Process proc = null;
            try {
                proc = new ProcessBuilder(
                        "screenrecord", "--output-format=h264",
                        "--bit-rate", String.valueOf(bitrateBps),
                        "--size", encW + "x" + encH, "-"
                ).start();
                InputStream is = proc.getInputStream();
                int n;
                while (streaming && (n = is.read(buf)) > 0) {
                    pts += 16666L;
                    writeSfv3Packet(dos, CODEC_H264, 0, buf, n, pts, encW, encH);
                }
            } catch (Exception ioEx) {
                throw ioEx;
            } finally {
                if (proc != null) {
                    try { proc.destroyForcibly(); } catch (Throwable ignored) {}
                }
            }
        }
    }
}
