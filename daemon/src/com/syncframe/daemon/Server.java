package com.syncframe.daemon;

import android.net.LocalServerSocket;
import android.net.LocalSocket;
import android.os.Build;
import android.os.Process;
import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.nio.charset.StandardCharsets;

/**
 * SyncFrame 2.0 Custom Android Daemon (Phase 2)
 * Runs under UID 2000 (via Native Windows ADB or Shizuku) with zero scrcpy-server dependency.
 * Listens on abstract Unix socket: localabstract:syncframe_daemon_v2
 */
public final class Server {

    public static final String SOCKET_NAME = "syncframe_daemon_v2";
    public static final String DAEMON_VERSION = "2.0.0-phase2";

    private static volatile boolean running = true;

    private static String readBatteryTelemetry() {
        int level = -1;
        int tempDeci = -1;
        try {
            java.lang.Process p = new ProcessBuilder("dumpsys", "battery").redirectErrorStream(true).start();
            try (BufferedReader br = new BufferedReader(new InputStreamReader(p.getInputStream()))) {
                String line;
                while ((line = br.readLine()) != null) {
                    String t = line.trim();
                    if (t.startsWith("level:")) {
                        level = Integer.parseInt(t.substring(6).trim());
                    } else if (t.startsWith("temperature:")) {
                        tempDeci = Integer.parseInt(t.substring(12).trim());
                    }
                }
            }
            p.waitFor();
        } catch (Throwable ignored) {}
        double tempC = tempDeci >= 0 ? (tempDeci / 10.0) : 0.0;
        return "{\"battery\":" + level + ",\"tempC\":" + tempC + "}";
    }

    private static String escapeJson(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "");
    }

    public static void main(String[] args) {
        final DisplayPowerService powerService = new DisplayPowerService();
        final PersianInputInjector inputInjector = new PersianInputInjector();
        final VirtualDisplayManager vdm = new VirtualDisplayManager();
        final EncoderProfiles.CodecCaps caps = EncoderProfiles.probeHardwareEncoders();

        powerService.captureSnapshot();

        // Atomic safety guarantee: restore phone rotation/timeout/panel even on abrupt disconnect or kill!
        Runtime.getRuntime().addShutdownHook(new Thread(() -> {
            vdm.destroy();
            powerService.restoreAll();
        }));

        try (LocalServerSocket serverSocket = new LocalServerSocket(SOCKET_NAME)) {
            System.out.println("SYNCFRAME_DAEMON_READY v=" + DAEMON_VERSION +
                    " uid=" + Process.myUid() +
                    " sdk=" + Build.VERSION.SDK_INT +
                    " socket=" + SOCKET_NAME);
            System.out.flush();

            while (running) {
                try (LocalSocket client = serverSocket.accept();
                     BufferedReader reader = new BufferedReader(new InputStreamReader(client.getInputStream(), StandardCharsets.UTF_8));
                     BufferedWriter writer = new BufferedWriter(new OutputStreamWriter(client.getOutputStream(), StandardCharsets.UTF_8))) {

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
                                    "\",\"panelOff\":" + powerService.isPanelOff() + "}";
                        } else if ("PING".equals(cmd)) {
                            reply = "{\"ok\":true,\"pong\":true}";
                        } else if ("TELEMETRY".equals(cmd)) {
                            reply = "{\"ok\":true,\"panelOff\":" + powerService.isPanelOff() +
                                    ",\"display\":\"" + vdm.summary() +
                                    "\",\"power\":" + readBatteryTelemetry() + "}";
                        } else if (cmd.startsWith("INJECT_TEXT ")) {
                            String payload = cmd.substring(12);
                            boolean injected = inputInjector.injectUnicodeText(payload);
                            reply = "{\"ok\":" + injected + ",\"chars\":" + payload.length() + "}";
                        } else if (cmd.startsWith("INJECT_KEY ")) {
                            int kc = Integer.parseInt(cmd.substring(11).trim());
                            boolean injected = inputInjector.injectKeyCode(kc);
                            reply = "{\"ok\":" + injected + ",\"keyCode\":" + kc + "}";
                        } else if ("SCREEN_OFF".equals(cmd)) {
                            boolean ok = powerService.setDisplayPowerMode(false);
                            reply = "{\"ok\":" + ok + ",\"panelOff\":" + powerService.isPanelOff() + "}";
                        } else if ("SCREEN_ON".equals(cmd)) {
                            boolean ok = powerService.setDisplayPowerMode(true);
                            reply = "{\"ok\":" + ok + ",\"panelOff\":" + powerService.isPanelOff() + "}";
                        } else if ("RESTORE_STATE".equals(cmd)) {
                            powerService.restoreAll();
                            reply = "{\"ok\":true,\"restored\":true}";
                        } else if ("SHUTDOWN".equals(cmd)) {
                            running = false;
                            reply = "{\"ok\":true,\"bye\":true}";
                        } else {
                            reply = "{\"ok\":false,\"error\":\"unknown_command\"}";
                        }

                        writer.write(reply);
                        writer.write('\n');
                        writer.flush();
                    }
                } catch (Throwable clientErr) {
                    // Keep daemon alive across transient client disconnects
                }
            }
        } catch (Throwable fatal) {
            System.err.println("SYNCFRAME_DAEMON_FATAL: " + fatal.getMessage());
        } finally {
            vdm.destroy();
            powerService.restoreAll();
        }
    }
}
