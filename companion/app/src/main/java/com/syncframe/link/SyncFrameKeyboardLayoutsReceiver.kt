package com.syncframe.link

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/**
 * Passive manifest receiver for `android.hardware.input.action.QUERY_KEYBOARD_LAYOUTS`.
 * Exposes SyncFrame's native Windows Persian (ISIRI-9147) physical keyboard layout (`گ` on `'`, `پ` on `\`, ZWNJ on Shift+Space)
 * directly inside Android's System -> Physical Keyboard -> Layouts picker with zero runtime overhead!
 */
class SyncFrameKeyboardLayoutsReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context?, intent: Intent?) {
        // Android InputManagerService reads our @xml/keyboard_layouts metadata directly from the manifest.
    }
}
