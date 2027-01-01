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
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.ByteBuffer;

public final class ScreenStreamer {

    public static final String VIDEO_SOCKET_NAME = "syncframe_video_v2";
    public static final String DEX_VIDEO_SOCKET_NAME = "syncframe_dex_v2";
    public static final int CODEC_H264 = 1;
    public static final int CODEC_HEVC = 2;
    public static final int CODEC_AV1  = 3;

    private volatile boolean streaming = false;
    private Thread acceptThread;
    private final Thread[] dexAcceptThreads = new Thread[VirtualDisplayManager.MAX_SLOTS];
    private VirtualDisplayManager dexVdm;
    private int screenWidth = 1080;
    private int screenHeight = 2400;
    private volatile int currentRotation = 0;
    private final int[] dexReqW = new int[]{ 1280, 1280, 1280 };
    private final int[] dexReqH = new int[]{ 768, 768, 768 };
    private final int[] dexReqDpi = new int[]{ 150, 150, 150 };
    private final int[] dexProfileRev = new int[]{ 0, 0, 0 };
    private volatile String activeCapturePath = "idle";
    private volatile String activeCodecLabel = "HEVC";
    private volatile String lastCaptureError = "";

    public int getScreenWidth()  { return screenWidth; }
    public int getScreenHeight() { return screenHeight; }
    public int getCurrentRotation() { return currentRotation; }
    public int getRotatedWidth()  { return (currentRotation % 2 == 1) ? screenHeight : screenWidth; }
    public int getRotatedHeight() { return (currentRotation % 2 == 1) ? screenWidth : screenHeight; }
    public synchronized void setDexWindowProfile(int w, int h, int dpi) { setDexWindowProfile(0, w, h, dpi); }
    public synchronized void setDexWindowProfile(int slot, int w, int h, int dpi) {
        int s = Math.max(0, Math.min(VirtualDisplayManager.MAX_SLOTS - 1, slot));
        dexReqW[s] = Math.max(960, Math.min(1920, (w / 16) * 16));
        dexReqH[s] = Math.max(600, Math.min(1200, (h / 16) * 16));
        dexReqDpi[s] = Math.max(130, Math.min(180, dpi));
    }
    public synchronized void clearDexWindowProfile() {
        for (int s = 0; s < VirtualDisplayManager.MAX_SLOTS; ++s) ++dexProfileRev[s];
    }
    public synchronized void clearDexWindowProfile(int slot) {
        int s = Math.max(0, Math.min(VirtualDisplayManager.MAX_SLOTS - 1, slot));
        ++dexProfileRev[s];
    }
    public boolean isStreaming() { return streaming; }
    public String getActiveCapturePath() { return activeCapturePath; }
    public String getActiveCodecLabel()  { return activeCodecLabel; }
    public String getLastCaptureError()  { return lastCaptureError; }

    public int probeDisplayRotation() {
        try {
            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            Object info = dmgCls.getMethod("getDisplayInfo", int.class).invoke(dmg, 0);
            if (info != null) {
                Field rotField = info.getClass().getField("rotation");
                int r = rotField.getInt(info);
                if (r >= 0 && r <= 3) {
                    currentRotation = r;
                    return r;
                }
            }
        } catch (Throwable ignored) {}
        return currentRotation;
    }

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
        probeDisplayRotation();
    }

    public void attachDexVirtualDisplayManager(VirtualDisplayManager vdm) { this.dexVdm = vdm; }
    public synchronized void startServer(final int maxDim, final int bitrateBps, final int fps, final EncoderProfiles.CodecCaps caps) {
        for (int slotIdx = 0; slotIdx < VirtualDisplayManager.MAX_SLOTS; ++slotIdx) {
            final int s = slotIdx;
            if (dexAcceptThreads[s] == null || !dexAcceptThreads[s].isAlive()) {
                streaming = true;
                String sockName = (s == 0) ? DEX_VIDEO_SOCKET_NAME : (DEX_VIDEO_SOCKET_NAME + "_" + s);
                dexAcceptThreads[s] = new Thread(() -> runDexVideoLoop(s, sockName, bitrateBps, fps, caps), "SyncFrameDexVideo" + s);
                dexAcceptThreads[s].setDaemon(true);
                dexAcceptThreads[s].start();
            }
        }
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

    private static void writeSfv3Packet(DataOutputStream dos, int codecId, int flags, int rotation, byte[] buf, int len, long ptsUs, int w, int h) throws Exception {
        dos.writeByte('S'); dos.writeByte('F'); dos.writeByte('V'); dos.writeByte('3');
        dos.writeByte(codecId);
        dos.writeByte(flags);
        dos.writeByte(rotation & 0x03);
        dos.writeByte(0);
        dos.writeInt(len);
        dos.writeLong(ptsUs);
        dos.writeShort(w);
        dos.writeShort(h);
        dos.write(buf, 0, len);
        dos.flush();
    }

    private void streamToClient(LocalSocket client, int maxDim, int bitrateBps, int fps, EncoderProfiles.CodecCaps caps) throws Exception {
        probePhysicalSize();
        DataOutputStream dos = new DataOutputStream(client.getOutputStream());

        while (streaming) {
            int rot = probeDisplayRotation();
            int startDexRev = 0;
            int srcW = (rot % 2 == 1) ? screenHeight : screenWidth;
            int srcH = (rot % 2 == 1) ? screenWidth : screenHeight;
            double scale = Math.min(1.0, (double) maxDim / Math.max(srcW, srcH));
            int encW = EncoderProfiles.alignDimension((int) Math.round(srcW * scale), caps.isMediaTek);
            int encH = EncoderProfiles.alignDimension((int) Math.round(srcH * scale), caps.isMediaTek);

            String mime = "video/avc";
            int codecId = CODEC_H264;
            if (caps.hasHevc) { mime = "video/hevc"; codecId = CODEC_HEVC; activeCodecLabel = "H.265/HEVC"; }
            else { activeCodecLabel = "H.264"; }

            int res = tryMediaCodecSurfaceStream(dos, mime, codecId, rot, startDexRev, srcW, srcH, encW, encH, bitrateBps, fps);
            if (res == 0 && streaming) {
                try { Thread.sleep(220L); } catch (InterruptedException ignored) {}
                res = tryMediaCodecSurfaceStream(dos, mime, codecId, rot, startDexRev, srcW, srcH, encW, encH, bitrateBps, fps);
            }
            if (res == 1) continue;
            if (res == 2) return;

            if (codecId != CODEC_H264 && streaming) {
                activeCodecLabel = "H.264";
                res = tryMediaCodecSurfaceStream(dos, "video/avc", CODEC_H264, rot, startDexRev, srcW, srcH, encW, encH, bitrateBps, fps);
                if (res == 1) continue;
                if (res == 2) return;
            }
            if (streaming) {
                activeCodecLabel = "H.264 (Rescue)";
                activeCapturePath = "screenrecord-h264";
                boolean rotated = runScreenrecordH264UntilRotate(dos, rot, startDexRev, encW, encH, Math.min(bitrateBps, 6_000_000));
                if (!rotated) return;
            }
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

    private static boolean bindDisplaySurface(IBinder token, Surface surface, int rot, int srcW, int srcH, int dstW, int dstH, StringBuilder errs) {
        try {
            Class<?> txCls = Class.forName("android.view.SurfaceControl$Transaction");
            Object tx = txCls.getDeclaredConstructor().newInstance();
            txCls.getMethod("setDisplaySurface", IBinder.class, Surface.class).invoke(tx, token, surface);
            txCls.getMethod("setDisplayProjection", IBinder.class, int.class, Rect.class, Rect.class)
                 .invoke(tx, token, rot, new Rect(0, 0, srcW, srcH), new Rect(0, 0, dstW, dstH));
            txCls.getMethod("setDisplayLayerStack", IBinder.class, int.class).invoke(tx, token, 0);
            txCls.getMethod("apply").invoke(tx);
            try { txCls.getMethod("close").invoke(tx); } catch (Throwable ignored) {}
            return true;
        } catch (Throwable t) {
            errs.append("Tx:").append(DisplayPowerService.describeThrowable(t)).append(";");
        }
        return false;
    }

    private int tryMediaCodecSurfaceStream(DataOutputStream dos, String mime, int codecId, int startRot, int startDexRev,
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
                if (tok != null && bindDisplaySurface(tok, inputSurface, startRot, srcW, srcH, encW, encH, errs)) {
                    displayToken = tok; usedDisplayControl = true;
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
                if (tok != null && bindDisplaySurface(tok, inputSurface, startRot, srcW, srcH, encW, encH, errs)) {
                    displayToken = tok;
                    activeCapturePath = "SurfaceControl+" + activeCodecLabel;
                }
            }
            if (displayToken == null && virtualDisplay == null) {
                lastCaptureError = errs.toString();
                return 0;
            }

            MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
            byte[] copyBuf = new byte[512 * 1024];
            long startMs = System.currentTimeMillis();
            long lastRotCheckMs = startMs;
            boolean producedVideoFrame = false;

            while (streaming) {
                long nowMs = System.currentTimeMillis();
                if (nowMs - lastRotCheckMs >= 250L) {
                    lastRotCheckMs = nowMs;
                    int curRot = probeDisplayRotation();
                    if ((curRot % 2) != (startRot % 2)) return 1;
                }

                int outIdx = codec.dequeueOutputBuffer(info, 25_000L);
                if (outIdx >= 0) {
                    try {
                        if (info.size > 0) {
                            ByteBuffer bb = codec.getOutputBuffer(outIdx);
                            if (bb != null) {
                                bb.position(info.offset); bb.limit(info.offset + info.size);
                                if (copyBuf.length < info.size) copyBuf = new byte[info.size];
                                bb.get(copyBuf, 0, info.size);
                                int pktFlags = 0;
                                if ((info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) pktFlags |= 1;
                                if ((info.flags & MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0) pktFlags |= 2;
                                try {
                                    writeSfv3Packet(dos, codecId, pktFlags, currentRotation, copyBuf, info.size, info.presentationTimeUs, encW, encH);
                                } catch (Exception io) { return 2; }
                                if ((pktFlags & 1) == 0) producedVideoFrame = true;
                            }
                        }
                    } finally { codec.releaseOutputBuffer(outIdx, false); }
                } else if (!producedVideoFrame && (nowMs - startMs) > 1500L) {
                    lastCaptureError = "timeout_no_frames(" + activeCapturePath + ";" + errs + ")";
                    return 0;
                }
            }
            return 2;
        } catch (Throwable t) {
            lastCaptureError = DisplayPowerService.describeThrowable(t) + ";" + errs;
            return 0;
        } finally {
            if (virtualDisplay != null) { try { virtualDisplay.getClass().getMethod("release").invoke(virtualDisplay); } catch (Throwable ignored) {} }
            if (displayToken != null) {
                try {
                    Class<?> tgt = usedDisplayControl ? DisplayPowerService.loadDisplayControlClass() : Class.forName("android.view.SurfaceControl");
                    if (tgt != null) { Method dd = tgt.getDeclaredMethod("destroyDisplay", IBinder.class); dd.setAccessible(true); dd.invoke(null, displayToken); }
                } catch (Throwable ignored) {}
            }
            if (codec != null) { try { codec.stop(); } catch (Throwable ignored) {} try { codec.release(); } catch (Throwable ignored) {} }
            if (inputSurface != null) { try { inputSurface.release(); } catch (Throwable ignored) {} }
        }
    }

    private static Object createMirrorViaDisplayManager(int w, int h, Surface surface, StringBuilder errs) {
        try {
            Class<?> cfgCls = Class.forName("android.hardware.display.VirtualDisplayConfig");
            Class<?> bldCls = Class.forName("android.hardware.display.VirtualDisplayConfig$Builder");
            Constructor<?> bCtor = bldCls.getConstructor(String.class, int.class, int.class, int.class);
            Object bld = bCtor.newInstance("SyncFrameMirror", w, h, 240);
            try { bldCls.getMethod("setSurface", Surface.class).invoke(bld, surface); } catch (Throwable ignored) {}
            try { bldCls.getMethod("setFlags", int.class).invoke(bld, 17); } catch (Throwable ignored) {}
            Object cfg = bldCls.getMethod("build").invoke(bld);

            Class<?> dmgCls = Class.forName("android.hardware.display.DisplayManagerGlobal");
            Object dmg = dmgCls.getMethod("getInstance").invoke(null);
            android.content.Context fakeCtx = FakeContext.get();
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
                    else if (android.content.Context.class.isAssignableFrom(pt[i])) args[i] = fakeCtx;
                }
                try {
                    m.setAccessible(true);
                    Object vd = m.invoke(dmg, args);
                    if (vd != null) return vd;
                } catch (Throwable t) { errs.append("DMG:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
            }
        } catch (Throwable t) { errs.append("DMGInit:").append(DisplayPowerService.describeThrowable(t)).append(";"); }
        return null;
    }

    private void runDexVideoLoop(int slot, String socketName, int bitrateBps, int fps, EncoderProfiles.CodecCaps caps) {
        try (LocalServerSocket server = new LocalServerSocket(socketName)) {
            while (streaming) {
                try (LocalSocket client = server.accept()) {
                    streamIsolatedDexToClient(slot, client, bitrateBps, fps, caps);
                } catch (Throwable ignored) {}
            }
        } catch (Throwable ignored) {}
    }

    private void streamIsolatedDexToClient(int slot, LocalSocket client, int bitrateBps, int fps, EncoderProfiles.CodecCaps caps) {
        if (dexVdm == null) return;
        try {
            client.setSoTimeout(500);
            DataOutputStream dos = new DataOutputStream(client.getOutputStream());
            String mime = caps.hasHevc ? "video/hevc" : "video/avc";
            int codecId = caps.hasHevc ? CODEC_HEVC : CODEC_H264;
            boolean triedH264Fallback = false;
            while (streaming) {
                int startRev = dexProfileRev[slot];
                int w = EncoderProfiles.alignDimension(dexReqW[slot] >= 960 ? dexReqW[slot] : 1280, caps.isMediaTek);
                int h = EncoderProfiles.alignDimension(dexReqH[slot] >= 600 ? dexReqH[slot] : 768, caps.isMediaTek);
                int dpi = (dexReqDpi[slot] >= 130 && dexReqDpi[slot] <= 180) ? dexReqDpi[slot] : 150;
                MediaCodec codec = null; Surface surf = null;
                try {
                    codec = MediaCodec.createEncoderByType(mime);
                    MediaFormat fmt = MediaFormat.createVideoFormat(mime, w, h);
                    fmt.setInteger(MediaFormat.KEY_BIT_RATE, Math.max(bitrateBps, 12_000_000));
                    fmt.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
                    fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
                    fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
                    fmt.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 80_000L);
                    codec.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
                    surf = codec.createInputSurface();
                    codec.start();
                    if (!dexVdm.createForSurface(slot, w, h, dpi, surf, caps.isMediaTek)) return;
                    MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
                    byte[] copyBuf = new byte[512 * 1024];
                    while (streaming && dexProfileRev[slot] == startRev) {
                        int outIdx = codec.dequeueOutputBuffer(info, 25_000L);
                        if (outIdx >= 0) {
                            try {
                                if (info.size > 0) {
                                    ByteBuffer bb = codec.getOutputBuffer(outIdx);
                                    if (bb != null) {
                                        bb.position(info.offset); bb.limit(info.offset + info.size);
                                        if (copyBuf.length < info.size) copyBuf = new byte[info.size];
                                        bb.get(copyBuf, 0, info.size);
                                        int pf = ((info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0 ? 1 : 0) | ((info.flags & MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0 ? 2 : 0);
                                        writeSfv3Packet(dos, codecId, pf, 0, copyBuf, info.size, info.presentationTimeUs, w, h);
                                    }
                                }
                            } finally { codec.releaseOutputBuffer(outIdx, false); }
                        }
                    }
                } catch (java.io.IOException io) {
                    // Client closed socket cleanly — exit immediately so slot is ready for next DeX app!
                    return;
                } catch (Exception ex) {
                    if (!triedH264Fallback && codecId == CODEC_HEVC && streaming && dexProfileRev[slot] == startRev) {
                        triedH264Fallback = true;
                        mime = "video/avc"; codecId = CODEC_H264;
                        continue;
                    }
                    if (dexProfileRev[slot] == startRev) return;
                } finally {
                    dexVdm.destroySlot(slot);
                    if (codec != null) { try { codec.stop(); } catch (Throwable ignored) {} try { codec.release(); } catch (Throwable ignored) {} }
                    if (surf != null) { try { surf.release(); } catch (Throwable ignored) {} }
                }
            }
        } catch (Throwable ignored) {}
    }

    private boolean runScreenrecordH264UntilRotate(DataOutputStream dos, int startRot, int startDexRev, int encW, int encH, int bitrateBps) {
        byte[] buf = new byte[65536];
        long pts = 0L;
        final Process[] holder = new Process[1];
        final boolean[] rotatedFlag = new boolean[]{false};

        Thread rotWatcher = new Thread(() -> {
            while (streaming && !rotatedFlag[0]) {
                try { Thread.sleep(250L); } catch (InterruptedException e) { break; }
                int curRot = probeDisplayRotation();
                if ((curRot % 2) != (startRot % 2)) {
                    rotatedFlag[0] = true;
                    Process p = holder[0];
                    if (p != null) { try { p.destroyForcibly(); } catch (Throwable ignored) {} }
                    break;
                }
            }
        }, "SyncFrameRotWatch");
        rotWatcher.setDaemon(true);
        rotWatcher.start();

        try {
            while (streaming && !rotatedFlag[0]) {
                Process proc = null;
                try {
                    proc = new ProcessBuilder(
                            "screenrecord", "--output-format=h264",
                            "--bit-rate", String.valueOf(bitrateBps),
                            "--size", encW + "x" + encH, "-"
                    ).start();
                    holder[0] = proc;
                    InputStream is = proc.getInputStream();
                    int n;
                    while (streaming && !rotatedFlag[0] && (n = is.read(buf)) > 0) {
                        pts += 16666L;
                        writeSfv3Packet(dos, CODEC_H264, 0, currentRotation, buf, n, pts, encW, encH);
                    }
                } catch (Exception ioEx) {
                    if (rotatedFlag[0]) return true;
                    return false;
                } finally {
                    holder[0] = null;
                    if (proc != null) { try { proc.destroyForcibly(); } catch (Throwable ignored) {} }
                }
            }
            return rotatedFlag[0];
        } finally {
            rotWatcher.interrupt();
        }
    }
}
