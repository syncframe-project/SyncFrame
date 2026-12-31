package com.syncframe.daemon;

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
    private long touchDownTime = 0L;

    public PersianInputInjector() {
        resolveInputManager();
    }

    private void resolveInputManager() {
        for (String clsName : new String[]{
            "android.hardware.input.InputManagerGlobal",
            "android.hardware.input.InputManager"
        }) {
            try {
                Class<?> cls = Class.forName(clsName);
                Method getInst = cls.getMethod("getInstance");
                Object inst = getInst.invoke(null);
                Method inj = cls.getMethod("injectInputEvent", InputEvent.class, int.class);
                if (inst != null && inj != null) {
                    inputManagerInstance = inst;
                    injectMethod = inj;
                    return;
                }
            } catch (Throwable ignored) {}
        }
    }

    public boolean injectKeyCode(int keyCode) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            KeyEvent down = new KeyEvent(now, now, KeyEvent.ACTION_DOWN, keyCode, 0, 0,
                    KeyCharacterMap.VIRTUAL_KEYBOARD, 0, 0, InputDevice.SOURCE_KEYBOARD);
            KeyEvent up = new KeyEvent(now, now, KeyEvent.ACTION_UP, keyCode, 0, 0,
                    KeyCharacterMap.VIRTUAL_KEYBOARD, 0, 0, InputDevice.SOURCE_KEYBOARD);
            injectMethod.invoke(inputManagerInstance, down, 0);
            injectMethod.invoke(inputManagerInstance, up, 0);
            return true;
        } catch (Throwable t) {
            return false;
        }
    }

    public boolean injectTouch(int action, float xPx, float yPx) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            if (action == MotionEvent.ACTION_DOWN || touchDownTime == 0L) {
                touchDownTime = now;
            }
            float pressure = (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) ? 0.0f : 1.0f;
            MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[]{new MotionEvent.PointerProperties()};
            props[0].id = 0;
            props[0].toolType = MotionEvent.TOOL_TYPE_FINGER;

            MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[]{new MotionEvent.PointerCoords()};
            coords[0].x = xPx;
            coords[0].y = yPx;
            coords[0].pressure = pressure;
            coords[0].size = 0.05f;

            MotionEvent ev = MotionEvent.obtain(
                    touchDownTime, now, action, 1, props, coords,
                    0, 0, 1.0f, 1.0f, 0, 0, InputDevice.SOURCE_TOUCHSCREEN, 0);
            try {
                return Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, ev, 0));
            } finally {
                ev.recycle();
                if (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) {
                    touchDownTime = 0L;
                }
            }
        } catch (Throwable t) {
            return false;
        }
    }

    public boolean injectScroll(float xPx, float yPx, float vScroll) {
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[]{new MotionEvent.PointerProperties()};
            props[0].id = 0;
            props[0].toolType = MotionEvent.TOOL_TYPE_MOUSE;

            MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[]{new MotionEvent.PointerCoords()};
            coords[0].x = xPx;
            coords[0].y = yPx;
            coords[0].setAxisValue(MotionEvent.AXIS_VSCROLL, vScroll);

            MotionEvent ev = MotionEvent.obtain(
                    now, now, MotionEvent.ACTION_SCROLL, 1, props, coords,
                    0, 0, 1.0f, 1.0f, 0, 0, InputDevice.SOURCE_MOUSE, 0);
            try {
                return Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, ev, 0));
            } finally {
                ev.recycle();
            }
        } catch (Throwable t) {
            return false;
        }
    }

    @SuppressWarnings("deprecation")
    public boolean injectUnicodeText(String text) {
        if (text == null || text.isEmpty()) return false;
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;
        try {
            long now = SystemClock.uptimeMillis();
            KeyEvent unicodeEvent = new KeyEvent(now, text, KeyCharacterMap.VIRTUAL_KEYBOARD, 0);
            if (Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, unicodeEvent, 0))) {
                return true;
            }
        } catch (Throwable ignored) {}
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
