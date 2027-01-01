package com.syncframe.daemon;

import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.net.LocalServerSocket;
import android.net.LocalSocket;
import java.io.OutputStream;
import java.lang.reflect.Method;

public final class AudioStreamer {

    public static final String AUDIO_SOCKET_NAME = "syncframe_audio_v2";
    private static final int SAMPLE_RATE = 48000;

    private volatile boolean running = false;
    private Thread serverThread;

    public synchronized void startServer() {
        if (serverThread != null && serverThread.isAlive()) return;
        running = true;
        serverThread = new Thread(this::runServerLoop, "SyncFrameAudio");
        serverThread.setDaemon(true);
        serverThread.start();
    }

    public synchronized void stopServer() { running = false; }

    private void runServerLoop() {
        try (LocalServerSocket server = new LocalServerSocket(AUDIO_SOCKET_NAME)) {
            while (running) {
                try (LocalSocket client = server.accept()) {
                    streamPcmToClient(client);
                } catch (Throwable ignored) {}
            }
        } catch (Throwable ignored) {}
    }

    private AudioRecord createSystemAudioRecord(int minBuf) {
        int[] sources = new int[]{ 8, MediaRecorder.AudioSource.MIC };
        AudioFormat fmt = new AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                .setSampleRate(SAMPLE_RATE)
                .setChannelMask(AudioFormat.CHANNEL_IN_STEREO)
                .build();

        for (int src : sources) {
            try {
                AudioRecord.Builder bld = new AudioRecord.Builder()
                        .setAudioFormat(fmt)
                        .setBufferSizeInBytes(Math.max(minBuf * 2, 16384));
                try {
                    Method setAttr = AudioRecord.Builder.class.getMethod("setAudioAttributes", AudioAttributes.class);
                    AudioAttributes.Builder ab = new AudioAttributes.Builder();
                    AudioAttributes.Builder.class.getMethod("setInternalCapturePreset", int.class).invoke(ab, src);
                    setAttr.invoke(bld, ab.build());
                } catch (Throwable t) { bld.setAudioSource(src); }
                try { AudioRecord.Builder.class.getMethod("setContext", android.content.Context.class).invoke(bld, FakeContext.get()); } catch (Throwable ignored) {}

                AudioRecord ar = bld.build();
                if (ar.getState() == AudioRecord.STATE_INITIALIZED) return ar;
                ar.release();
            } catch (Throwable ignored) {}
        }
        return null;
    }

    private void streamPcmToClient(LocalSocket client) {
        int minBuf = AudioRecord.getMinBufferSize(SAMPLE_RATE, AudioFormat.CHANNEL_IN_STEREO, AudioFormat.ENCODING_PCM_16BIT);
        if (minBuf <= 0) minBuf = 8192;
        AudioRecord recorder = createSystemAudioRecord(minBuf);
        if (recorder == null) return;

        byte[] buf = new byte[3840];
        try {
            OutputStream os = client.getOutputStream();
            byte[] hdr = new byte[]{
                'S','F','A','2',
                (byte)((SAMPLE_RATE >> 24) & 0xFF), (byte)((SAMPLE_RATE >> 16) & 0xFF),
                (byte)((SAMPLE_RATE >> 8) & 0xFF),  (byte)(SAMPLE_RATE & 0xFF),
                0, 2, 0, 16, 0, 0, 0, 0
            };
            os.write(hdr); os.flush();

            recorder.startRecording();
            while (running) {
                int n = recorder.read(buf, 0, buf.length);
                if (n > 0) { os.write(buf, 0, n); os.flush(); }
                else if (n < 0) break;
            }
        } catch (Throwable ignored) {
        } finally {
            try { recorder.stop(); } catch (Throwable ignored) {}
            try { recorder.release(); } catch (Throwable ignored) {}
        }
    }
}
