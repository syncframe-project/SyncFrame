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
    private volatile String lastCaptureError = "";

    public int getScreenWidth()  { return screenWidth; }
    public int getScreenHeight() { return screenHeight; }
    public boolean isStreaming() { return streaming; }
    public String getActiveCapturePath() { return activeCapturePath; }
    public String getActiveCodecLabel()  { return activeCodecLabel; }
    public String getLastCaptureError()  { return lastCaptureError; }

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
                        if (w >= 320 && h >= 320) { screenWidth = w; screenHeight = h; }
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

    public synchronized void stopServer() { streaming = false; }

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
        int srcW = screenWidth, srcH = screenHeight;
        double scale = Math.min(1.0, (double) maxDim / Math.max(srcW, srcH));
        int encW = EncoderProfiles.alignDimension((int) Math.round(srcW * scale), caps.isMediaTek);
        int encH = EncoderProfiles.alignDimension((int) Math.round(srcH * scale), caps.isMediaTek);

        DataOutputStream dos = new DataOutputStream(client.getOutputStream());

        String mime = "video/avc";
        int codecId = CODEC_H264;
        if (caps.hasAv1) { mime = "video/av01"; codecId = CODEC_AV1; activeCodecLabel = "AV1"; }
        else if (caps.hasHevc) { mime = "video/hevc"; codecId = CODEC_HEVC; activeCodecLabel = "H.265/HEVC"; }
        else { activeCodecLabel = "H.264"; }

        boolean worked = tryMediaCodecSurfaceStream(dos, mime, codecId, srcW, srcH, encW, encH, bitrateBps, fps);
        if (!worked && codecId != CODEC_H264 && streaming) {
            activeCodecLabel = "H.264";
            worked = tryMediaCodecSurfaceStream(dos, "video/avc", CODEC_H264, srcW, srcH, encW, encH, bitrateBps, fps);
        }
        if (!worked && streaming) {
            activeCodecLabel = "H.264 (Rescue)";
            activeCapturePath = "screenrecord-h264";
            runScreenrecordH264Loop(dos, encW, encH, Math.min(bitrateBps, 6_000_000));
        }
    }

    private static IBinder tryCreateDisplayOnClass(Class<?> cls, String name, StringBuilder errs) {
        for (Method m : cls.getDeclaredMethods()) {
            if (!"createDisplay".equals(m.getName())) continue;
            Class<?>[] pt = m.getParameterTypes();
            try {
                m.setAccessible(true);
                if (pt.length == 2 && pt[0] == String.class && pt[1] == boolean.class) {
                    IBinder tok = (IBinder) m.invoke(null, name, false);
                    if (tok != null) return tok;
                } else if (pt.length == 3 && pt[0] == String.class && pt[1] == boolean.class && pt[2] == float.class) {
                    IBinder tok = (IBinder) m.invoke(null, name, false, 0.0f);
                    if (tok != null) return tok;
                }
            } catch (Throwable t) {
                errs.append(cls.getSimpleName()).append(".createDisplay:").append(DisplayPowerService.describeThrowable(t)).append(";");
            }
        }
        return null;
    }

    private static boolean bindDisplaySurface(IBinder token, Surface surface, int srcW, int srcH, int dstW, int dstH, StringBuilder errs) {
        try {
            Class<?> txCls = Class.forName("android.view.SurfaceControl$Transaction");
            Object tx = txCls.getDeclaredConstructor().newInstance();
            txCls.getMethod("setDisplaySurface", IBinder.class, Surface.class).invoke(tx, token, surface);
            txCls.getMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class)
                 .invoke(tx, token, 0, new Rect(0, 0, srcW, srcH), new Rect(0, 0, dstW, dstH));
            txCls.getMethod("setDisplayLayerStack", IBinder.class, int.class).invoke(tx, token, 0);
            txCls.getMethod("apply").invoke(tx);
            try { txCls.getMethod("close").invoke(tx); } catch (Throwable ignored) {}
            return true;
        } catch (Throwable t) {
            errs.append("Tx:").append(DisplayPowerService.describeThrowable(t)).append(";");
        }

        try {
            Class<?> sc = Class.forName("android.view.SurfaceControl");
            Method openTx = sc.getDeclaredMethod("openTransaction"); openTx.setAccessible(true);
            Method closeTx = sc.getDeclaredMethod("closeTransaction"); closeTx.setAccessible(true);
            Method setSurf = sc.getDeclaredMethod("setDisplaySurface", IBinder.class, Surface.class); setSurf.setAccessible(true);
            Method setProj = sc.getDeclaredMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class); setProj.setAccessible(true);
            Method setStack = sc.getDeclaredMethod("setDisplayLayerStack", IBinder.class, int.class); setStack.setAccessible(true);
            openTx.invoke(null);
            try {
                setSurf.invoke(null, token, surface);
                setProj.invoke(null, token, 0, new Rect(0, 0, srcW, srcH), new Rect(0, 0, dstW, dstH));
                setStack.invoke(null, token, 0);
            } finally {
                closeTx.invoke(null);
            }
            return true;
        } catch (Throwable t) {
            errs.append("OldTx:").append(DisplayPowerService.describeThrowable(t)).append(";");
        }
        return false;
    }

    private boolean tryMediaCodecSurfaceStream(DataOutputStream dos, String mime, int codecId,
                                               int srcW, int srcH, int encW, int encH, int bitrateBps, int fps) {
        MediaCodec codec = null;
        Surface inputSurface = null;
        Object virtualDisplay = null;
        IBinder displayToken = null;
        boolean usedDisplayControl = false;
        StringBuilder errs = new StringBuilder();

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

            Class<?> dc = DisplayPowerService.loadDisplayControlClass();
            if (dc != null) {
                IBinder tok = tryCreateDisplayOnClass(dc, "SyncFrameMirror", errs);
                if (tok != null && bindDisplaySurface(tok, inputSurface, srcW, srcH, encW, encH, errs)) {
                    displayToken = tok;
                    usedDisplayControl = true;
                    activeCapturePath = "DisplayControl+" + activeCodecLabel;
                }
            }

            if (displayToken == null) {
                virtualDisplay = createMirrorViaDisplayManager(encW, encH, inputSurface, errs);
                if (virtualDisplay != null) activeCapturePath = "DisplayManager+" + activeCodecLabel;
            }

            if (displayToken == null && virtualDisplay == null) {
                Class<?> sc = Class.forName("android.view.SurfaceControl");
                IBinder tok = tryCreateDisplayOnClass(sc, "SyncFrameMirror", errs);
                if (tok != null && bindDisplaySurface(tok, inputSurface, srcW, srcH, encW, encH, errs)) {
                    displayToken = tok;
                    activeCapturePath = "SurfaceControl+" + activeCodecLabel;
                }
            }

            if (displayToken == null && virtualDisplay == null) {
                lastCaptureError = errs.toString();
                return false;
            }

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
                    lastCaptureError = "timeout_no_frames(" + activeCapturePath + ";" + errs + ")";
                    return false;
                }
            }
            return producedVideoFrame;
        } catch (Throwable t) {
            lastCaptureError = DisplayPowerService.describeThrowable(t) + ";" + errs;
            return false;
        } finally {
            if (virtualDisplay != null) {
                try { virtualDisplay.getClass().getMethod("release").invoke(virtualDisplay); } catch (Throwable ignored) {}
            }
            if (displayToken != null) {
                try {
                    Class<?> tgt = usedDisplayControl ? DisplayPowerService.loadDisplayControlClass() : Class.forName("android.view.SurfaceControl");
                    if (tgt != null) {
                        Method dd = tgt.getDeclaredMethod("destroyDisplay", IBinder.class);
                        dd.setAccessible(true);
                        dd.invoke(null, displayToken);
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

    private static Object createMirrorViaDisplayManager(int w, int h, Surface surface, StringBuilder errs) {
        try {
            Class<?> dmCls = Class.forName("android.hardware.display.DisplayManager");
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameMirror", w, h, 240);
            try { bldCls.getMethod("setSurface", Surface.class).invoke(bld, surface); } catch (Throwable ignored) {}
            try { bldCls.getMethod("setFlags", int.class).invoke(bld, 17); } catch (Throwable ignored) {}
            Object cfg = bldCls.getMethod("build").invoke(bld);

            for (Method m : dmCls.getDeclaredMethods()) {
                if (!"createVirtualDisplay".equals(m.getName())) continue;
                Class<?>[] pt = m.getParameterTypes();
                if (pt.length == 5 && pt[0] == String.class && pt[4] == Surface.class) {
                    try {
                        m.setAccessible(true);
                        Object vd = m.invoke(null, "SyncFrameMirror", w, h, 0, surface);
                        if (vd != null) return vd;
                    } catch (Throwable t) { errs.append("DM5:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
                }
            }

            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            for (Method m : dmgCls.getDeclaredMethods()) {
                if (!"createVirtualDisplay".equals(m.getName())) continue;
                Class<?>[] pt = m.getParameterTypes();
                int cfgIdx = -1;
                for (int i = 0; i < pt.length; ++i) if (pt[i].isAssignableFrom(cfgCls)) { cfgIdx = i; break; }
                if (cfgIdx < 0) continue;
                Object[] args = new Object[pt.length];
                args[cfgIdx] = cfg;
                for (int i = 0; i < pt.length; ++i) {
                    if (i != cfgIdx && pt[i] == String.class) args[i] = "com.android.shell";
                }
                try {
                    m.setAccessible(true);
                    Object vd = m.invoke(dmg, args);
                    if (vd != null) return vd;
                } catch (Throwable t) { errs.append("DMG:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
            }
        } catch (Throwable t) {
            errs.append("DMGInit:").append(DisplayPowerService.describeThrowable(t)).append(";");
        }
        return null;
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
                if (proc != null) { try { proc.destroyForcibly(); } catch (Throwable ignored) {} }
            }
        }
    }
}
