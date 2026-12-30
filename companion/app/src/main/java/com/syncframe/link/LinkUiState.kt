package com.syncframe.link

import android.graphics.Color
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class PcFileItem(
    val name: String,
    val fullPath: String,
    val isDir: Boolean,
    val sizeBytes: Long
)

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
    val laserActive: Boolean = false,
    val mediaTitle: String = "",
    val mediaArtist: String = "",
    val mediaPlaying: Boolean = false,
    val mediaPosMs: Long = 0L,
    val mediaDurMs: Long = 0L,
    val mediaArtHash: Int = 0,
    val accentColor: Int = Color.parseColor("#38BDF8"),
    val configRevision: Int = 0,
    val customWallpaperRev: Int = 0,
    val syncedDexWallpaper: String = "DEFAULT",
    val pcCurrentDir: String = "",
    val pcParentDir: String = "",
    val pcDirItems: List<PcFileItem> = emptyList(),
    val pcDirLoading: Boolean = false,
    val transferActive: Boolean = false,
    val transferLabel: String = "",
    val transferPct: Int = 0,
    val transferMbps: Double = 0.0
)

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
        _state.update { cur ->
            cur.copy(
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

    fun publishPcDirLoading(loading: Boolean) {
        _state.update { it.copy(pcDirLoading = loading) }
    }

    fun publishPcDirList(path: String, parent: String, items: List<PcFileItem>) {
        _state.update { it.copy(pcCurrentDir = path, pcParentDir = parent, pcDirItems = items, pcDirLoading = false) }
    }

    fun publishTransferProgress(active: Boolean, label: String, pct: Int, mbps: Double) {
        _state.update { it.copy(transferActive = active, transferLabel = label, transferPct = pct, transferMbps = mbps) }
    }

    fun publishLaserState(active: Boolean) {
        _state.update { it.copy(laserActive = active) }
    }
}
