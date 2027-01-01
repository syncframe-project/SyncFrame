package com.syncframe.link

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Rect
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Handler
import android.os.HandlerThread
import android.util.Size
import android.view.Surface
import java.io.DataOutputStream
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.locks.ReentrantLock
import kotlin.math.abs

class Camera2WebcamStreamer(private val context: Context) {

    private val sessionLock = ReentrantLock()

    @Volatile private var running = false
    @Volatile private var useFront = false
    @Volatile private var torchEnabled = false
    @Volatile private var zoomRatio = 1.0f

    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null
    private var requestBuilder: CaptureRequest.Builder? = null
    private var sensorRect: Rect? = null
    private var maxZoom = 4.0f

    fun updateControls(front: Boolean, torch: Boolean, zoom: Float) {
        val lensChanged = (front != useFront)
        useFront = front
        torchEnabled = torch && !front
        zoomRatio = zoom.coerceIn(1.0f, maxZoom)
        if (lensChanged) {
            stop()
            return
        }
        applyLiveRequestParams()
    }

    private fun applyLiveRequestParams() {
        val bld = requestBuilder ?: return
        val sess = captureSession ?: return
        try {
            bld.set(
                CaptureRequest.FLASH_MODE,
                if (torchEnabled) CaptureRequest.FLASH_MODE_TORCH else CaptureRequest.FLASH_MODE_OFF
            )
            val sr = sensorRect
            if (sr != null && zoomRatio > 1.01f) {
                val cropW = (sr.width() / zoomRatio).toInt().coerceAtLeast(16)
                val cropH = (sr.height() / zoomRatio).toInt().coerceAtLeast(16)
                val left = (sr.width() - cropW) / 2
                val top = (sr.height() - cropH) / 2
                bld.set(CaptureRequest.SCALER_CROP_REGION, Rect(left, top, left + cropW, top + cropH))
            } else if (sr != null) {
                bld.set(CaptureRequest.SCALER_CROP_REGION, sr)
            }
            sess.setRepeatingRequest(bld.build(), null, null)
        } catch (_: Throwable) {}
    }

    fun stop() { running = false }

    private fun chooseSupportedVideoSize(chars: CameraCharacteristics, reqW: Int, reqH: Int): Size {
        val map = chars.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP)
        val choices = map?.getOutputSizes(MediaCodec::class.java)
            ?.filter { it.width <= 1920 && it.height <= 1080 && it.width >= 640 && it.height >= 360 }
            ?: emptyList()
        if (choices.isEmpty()) {
            return Size(((reqW.coerceIn(640, 1920)) / 16) * 16, ((reqH.coerceIn(360, 1080)) / 16) * 16)
        }
        val exact = choices.firstOrNull { it.width == reqW && it.height == reqH }
        if (exact != null) return exact
        return choices.minByOrNull { abs(it.width - reqW) * 2 + abs(it.height - reqH) * 2 } ?: Size(1280, 720)
    }

    @SuppressLint("MissingPermission")
    fun streamBlocking(dos: DataOutputStream, front: Boolean, width: Int, height: Int, torch: Boolean) {
        running = false
        sessionLock.lock()
        try {
            running = true
            useFront = front
            torchEnabled = torch && !front

            val cm = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager
            val targetFacing = if (front) CameraCharacteristics.LENS_FACING_FRONT else CameraCharacteristics.LENS_FACING_BACK
            val camId = cm.cameraIdList.firstOrNull { id ->
                cm.getCameraCharacteristics(id).get(CameraCharacteristics.LENS_FACING) == targetFacing
            } ?: cm.cameraIdList.firstOrNull() ?: return

            val chars = cm.getCameraCharacteristics(camId)
            sensorRect = chars.get(CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE)
            maxZoom = (chars.get(CameraCharacteristics.SCALER_AVAILABLE_MAX_DIGITAL_ZOOM) ?: 4.0f).coerceIn(1.0f, 8.0f)

            val chosenSize = chooseSupportedVideoSize(chars, width, height)
            val encW = (chosenSize.width / 16) * 16
            val encH = (chosenSize.height / 16) * 16
            val bitrate = if (encW >= 1920) 8_000_000 else 5_000_000

            var codecId = 2
            val codec: MediaCodec = try {
                MediaCodec.createEncoderByType("video/hevc").also {
                    val fmt = MediaFormat.createVideoFormat("video/hevc", encW, encH)
                    fmt.setInteger(MediaFormat.KEY_BIT_RATE, bitrate)
                    fmt.setInteger(MediaFormat.KEY_FRAME_RATE, 30)
                    fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
                    fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
                    it.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
                }
            } catch (_: Throwable) {
                codecId = 1
                MediaCodec.createEncoderByType("video/avc").also {
                    val fmt = MediaFormat.createVideoFormat("video/avc", encW, encH)
                    fmt.setInteger(MediaFormat.KEY_BIT_RATE, bitrate)
                    fmt.setInteger(MediaFormat.KEY_FRAME_RATE, 30)
                    fmt.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
                    fmt.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
                    it.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
                }
            }

            val inputSurface: Surface = codec.createInputSurface()
            codec.start()

            val camThread = HandlerThread("SyncFrameCam2").apply { start() }
            val camHandler = Handler(camThread.looper)
            val openLatch = CountDownLatch(1)
            val closeLatch = CountDownLatch(1)
            var cameraOpened = false

            try {
                cm.openCamera(camId, object : CameraDevice.StateCallback() {
                    override fun onOpened(camera: CameraDevice) {
                        cameraDevice = camera
                        cameraOpened = true
                        try {
                            val bld = camera.createCaptureRequest(CameraDevice.TEMPLATE_RECORD)
                            bld.addTarget(inputSurface)
                            bld.set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO)
                            bld.set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_ON)
                            bld.set(CaptureRequest.FLASH_MODE, if (torchEnabled) CaptureRequest.FLASH_MODE_TORCH else CaptureRequest.FLASH_MODE_OFF)
                            requestBuilder = bld

                            @Suppress("DEPRECATION")
                            camera.createCaptureSession(listOf(inputSurface), object : CameraCaptureSession.StateCallback() {
                                override fun onConfigured(session: CameraCaptureSession) {
                                    captureSession = session
                                    try { applyLiveRequestParams() } catch (_: Throwable) {
                                        try { session.setRepeatingRequest(bld.build(), null, camHandler) } catch (_: Throwable) {}
                                    }
                                    openLatch.countDown()
                                }
                                override fun onConfigureFailed(session: CameraCaptureSession) { running = false; openLatch.countDown() }
                            }, camHandler)
                        } catch (_: Throwable) { running = false; openLatch.countDown() }
                    }
                    override fun onClosed(camera: CameraDevice) { closeLatch.countDown() }
                    override fun onDisconnected(camera: CameraDevice) {
                        running = false; openLatch.countDown()
                        try { camera.close() } catch (_: Throwable) { closeLatch.countDown() }
                    }
                    override fun onError(camera: CameraDevice, error: Int) {
                        running = false; openLatch.countDown()
                        try { camera.close() } catch (_: Throwable) { closeLatch.countDown() }
                    }
                }, camHandler)

                if (!openLatch.await(5, TimeUnit.SECONDS)) running = false

                val info = MediaCodec.BufferInfo()
                var copyBuf = ByteArray(512 * 1024)
                while (running) {
                    val outIdx = codec.dequeueOutputBuffer(info, 25_000L)
                    if (outIdx >= 0) {
                        try {
                            if (info.size > 0) {
                                val bb = codec.getOutputBuffer(outIdx)
                                if (bb != null) {
                                    bb.position(info.offset); bb.limit(info.offset + info.size)
                                    if (copyBuf.size < info.size) copyBuf = ByteArray(info.size)
                                    bb.get(copyBuf, 0, info.size)
                                    var flags = 0
                                    if ((info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) flags = flags or 1
                                    if ((info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0) flags = flags or 2
                                    dos.writeByte('S'.code); dos.writeByte('F'.code); dos.writeByte('V'.code); dos.writeByte('3'.code)
                                    dos.writeByte(codecId); dos.writeByte(flags); dos.writeShort(0)
                                    dos.writeInt(info.size); dos.writeLong(info.presentationTimeUs)
                                    dos.writeShort(encW); dos.writeShort(encH)
                                    dos.write(copyBuf, 0, info.size); dos.flush()
                                }
                            }
                        } finally { codec.releaseOutputBuffer(outIdx, false) }
                    }
                }
            } catch (_: Throwable) {
            } finally {
                running = false
                try { captureSession?.stopRepeating() } catch (_: Throwable) {}
                try { captureSession?.close() } catch (_: Throwable) {}
                try { cameraDevice?.close() } catch (_: Throwable) {}
                if (cameraOpened) { try { closeLatch.await(1500, TimeUnit.MILLISECONDS) } catch (_: Throwable) {} }
                captureSession = null; cameraDevice = null; requestBuilder = null
                try { codec.stop() } catch (_: Throwable) {}
                try { codec.release() } catch (_: Throwable) {}
                try { inputSurface.release() } catch (_: Throwable) {}
                camThread.quitSafely()
            }
        } finally {
            sessionLock.unlock()
        }
    }
}
