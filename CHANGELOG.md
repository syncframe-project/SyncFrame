# Changelog

## [v1.0.0] — Official Production Release (C++20 / Qt 6 RHI / Native Daemon / Kotlin Compose)
### Architecture & Performance
- **True Concurrent Async ADB Multiplexer (`AdbTransport`):** Replaced exclusive `m_ioMutex` stream locking with a dedicated background packet demultiplexer and per-channel queues, enabling simultaneous Mirror/DeX video, live phone audio, and shell commands on a single connection.
- **Phone-Safe Isolated Multi-Window DeX (`VirtualDisplayManager` Pool):** Runs up to 3 Android apps side-by-side in independent virtual displays (`displayId > 0`) with dynamic DPI resizing, 50/50 snapping, and Recent Apps cleanup — 100% isolated from physical Display 0.
- **Hardware UHID Scancode Typing (`UhidKeyboard` + `MirrorController`):** Maps physical keyboard events directly to USB HID Usage codes for native Android `SyncFrame Persian (ISIRI-9147 — گ و پ)` typing with zero clipboard toast spam.
- **Zero-Alloc Opaque Video Pipeline (`VideoDecoder` + `MirrorVideoItem`):** Opaque RGBX8888 decode frames with `TextureIsOpaque` D3D11 fast upload.

### Audiophile Studio & Continuity
- **Progressive RAM Bit-Perfect Audio (`WasapiAudioEngine`):** Streams phone FLAC/WAV directly into a progressive RAM buffer (sub-200 ms start, 0 MB PC disk cache) straight to **WASAPI Exclusive**, plus local PC file playback with embedded cover extraction, **Playlists CRUD**, **Favorites**, **Live Phone Audio**, **Global Windows Media Hotkeys**, and simultaneous dual-language `.lrc` lyrics.
- **End-to-End Encrypted Companion Bridge:** Automatic **ECDH P-256 + HKDF-SHA256 + AES-256-GCM** across all sensitive control commands (`port 53560`) with 6-digit SAS verification.
- **Live Android Widgets (`WidgetHostBridge`), JSON Widget Plugins (`WidgetPluginService`) & 1-Tap In-Place Updates (`ApkUpdateHelper` + `ReleaseServices`):** Full `AppWidgetHost` live rendering + touch dispatch on DeX, custom JSON plugin widgets, SHA-256 verified Windows self-updater, cache cleaner, and 3-step First-Run Onboarding Wizard.
- **Real MP4 Recording (`Mp4VideoRecorder`) & 4K 60fps Camera2 Webcam:** Standard playable `.mp4` muxing via `libavformat` for both Mirror and 4K Webcam, Magic Mouse & Presenter Slides (`UDP 53555`), QuickScan, Share-to-PC, and 2-way Windows Notification Center forwarding.
