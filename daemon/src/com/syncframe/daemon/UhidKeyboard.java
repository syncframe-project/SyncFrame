package com.syncframe.daemon;

import android.system.Os;
import android.system.OsConstants;
import java.io.FileDescriptor;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;

public final class UhidKeyboard {

    private static final int UHID_DESTROY = 1;
    private static final int UHID_CREATE2 = 11;
    private static final int UHID_INPUT2  = 12;
    private static final int BUS_USB = 0x03;

    private static final byte[] KEYBOARD_REPORT_DESC = new byte[]{
        0x05, 0x01, 0x09, 0x06, (byte)0xA1, 0x01,
        0x05, 0x07, 0x19, (byte)0xE0, 0x29, (byte)0xE7,
        0x15, 0x00, 0x25, 0x01, 0x75, 0x01, (byte)0x95, 0x08, (byte)0x81, 0x02,
        (byte)0x95, 0x01, 0x75, 0x08, (byte)0x81, 0x01,
        (byte)0x95, 0x06, 0x75, 0x08, 0x15, 0x00, 0x25, 0x65,
        0x05, 0x07, 0x19, 0x00, 0x29, 0x65, (byte)0x81, 0x00, (byte)0xC0
    };

    private FileDescriptor fd;
    private boolean ready = false;

    public synchronized boolean open() {
        if (ready && fd != null) return true;
        try {
            fd = Os.open("/dev/uhid", OsConstants.O_RDWR | OsConstants.O_NONBLOCK, 0);
            ByteBuffer bb = ByteBuffer.allocate(4 + 128 + 64 + 64 + 2 + 2 + 16 + KEYBOARD_REPORT_DESC.length);
            bb.order(ByteOrder.LITTLE_ENDIAN);
            bb.putInt(UHID_CREATE2);
            putFixedString(bb, "SyncFrame Virtual Keyboard", 128);
            putFixedString(bb, "syncframe/uhid/kb0", 64);
            putFixedString(bb, "sf-kb-2", 64);
            bb.putShort((short) KEYBOARD_REPORT_DESC.length);
            bb.putShort((short) BUS_USB);
            bb.putInt(0x18D1);
            bb.putInt(0x5F02);
            bb.putInt(0x0220);
            bb.putInt(0);
            bb.put(KEYBOARD_REPORT_DESC);
            Os.write(fd, bb.array(), 0, bb.position());
            ready = true;
            return true;
        } catch (Throwable t) {
            close();
            return false;
        }
    }

    public boolean isReady() { return ready; }

    public synchronized boolean tapHidKey(int modMask, int hidUsage) {
        if (!ready || fd == null || hidUsage <= 0) return false;
        try { sendReport(modMask, hidUsage); sendReport(0, 0); return true; }
        catch (Throwable t) { return false; }
    }

    private void sendReport(int modMask, int hidUsage) throws Exception {
        ByteBuffer bb = ByteBuffer.allocate(4 + 2 + 8).order(ByteOrder.LITTLE_ENDIAN);
        bb.putInt(UHID_INPUT2);
        bb.putShort((short) 8);
        bb.put((byte) (modMask & 0xFF));
        bb.put((byte) 0);
        bb.put((byte) (hidUsage & 0xFF));
        bb.put((byte) 0); bb.put((byte) 0); bb.put((byte) 0); bb.put((byte) 0); bb.put((byte) 0);
        Os.write(fd, bb.array(), 0, bb.position());
    }

    public synchronized void close() {
        ready = false;
        if (fd != null) {
            try {
                ByteBuffer bb = ByteBuffer.allocate(4).order(ByteOrder.LITTLE_ENDIAN);
                bb.putInt(UHID_DESTROY);
                Os.write(fd, bb.array(), 0, 4);
            } catch (Throwable ignored) {}
            try { Os.close(fd); } catch (Throwable ignored) {}
            fd = null;
        }
    }

    private static void putFixedString(ByteBuffer bb, String s, int maxLen) {
        byte[] b = s.getBytes();
        int n = Math.min(b.length, maxLen - 1);
        bb.put(b, 0, n);
        for (int i = n; i < maxLen; ++i) bb.put((byte) 0);
    }
}
