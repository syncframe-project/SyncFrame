package com.syncframe.daemon;

import android.media.MediaCodecInfo;
import android.media.MediaCodecList;
import android.os.Build;

public final class EncoderProfiles {

    public static final class CodecCaps {
        public boolean hasHevc;
        public boolean hasAv1;
        public boolean hasAvc;
        public boolean isMediaTek;
        public String preferredMime = "video/avc";
        public String hwEncoderName = "default";
    }

    public static int alignDimension(int px, boolean conservative16) {
        int align = conservative16 ? 16 : 8;
        int clamped = Math.max(320, Math.min(3840, px));
        return (clamped / align) * align;
    }

    public static CodecCaps probeHardwareEncoders() {
        CodecCaps caps = new CodecCaps();
        String hw = ((Build.HARDWARE != null ? Build.HARDWARE : "") + " " +
                     (Build.BOARD != null ? Build.BOARD : "")).toLowerCase();
        caps.isMediaTek = hw.contains("mt") || hw.contains("mediatek") || hw.contains("dimensity");

        try {
            MediaCodecList list = new MediaCodecList(MediaCodecList.REGULAR_CODECS);
            for (MediaCodecInfo info : list.getCodecInfos()) {
                if (!info.isEncoder()) continue;
                String name = info.getName().toLowerCase();
                boolean isSw = name.startsWith("omx.google.") || name.startsWith("c2.android.") || name.contains(".sw.");
                if (isSw) continue;

                for (String type : info.getSupportedTypes()) {
                    if ("video/hevc".equalsIgnoreCase(type)) {
                        caps.hasHevc = true;
                        if (!"video/av01".equals(caps.preferredMime)) {
                            caps.preferredMime = "video/hevc";
                            caps.hwEncoderName = info.getName();
                        }
                    } else if ("video/av01".equalsIgnoreCase(type)) {
                        caps.hasAv1 = true;
                        caps.preferredMime = "video/av01";
                        caps.hwEncoderName = info.getName();
                    } else if ("video/avc".equalsIgnoreCase(type)) {
                        caps.hasAvc = true;
                        if ("default".equals(caps.hwEncoderName)) {
                            caps.hwEncoderName = info.getName();
                        }
                    }
                }
            }
        } catch (Throwable ignored) {
        }
        return caps;
    }
}
