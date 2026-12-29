package com.syncframe.link

import android.graphics.Color
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class LinkUiState(
    val isConnected: Boolean = false,
    val isEncrypted: Boolean = false,
    val peerFingerprint: String = "",
    val sixDigitSas: String = "",
    val activeWidgetCount: Int = 0,
    val pcRamPct: Int = -1,
    val pcBatPct: Int = -1,
    val pcOnAc: Boolean = true,
    val pcPrivacyActive: Boolean = false,
    val mediaTitle: String = "",
    val mediaArtist: String = "",
    val mediaPlaying: Boolean = false,
    val mediaPosMs: Long = 0L,
    val mediaDurMs: Long = 0L,
    val mediaArtHash: Int = 0,
    val accentColor: Int = Color.parseColor("#38BDF8"),
    val configRevision: Int = 0,
    val customWallpaperRev: Int = 0,
    val syncedDexWallpaper: String = "DEFAULT"
)

/**
 * Central Reactive StateFlow Bus for SyncFrame Link v0.5.0-p3:
 * Bridges background socket events (`SyncFrameLinkService`) into `MainActivity` &amp; `MagicInputActivity`
 * with zero full-page rebuilds and instant 0ms PC &lt;-&gt; Phone UI synchronization!
 */
object LinkStateBus {
    private val _state = MutableStateFlow(LinkUiState())
    val state: StateFlow<LinkUiState> = _state.asStateFlow()

    fun publishFromService(
        connected: Boolean,
        encrypted: Boolean,
        peerFp: String,
        sasCode: String = "",
        widgetCount: Int,
        pcRam: Int,
        pcBat: Int,
        pcAc: Boolean,
        pcPrivacy: Boolean,
        mTitle: String,
        mArtist: String,
        mPlaying: Boolean,
        mPosMs: Long,
        mDurMs: Long,
        mArtBytes: ByteArray?,
        accent: Int,
        cfgRev: Int,
        wpRev: Int = _state.value.customWallpaperRev,
        wpKey: String = _state.value.syncedDexWallpaper
    ) {
        _state.update {
            LinkUiState(
                isConnected = connected,
                isEncrypted = encrypted,
                peerFingerprint = peerFp,
                sixDigitSas = sasCode,
                activeWidgetCount = widgetCount,
                pcRamPct = pcRam,
                pcBatPct = pcBat,
                pcOnAc = pcAc,
                pcPrivacyActive = pcPrivacy,
                mediaTitle = mTitle,
                mediaArtist = mArtist,
                mediaPlaying = mPlaying,
                mediaPosMs = mPosMs,
                mediaDurMs = mDurMs,
                mediaArtHash = mArtBytes?.contentHashCode() ?: 0,
                accentColor = accent,
                configRevision = cfgRev,
                customWallpaperRev = wpRev,
                syncedDexWallpaper = wpKey
            )
        }
    }
}
