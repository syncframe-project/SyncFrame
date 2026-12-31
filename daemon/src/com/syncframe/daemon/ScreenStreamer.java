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
import java.lang.reflect.Method;
import java.nio.ByteBuffer;

public final class ScreenStreamer {

    public static final String VIDEO_SOCKET_NAME = "syncframe_video_v2";

    private volatile boolean streaming = false;
    private Thread acceptThread;
    private int screenWidth = 1080;
    private int screenHeight = 2400;
    private volatile String activeCapturePath = "idle";

    public int getScreenWidth()  { return screenWidth; }
    public int getScreenHeight() { return screenHeight; }
    public boolean isStreaming() { return streaming; }
    public String getActiveCapturePath() { return activeCapturePath; }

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
                } catch (Throwable ignored) {}
            }
        } catch (Throwable fatal) {
            System.err.println("SYNCFRAME_VIDEO_FATAL: " + fatal.getMessage());
        }
    }

    private static void writeSfv2Packet(DataOutputStream dos, byte[] buf, int len, long ptsUs, int w, int h) throws Exception {
        dos.writeByte('S'); dos.writeByte('F'); dos.writeByte('V'); dos.writeByte('2');
        dos.writeInt(len);
        dos.writeLong(ptsUs);
        dos.writeShort(w);
        dos.writeShort(h);
        dos.write(buf, 0, len);
        dos.flush();
    }

    private void streamToClient(LocalSocket client, int maxDim, int bitrateBps, int fps, boolean mtkSafe) throws Exception {
        probePhysicalSize();
        int srcW = screenWidth;
        int srcH = screenHeight;
        double scale = Math.min(1.0, (double) maxDim / Math.max(srcW, srcH));
        int encW = EncoderProfiles.alignDimension((int) Math.round(srcW * scale), mtkSafe);
        int encH = EncoderProfiles.alignDimension((int) Math.round(srcH * scale), mtkSafe);

        DataOutputStream dos = new DataOutputStream(client.getOutputStream());

        // Attempt 1: Native Hardware MediaCodec + DisplayControl (services.jar) / SurfaceControl
        boolean surfaceWorked = tryMediaCodecSurfaceStream(dos, srcW, srcH, encW, encH, bitrateBps, fps);
        if (!surfaceWorked && streaming) {
            // Attempt 2 (Bulletproof Android 14-17 Rescue!): Native platform /system/bin/screenrecord H.264 stream!
            activeCapturePath = "screenrecord-h264";
            runScreenrecordH264Loop(dos, encW, encH, Math.min(bitrateBps, 6_000_000));
        }
    }

    private boolean tryMediaCodecSurfaceStream(DataOutputStream dos, int srcW, int srcH, int encW, int encH, int bitrateBps, int fps) {
        MediaCodec codec = null;
        Surface inputSurface = null;
        IBinder displayToken = null;
        boolean usedDisplayControl = false;

        try {
            codec = MediaCodec.createEncoderByType("video/avc");
            MediaFormat fmt = MediaFormat.createVideoFormat("video/avc", encW, encH);
            fmt.setInteger(MediaFormat.KEY_BIT_RATE, bitrateBps);
            fmt.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
            fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
            fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
            fmt.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 80_000L);
            codec.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            inputSurface = codec.createInputSurface();
            codec.start();

            // Try Android 14-17 DisplayControl.createDisplay(String, boolean) from services.jar first
            Class<?> dc = DisplayPowerService.loadDisplayControlClass();
            if (dc != null) {
                try {
                    displayToken = (IBinder) dc.getMethod("createDisplay", String.class, boolean.class).invoke(null, "SyncFrameMirror", false);
                    if (displayToken != null) usedDisplayControl = true;
                } catch (Throwable ignored) {}
            }
            // Fallback to legacy SurfaceControl.createDisplay
            if (displayToken == null) {
                try {
                    Class<?> sc = Class.forName("android.view.SurfaceControl");
                    displayToken = (IBinder) sc.getMethod("createDisplay", String.class, boolean.class).invoke(null, "SyncFrameMirror", false);
                } catch (Throwable ignored) {}
            }
            if (displayToken == null) return false;

            // Bind display surface & projection via SurfaceControl.openTransaction (or Transaction)
            if (!bindDisplaySurface(displayToken, inputSurface, srcW, srcH, encW, encH)) {
                return false;
            }

            activeCapturePath = usedDisplayControl ? "DisplayControl+MediaCodec" : "SurfaceControl+MediaCodec";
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
                                writeSfv2Packet(dos, copyBuf, info.size, info.presentationTimeUs, encW, encH);
                                if ((info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                                    producedVideoFrame = true;
                                }
                            }
                        }
                    } finally {
                        codec.releaseOutputBuffer(outIdx, false);
                    }
                } else if (!producedVideoFrame && (System.currentTimeMillis() - startMs) > 1400L) {
                    // Surface didn't receive frames on this Android 17 ROM -> switch cleanly to screenrecord H.264!
                    return false;
                }
            }
            return producedVideoFrame;
        } catch (Throwable t) {
            return false;
        } finally {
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
                        "screenrecord",
                        "--output-format=h264",
                        "--bit-rate", String.valueOf(bitrateBps),
                        "--size", encW + "x" + encH,
                        "-"
                ).start();
                InputStream is = proc.getInputStream();
                int n;
                while (streaming && (n = is.read(buf)) > 0) {
                    pts += 16666L;
                    writeSfv2Packet(dos, buf, n, pts, encW, encH);
                }
            } catch (Exception ioEx) {
                // Client disconnected or broken pipe -> exit stream cleanly
                throw ioEx;
            } finally {
                if (proc != null) {
                    try { proc.destroyForcibly(); } catch (Throwable ignored) {}
                }
            }
        }
    }
}
