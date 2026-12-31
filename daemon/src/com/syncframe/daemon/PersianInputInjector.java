package com.syncframe.daemon;

import android.os.SystemClock;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.KeyCharacterMap;
import android.view.KeyEvent;
import java.lang.reflect.Method;

public final class PersianInputInjector {

    private Object inputManagerInstance;
    private Method injectMethod;

    public PersianInputInjector() {
        resolveInputManager();
    }

    private void resolveInputManager() {
        // Android 14-17: android.hardware.input.InputManagerGlobal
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

    /**
     * Injects full Persian & multilingual Unicode text directly (گ، پ، ژ، چ، ک، ی، نیم‌فاصله U+200C)
     * without requiring the user to switch Android physical keyboard layouts!
     */
    @SuppressWarnings("deprecation")
    public boolean injectUnicodeText(String text) {
        if (text == null || text.isEmpty()) return false;
        if (injectMethod == null) resolveInputManager();
        if (injectMethod == null) return false;

        try {
            long now = SystemClock.uptimeMillis();
            // 1. Direct Unicode ACTION_MULTIPLE KeyEvent (handles گ، پ، ژ، چ، ZWNJ directly in IME/TextView)
            KeyEvent unicodeEvent = new KeyEvent(now, text, KeyCharacterMap.VIRTUAL_KEYBOARD, 0);
            boolean ok = Boolean.TRUE.equals(injectMethod.invoke(inputManagerInstance, unicodeEvent, 0));
            if (ok) return true;
        } catch (Throwable ignored) {}

        // 2. Fallback for strict ASCII-only chars via KeyCharacterMap
        try {
            KeyCharacterMap kcm = KeyCharacterMap.load(KeyCharacterMap.VIRTUAL_KEYBOARD);
            KeyEvent[] events = kcm.getEvents(text.toCharArray());
            if (events != null) {
                for (KeyEvent ev : events) {
                    injectMethod.invoke(inputManagerInstance, ev, 0);
                }
                return true;
            }
        } catch (Throwable ignored) {}

        return false;
    }
}
