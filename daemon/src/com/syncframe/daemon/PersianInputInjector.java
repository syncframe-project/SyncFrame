package com.syncframe.daemon;

import android.content.ClipData;
import android.os.IBinder;
import android.os.SystemClock;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.KeyCharacterMap;
import android.view.KeyEvent;
import android.view.MotionEvent;
import java.lang.reflect.Method;

public final class PersianInputInjector {

    private Object inputManagerInstance;
    private Method injectMethod;
    private Object clipboardService;
    private long touchDownTime = 0L;
    private volatile int targetDisplayId = 0;
    public void setTargetDisplayId(int id) { targetDisplayId = Math.max(0, id); }
    private void applyDisplayId(InputEvent ev) {
        if (targetDisplayId <= 0) return;
        try { InputEvent.class.getMethod("setDisplayId", int.class).invoke(ev, targetDisplayId); } catch (Throwable ignored) {}
    }

    public PersianInputInjector() {
        resolveInputManager();
        resolveClipboardService();
    }

    private void resolveInputManager() {
        for (String clsName : new String[]{
            "android.hardware.input.InputManagerGlobal",
            "android.hardware.input.InputManager"
        }) {
            try {
                Class<?> cls = Class.forName(clsName);
                Object inst = cls.getMethod("getInstance").invoke(null);
                Method inj = cls.getMethod("injectInputEvent", InputEvent.class, int.class);
                if (inst != null && inj != null) {
                    inputManagerInstance = inst;
                    injectMethod = inj;
                    return;
                }
            } catch (Throwable ignored) {}
        }
    }

    private void resolveClipboardService() {
        try {
            Class<?> sm = Class.forName("android.os.ServiceManager");
            IBinder binder = (IBinder) sm.getMethod("getService", String.class).invoke(null, "clipboard");
            if (binder == null) return;
            Class<?> stub = Class.forName("android.content.IClipboard$Stub");
            clipboardService = stub.getMethod("asInterface", IBinder.class).invoke(null, binder);
        } catch (Throwable ignored) {}
    }

    public boolean setAndroidClipboard(String text) {
        if (clipboardService == null) resolveClipboardService();
        if (clipboardService == null) return false;
        ClipData clip = ClipData.newPlainText("SyncFrame", text);
        for (Method m : clipboardService.getClass().getMethods()) {
            if (!"setPrimaryClip".equals(m.getName())) continue;
            Class<?>[] pt = m.getParameterTypes();
            try {
                if (pt.length == 2) { m.invoke(clipboardService, clip, "com.android.shell"); return true; }
                else if (pt.length == 3) {
                    if (pt[2] == int.class) m.invoke(clipboardService, clip, "com.android.shell", 0);
                    else m.invoke(clipboardService, clip, "com.android.shell", null);
                    return true;
                } else if (pt.length == 4) { m.invoke(clipboardService, clip, "com.android.shell", null, 0); return true; }
                else if (pt.length == 5) { m.invoke(clipboardService, clip, "com.android.shell", null, 0, 0); return true; }
                else if (pt.length == 6) { m.invoke(clipboardService, clip, "com.android.shell", null, 0, 0, false); return true; }
            } catch (Throwable ignored) {}
        }
        return false;
    }

    public String getAndroidClipboard() {
        if (clipboardService == null) resolveClipboardService();
        if (clipboardService == null) return "";
        for (Method m : clipboardService.getClass().getMethods()) {
            if (!"getPrimaryClip".equals(m.getName())) continue;
            Class<?>[] pt = m.getParameterTypes();
            try {
                Object res = null;
                if (pt.length == 1) res = m.invoke(clipboardService, "com.android.shell");
                else if (pt.length == 2) res = (pt[1] == int.class) ? m.invoke(clipboardService, "com.android.shell", 0) : m.invoke(clipboardService, "com.android.shell", null);
                else if (pt.length == 3) res = m.invoke(clipboardService, "com.android.shell", null, 0);
                else if (pt.length == 4) res = m.invoke(clipboardService, "com.android.shell", null, 0, 0);
                else if (pt.length == 5) res = m.invoke(clipboardService, "com.android.shell", null, 0, 0, false);
                if (res instanceof ClipData) {
                    ClipData cd = (ClipData) res;
                    if (cd.getItemCount() > 0 && cd.getItemAt(0).getText() != null) {
                        return cd.getItemAt(0).getText().toString();
                    }
                    return "";
                }
            } catch (Throwable ignored) {}
        }
        return "";
    }

    public boolean injectKeyCode(int keyCode) {
        return injectKeyCodeWithMeta(keyCode, 0);
    }

    public boolean injectKeyCodeWithMeta(int keyCode, int metaState) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            KeyEvent down = new KeyEvent(now, now, KeyEvent.ACTION_DOWN, keyCode, 0, metaState,
                    KeyCharacterMap.VIRTUAL_KEYBOARD, 0, 0, InputDevice.SOURCE_KEYBOARD);
            KeyEvent up = new KeyEvent(now, now, KeyEvent.ACTION_UP, keyCode, 0, metaState,
                    KeyCharacterMap.VIRTUAL_KEYBOARD, 0, 0, InputDevice.SOURCE_KEYBOARD);
            applyDisplayId(down); applyDisplayId(up);
            injectMethod.invoke(inputManagerInstance, down, 0);
            injectMethod.invoke(inputManagerInstance, up, 0);
            return true;
        } catch (Throwable t) { return false; }
    }

    public boolean injectTouch(int action, float xPx, float yPx) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            if (action == MotionEvent.ACTION_DOWN || touchDownTime == 0L) touchDownTime = now;
            float pressure = (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) ? 0.0f : 1.0f;
            MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[]{new MotionEvent.PointerProperties()};
            props[0].id = 0; props[0].toolType = MotionEvent.TOOL_TYPE_FINGER;
            MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[]{new MotionEvent.PointerCoords()};
            coords[0].x = xPx; coords[0].y = yPx; coords[0].pressure = pressure; coords[0].size = 0.05f;
            MotionEvent ev = MotionEvent.obtain(
                    touchDownTime, now, action, 1, props, coords,
                    0, 0, 1.0f, 1.0f, 0, 0, InputDevice.SOURCE_TOUCHSCREEN, 0);
            try {
                applyDisplayId(ev);
                return Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, ev, 0));
            } finally {
                ev.recycle();
                if (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) touchDownTime = 0L;
            }
        } catch (Throwable t) { return false; }
    }

    public boolean injectScroll(float xPx, float yPx, float vScroll) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[]{new MotionEvent.PointerProperties()};
            props[0].id = 0; props[0].toolType = MotionEvent.TOOL_TYPE_MOUSE;
            MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[]{new MotionEvent.PointerCoords()};
            coords[0].x = xPx; coords[0].y = yPx; coords[0].setAxisValue(MotionEvent.AXIS_VSCROLL, vScroll);
            MotionEvent ev = MotionEvent.obtain(
                    now, now, MotionEvent.ACTION_SCROLL, 1, props, coords,
                    0, 0, 1.0f, 1.0f, 0, 0, InputDevice.SOURCE_MOUSE, 0);
            try {
                applyDisplayId(ev);
                return Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, ev, 0));
            } finally {
                ev.recycle();
            }
        } catch (Throwable t) { return false; }
    }

    @SuppressWarnings("deprecation")
    public boolean injectUnicodeText(String text) {
        if (text == null || text.isEmpty()) return false;
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        // Tier 1 (FASTEST <1ms, zero clipboard touch!): Direct Unicode KeyEvent injection!
        try {
            long now = SystemClock.uptimeMillis();
            KeyEvent unicodeEvent = new KeyEvent(now, text, KeyCharacterMap.VIRTUAL_KEYBOARD, 0);
            applyDisplayId(unicodeEvent);
            if (Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, unicodeEvent, 0))) return true;
        } catch (Throwable ignored) {}
        // Tier 2 (Fallback for apps ignoring ACTION_MULTIPLE): IClipboard + Paste
        if (setAndroidClipboard(text)) {
            if (injectKeyCode(KeyEvent.KEYCODE_PASTE) ||
                injectKeyCodeWithMeta(KeyEvent.KEYCODE_V, KeyEvent.META_CTRL_ON | KeyEvent.META_CTRL_LEFT_ON)) {
                return true;
            }
        }
        try {
            KeyCharacterMap kcm = KeyCharacterMap.load(KeyCharacterMap.VIRTUAL_KEYBOARD);
            KeyEvent[] events = kcm.getEvents(text.toCharArray());
            if (events != null) {
                for (KeyEvent ev : events) injectMethod.invoke(inputManagerInstance, ev, 0);
                return true;
            }
        } catch (Throwable ignored) {}
        return false;
    }
}
