package com.syncframe.daemon;

import android.net.LocalServerSocket;
import android.net.LocalSocket;
import android.os.Build;
import android.os.Looper;
import android.os.Process;
import android.util.Base64;
import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class Server {

    public static final String SOCKET_NAME = "syncframe_daemon_v2";
    public static final String DAEMON_VERSION = "1.0.0";

    private static volatile boolean running = true;
    private static final Object INPUT_LOCK = new Object();

    private static String readBatteryTelemetry() {
        int level = -1, tempDeci = -1;
        try {
            java.lang.Process p = new ProcessBuilder("dumpsys", "battery").redirectErrorStream(true).start();
            try (BufferedReader br = new BufferedReader(new InputStreamReader(p.getInputStream()))) {
                String line;
                while ((line = br.readLine()) != null) {
                    String t = line.trim();
                    if (t.startsWith("level:")) level = Integer.parseInt(t.substring(6).trim());
                    else if (t.startsWith("temperature:")) tempDeci = Integer.parseInt(t.substring(12).trim());
                }
            }
            p.waitFor();
        } catch (Throwable ignored) {}
        double tempC = tempDeci >= 0 ? (tempDeci / 10.0) : 0.0;
        return "{\"battery\":" + level + ",\"tempC\":" + tempC + "}";
    }

    private static boolean runSimpleCmd(String... args) {
        try { return new ProcessBuilder(args).start().waitFor() == 0; }
        catch (Throwable t) { return false; }
    }

    private static String escapeJson(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "");
    }

    private static void handleClient(
            LocalSocket client,
            DisplayPowerService powerService,
            PersianInputInjector inputInjector,
            VirtualDisplayManager vdm,
            ScreenStreamer streamer,
            UhidKeyboard uhidKb,
            EncoderProfiles.CodecCaps caps) {
        try (LocalSocket sock = client;
             BufferedReader reader = new BufferedReader(new InputStreamReader(sock.getInputStream(), StandardCharsets.UTF_8), 8192);
             BufferedWriter writer = new BufferedWriter(new OutputStreamWriter(sock.getOutputStream(), StandardCharsets.UTF_8), 8192)) {

            String line;
            while (running && (line = reader.readLine()) != null) {
                String cmd = line.trim();
                if (cmd.isEmpty()) continue;

                String reply;
                if ("HELLO".equals(cmd) || "CAPS".equals(cmd)) {
                    reply = "{\"ok\":true,\"version\":\"" + DAEMON_VERSION +
                            "\",\"uid\":" + Process.myUid() +
                            ",\"sdk\":" + Build.VERSION.SDK_INT +
                            ",\"model\":\"" + escapeJson(Build.MODEL) +
                            "\",\"hevc\":" + caps.hasHevc +
                            ",\"av1\":" + caps.hasAv1 +
                            ",\"mtk\":" + caps.isMediaTek +
                            ",\"encoder\":\"" + escapeJson(caps.hwEncoderName) +
                            "\",\"capture\":\"" + escapeJson(streamer.getActiveCapturePath()) +
                            "\",\"captureErr\":\"" + escapeJson(streamer.getLastCaptureError()) +
                            "\",\"dexDisplayId\":" + vdm.getDisplayId() +
                            ",\"screenW\":" + streamer.getScreenWidth() +
                            ",\"screenH\":" + streamer.getScreenHeight() +
                            ",\"panelOff\":" + powerService.isPanelOff() + "}";
                } else if ("PING".equals(cmd)) {
                    reply = "{\"ok\":true,\"pong\":true}";
                } else if ("TELEMETRY".equals(cmd)) {
                    reply = "{\"ok\":true,\"panelOff\":" + powerService.isPanelOff() +
                            ",\"capture\":\"" + escapeJson(streamer.getActiveCapturePath()) +
                            "\",\"display\":\"" + streamer.getScreenWidth() + "x" + streamer.getScreenHeight() +
                            "\",\"power\":" + readBatteryTelemetry() + "}";
                } else if ("UHID_ON".equals(cmd)) {
                    reply = "{\"ok\":" + uhidKb.open() + "}";
                } else if ("UHID_OFF".equals(cmd)) {
                    uhidKb.close();
                    reply = "{\"ok\":true}";
                } else if (cmd.startsWith("UHID_KEY ")) {
                    String[] parts = cmd.substring(9).trim().split("\\s+");
                    boolean ok = false;
                    if (parts.length >= 2) {
                        int modMask = Integer.parseInt(parts[0]);
                        int hidUsage = Integer.parseInt(parts[1]);
                        if (!uhidKb.isReady()) uhidKb.open();
                        synchronized (INPUT_LOCK) { ok = uhidKb.tapHidKey(modMask, hidUsage); }
                    }
                    reply = "{\"ok\":" + ok + "}";
                } else if ("CLIP_GET_B64".equals(cmd)) {
                    String txt;
                    synchronized (INPUT_LOCK) { txt = inputInjector.getAndroidClipboard(); }
                    String b64 = Base64.encodeToString(txt.getBytes(StandardCharsets.UTF_8), Base64.NO_WRAP);
                    reply = "{\"ok\":true,\"b64\":\"" + b64 + "\"}";
                } else if (cmd.startsWith("CLIP_SET_B64 ")) {
                    byte[] raw = Base64.decode(cmd.substring(13).trim(), Base64.DEFAULT);
                    String txt = new String(raw, StandardCharsets.UTF_8);
                    boolean ok;
                    synchronized (INPUT_LOCK) { ok = inputInjector.setAndroidClipboard(txt); }
                    reply = "{\"ok\":" + ok + "}";
                } else if (cmd.startsWith("INJECT_TEXT_B64 ")) {
                    byte[] raw = Base64.decode(cmd.substring(16).trim(), Base64.DEFAULT);
                    String payload = new String(raw, StandardCharsets.UTF_8);
                    boolean injected;
                    synchronized (INPUT_LOCK) {
                        inputInjector.setTargetDisplayId(vdm.isActive() ? vdm.getDisplayId() : 0);
                        injected = inputInjector.injectUnicodeText(payload);
                    }
                    reply = "{\"ok\":" + injected + ",\"chars\":" + payload.length() + "}";
                } else if (cmd.startsWith("INJECT_KEY_META ")) {
                    String[] parts = cmd.substring(16).trim().split("\\s+");
                    boolean injected = false;
                    if (parts.length >= 2) {
                        int kc = Integer.parseInt(parts[0]);
                        int meta = Integer.parseInt(parts[1]);
                        synchronized (INPUT_LOCK) {
                            inputInjector.setTargetDisplayId(vdm.isActive() ? vdm.getDisplayId() : 0);
                            injected = inputInjector.injectKeyCodeWithMeta(kc, meta);
                        }
                    }
                    reply = "{\"ok\":" + injected + "}";
                } else if (cmd.startsWith("INJECT_TEXT ")) {
                    String payload = cmd.substring(12);
                    boolean injected;
                    synchronized (INPUT_LOCK) {
                        inputInjector.setTargetDisplayId(vdm.isActive() ? vdm.getDisplayId() : 0);
                        injected = inputInjector.injectUnicodeText(payload);
                    }
                    reply = "{\"ok\":" + injected + ",\"chars\":" + payload.length() + "}";
                } else if (cmd.startsWith("INJECT_KEY ")) {
                    int kc = Integer.parseInt(cmd.substring(11).trim());
                    boolean injected;
                    synchronized (INPUT_LOCK) {
                        inputInjector.setTargetDisplayId(vdm.isActive() ? vdm.getDisplayId() : 0);
                        injected = inputInjector.injectKeyCode(kc);
                    }
                    reply = "{\"ok\":" + injected + ",\"keyCode\":" + kc + "}";
                } else if (cmd.startsWith("INJECT_TOUCH ")) {
                    String[] parts = cmd.substring(13).trim().split("\\s+");
                    boolean injected = false;
                    if (parts.length >= 3) {
                        int act = Integer.parseInt(parts[0]);
                        float nx = Float.parseFloat(parts[1]);
                        float ny = Float.parseFloat(parts[2]);
                        int dexSlot = -1;
                        if (parts.length >= 4 && parts[3].startsWith("dex")) {
                            dexSlot = (parts[3].length() > 4 && parts[3].charAt(3) == ':') ? Integer.parseInt(parts[3].substring(4)) : 0;
                        }
                        synchronized (INPUT_LOCK) {
                            if (dexSlot >= 0 && vdm.isActive(dexSlot)) {
                                vdm.setFocusedSlot(dexSlot);
                                inputInjector.setTargetDisplayId(vdm.getDisplayId(dexSlot));
                                injected = inputInjector.injectTouch(act, nx * vdm.getWidth(dexSlot), ny * vdm.getHeight(dexSlot));
                            } else {
                                inputInjector.setTargetDisplayId(0);
                                injected = inputInjector.injectTouch(act, nx * streamer.getRotatedWidth(), ny * streamer.getRotatedHeight());
                            }
                        }
                    }
                    reply = "{\"ok\":" + injected + "}";
                } else if (cmd.startsWith("INJECT_SCROLL ")) {
                    String[] parts = cmd.substring(14).trim().split("\\s+");
                    boolean injected = false;
                    if (parts.length >= 3) {
                        float nx = Float.parseFloat(parts[0]);
                        float ny = Float.parseFloat(parts[1]);
                        float dy = Float.parseFloat(parts[2]);
                        int dexSlot = -1;
                        if (parts.length >= 4 && parts[3].startsWith("dex")) {
                            dexSlot = (parts[3].length() > 4 && parts[3].charAt(3) == ':') ? Integer.parseInt(parts[3].substring(4)) : 0;
                        }
                        synchronized (INPUT_LOCK) {
                            if (dexSlot >= 0 && vdm.isActive(dexSlot)) {
                                vdm.setFocusedSlot(dexSlot);
                                inputInjector.setTargetDisplayId(vdm.getDisplayId(dexSlot));
                                injected = inputInjector.injectScroll(nx * vdm.getWidth(dexSlot), ny * vdm.getHeight(dexSlot), dy);
                            } else {
                                inputInjector.setTargetDisplayId(0);
                                injected = inputInjector.injectScroll(nx * streamer.getRotatedWidth(), ny * streamer.getRotatedHeight(), dy);
                            }
                        }
                    }
                    reply = "{\"ok\":" + injected + "}";
                } else if ("SCREEN_OFF".equals(cmd)) {
                    boolean ok = powerService.setDisplayPowerMode(false);
                    reply = "{\"ok\":" + ok + ",\"panelOff\":" + powerService.isPanelOff() + ",\"method\":\"" + escapeJson(powerService.getActiveMethod()) + "\",\"err\":\"" + escapeJson(powerService.getLastError()) + "\"}";
                } else if ("SCREEN_ON".equals(cmd)) {
                    boolean ok = powerService.setDisplayPowerMode(true);
                    reply = "{\"ok\":" + ok + ",\"panelOff\":" + powerService.isPanelOff() + ",\"method\":\"" + escapeJson(powerService.getActiveMethod()) + "\",\"err\":\"" + escapeJson(powerService.getLastError()) + "\"}";
                } else if ("STAY_AWAKE_ON".equals(cmd)) {
                    powerService.enableStayAwakeOnly();
                    reply = "{\"ok\":true}";
                } else if ("STAY_AWAKE_PULSE".equals(cmd)) {
                    powerService.pulseUserActivity();
                    reply = "{\"ok\":true}";
                } else if (cmd.startsWith("DEX_DISPLAY_RESIZE ")) {
                    String[] parts = cmd.substring(19).trim().split("\\s+");
                    boolean ok = false;
                    int slot = 0;
                    if (parts.length >= 4) {
                        slot = Integer.parseInt(parts[0]);
                        int dw = Integer.parseInt(parts[1]);
                        int dh = Integer.parseInt(parts[2]);
                        int ddpi = Integer.parseInt(parts[3]);
                        streamer.setDexWindowProfile(slot, dw, dh, ddpi);
                        if (vdm.isActive(slot)) vdm.resize(slot, dw, dh, ddpi, caps.isMediaTek);
                        ok = true;
                    } else if (parts.length >= 3) {
                        int dw = Integer.parseInt(parts[0]);
                        int dh = Integer.parseInt(parts[1]);
                        int ddpi = Integer.parseInt(parts[2]);
                        streamer.setDexWindowProfile(0, dw, dh, ddpi);
                        if (vdm.isActive(0)) vdm.resize(0, dw, dh, ddpi, caps.isMediaTek);
                        ok = true;
                    }
                    reply = "{\"ok\":" + ok + ",\"slot\":" + slot + ",\"dexDisplayId\":" + vdm.getDisplayId(slot) + "}";
                } else if (cmd.startsWith("DEX_DISPLAY_CLEAR")) {
                    String rem = cmd.length() > 17 ? cmd.substring(17).trim() : "";
                    if (!rem.isEmpty()) {
                        int slot = Integer.parseInt(rem);
                        streamer.clearDexWindowProfile(slot);
                        vdm.destroySlot(slot);
                    } else {
                        streamer.clearDexWindowProfile();
                        vdm.destroy();
                    }
                    reply = "{\"ok\":true}";
                } else if (cmd.startsWith("LAUNCH_APP ")) {
                    String[] parts = cmd.substring(11).trim().split("\\s+");
                    String pkg = parts[0];
                    int slot = (parts.length >= 2) ? Integer.parseInt(parts[1]) : 0;
                    for (int w = 0; w < 15 && !vdm.isActive(slot); ++w) {
                        try { Thread.sleep(100L); } catch (InterruptedException ignored) { break; }
                    }
                    boolean ok = vdm.isActive(slot) && vdm.launchPackageOnVirtualDisplay(slot, pkg);
                    reply = "{\"ok\":" + ok + ",\"slot\":" + slot + ",\"displayId\":" + vdm.getDisplayId(slot) + ",\"err\":\"" + escapeJson(vdm.getLastError()) + "\"}";
                } else if (cmd.startsWith("STOP_APP ")) {
                    String pkg = cmd.substring(9).trim();
                    VirtualDisplayManager.cleanupPackageFromRecents(pkg);
                    reply = "{\"ok\":true}";
                } else if (cmd.startsWith("QUICK_BRIGHTNESS ")) {
                    int val = Math.max(10, Math.min(255, Integer.parseInt(cmd.substring(17).trim())));
                    runSimpleCmd("settings", "put", "system", "screen_brightness_mode", "0");
                    boolean ok = runSimpleCmd("settings", "put", "system", "screen_brightness", String.valueOf(val));
                    reply = "{\"ok\":" + ok + ",\"brightness\":" + val + "}";
                } else if (cmd.startsWith("QUICK_WIFI ")) {
                    boolean on = "1".equals(cmd.substring(11).trim());
                    boolean ok = runSimpleCmd("svc", "wifi", on ? "enable" : "disable");
                    reply = "{\"ok\":" + ok + ",\"wifi\":" + on + "}";
                } else if (cmd.startsWith("QUICK_DND ")) {
                    boolean on = "1".equals(cmd.substring(10).trim());
                    boolean ok = runSimpleCmd("cmd", "notification", "set_dnd", on ? "priority" : "off");
                    reply = "{\"ok\":" + ok + ",\"dnd\":" + on + "}";
                } else if ("RESTORE_STATE".equals(cmd)) {
                    uhidKb.close();
                    vdm.destroy();
                    powerService.restoreAll();
                    reply = "{\"ok\":true,\"restored\":true}";
                } else if ("SHUTDOWN".equals(cmd)) {
                    running = false;
                    uhidKb.close();
                    vdm.destroy();
                    streamer.stopServer();
                    reply = "{\"ok\":true,\"bye\":true}";
                } else {
                    reply = "{\"ok\":false,\"error\":\"unknown_command\"}";
                }

                writer.write(reply);
                writer.write('\n');
                writer.flush();
            }
        } catch (Throwable ignored) {}
    }

    @SuppressWarnings("deprecation")
    public static void main(String[] args) {
        try { Looper.prepareMainLooper(); } catch (Throwable ignored) {}

        final DisplayPowerService powerService = new DisplayPowerService();
        final PersianInputInjector inputInjector = new PersianInputInjector();
        final VirtualDisplayManager vdm = new VirtualDisplayManager();
        final ScreenStreamer streamer = new ScreenStreamer();
        final AudioStreamer audioStreamer = new AudioStreamer();
        final UhidKeyboard uhidKb = new UhidKeyboard();
        final EncoderProfiles.CodecCaps caps = EncoderProfiles.probeHardwareEncoders();
        final ExecutorService clientPool = Executors.newCachedThreadPool();

        powerService.captureSnapshot();
        streamer.probePhysicalSize();
        streamer.attachDexVirtualDisplayManager(vdm);

        Runtime.getRuntime().addShutdownHook(new Thread(() -> {
            running = false;
            uhidKb.close();
            audioStreamer.stopServer();
            streamer.stopServer();
            clientPool.shutdownNow();
            vdm.destroy();
            powerService.restoreAll();
        }));

        streamer.startServer(1440, 12_000_000, 60, caps);
        audioStreamer.startServer();

        try (LocalServerSocket serverSocket = new LocalServerSocket(SOCKET_NAME)) {
            System.out.println("SYNCFRAME_DAEMON_READY v=" + DAEMON_VERSION +
                    " uid=" + Process.myUid() +
                    " sdk=" + Build.VERSION.SDK_INT);
            System.out.flush();

            while (running) {
                LocalSocket client = serverSocket.accept();
                if (!running) { try { client.close(); } catch (Throwable ignored) {} break; }
                clientPool.execute(() -> handleClient(client, powerService, inputInjector, vdm, streamer, uhidKb, caps));
            }
        } catch (Throwable fatal) {
            System.err.println("SYNCFRAME_DAEMON_FATAL: " + fatal.getMessage());
        } finally {
            running = false;
            uhidKb.close();
            audioStreamer.stopServer();
            streamer.stopServer();
            clientPool.shutdownNow();
            vdm.destroy();
            powerService.restoreAll();
        }
    }
}
