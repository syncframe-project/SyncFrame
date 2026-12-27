package com.syncframe.link

import android.app.Activity
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.ColorMatrix
import android.graphics.ColorMatrixColorFilter
import android.graphics.Matrix
import android.graphics.Paint
import android.media.ExifInterface
import android.os.Bundle
import android.provider.MediaStore
import android.util.Base64
import android.widget.Toast
import androidx.core.content.FileProvider
import java.io.ByteArrayOutputStream
import java.io.File

/**
 * Phase 3 Quick Document Scan (Continuity Camera -> Windows PC):
 * Launches native phone camera, applies crisp document contrast enhancement, strips EXIF/GPS metadata,
 * and delivers the scanned page directly to Windows Desktop & Lumina SuperHub!
 */
class QuickScanActivity : Activity() {
    private var captureFile: File? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        try {
            val scanDir = File(cacheDir, "shared")
            if (!scanDir.exists()) scanDir.mkdirs()
            val outFile = File(scanDir, "SyncFrame_Scan_${System.currentTimeMillis() % 100000}.jpg")
            captureFile = outFile
            val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", outFile)
            val cam = Intent(MediaStore.ACTION_IMAGE_CAPTURE).apply {
                putExtra(MediaStore.EXTRA_OUTPUT, uri)
                addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION or Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            @Suppress("DEPRECATION")
            startActivityForResult(cam, 412)
        } catch (_: Throwable) {
            Toast.makeText(this, "Could not launch camera for document scan.", Toast.LENGTH_SHORT).show()
            finish()
        }
    }

    @Suppress("DEPRECATION")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode == 412 && resultCode == RESULT_OK) {
            val f = captureFile
            if (f != null && f.exists() && f.length() > 1024L) {
                Thread {
                    val sent = enhanceAndTransmitScan(f)
                    runOnUiThread {
                        Toast.makeText(
                            applicationContext,
                            if (sent) "Scanned document sent to SyncFrame PC Desktop!" else "Connect SyncFrame PC to receive scan.",
                            Toast.LENGTH_SHORT
                        ).show()
                    }
                    try { f.delete() } catch (_: Throwable) {}
                }.start()
            }
        }
        finish()
    }

    private fun enhanceAndTransmitScan(file: File): Boolean {
        if (!SyncFrameLinkService.isConnected) return false
        return try {
            val opts = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeFile(file.absolutePath, opts)
            var sample = 1
            while (maxOf(opts.outWidth, opts.outHeight) / (sample * 2) >= 1800) sample *= 2
            val decoded = BitmapFactory.decodeFile(file.absolutePath, BitmapFactory.Options().apply { inSampleSize = sample })
                ?: return false
            val rotDeg = try {
                when (ExifInterface(file.absolutePath).getAttributeInt(ExifInterface.TAG_ORIENTATION, ExifInterface.ORIENTATION_NORMAL)) {
                    ExifInterface.ORIENTATION_ROTATE_90 -> 90f
                    ExifInterface.ORIENTATION_ROTATE_180 -> 180f
                    ExifInterface.ORIENTATION_ROTATE_270 -> 270f
                    else -> 0f
                }
            } catch (_: Throwable) { 0f }
            val src = if (rotDeg != 0f) {
                val m = Matrix().apply { postRotate(rotDeg) }
                val rotated = Bitmap.createBitmap(decoded, 0, 0, decoded.width, decoded.height, m, true)
                if (rotated !== decoded) decoded.recycle()
                rotated
            } else decoded

            // Mild crisp document contrast boost (clean readable notes/whiteboard without destroying color)
            val enhanced = Bitmap.createBitmap(src.width, src.height, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(enhanced)
            val cm = ColorMatrix(floatArrayOf(
                1.18f, 0f, 0f, 0f, -14f,
                0f, 1.18f, 0f, 0f, -14f,
                0f, 0f, 1.18f, 0f, -14f,
                0f, 0f, 0f, 1f, 0f
            ))
            val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { colorFilter = ColorMatrixColorFilter(cm) }
            canvas.drawBitmap(src, 0f, 0f, paint)
            src.recycle()

            val bos = ByteArrayOutputStream()
            enhanced.compress(Bitmap.CompressFormat.JPEG, 88, bos)
            enhanced.recycle()
            val b64 = Base64.encodeToString(bos.toByteArray(), Base64.NO_WRAP)
            SyncFrameLinkService.sendShareToPc("file", file.name, b64)
        } catch (_: Throwable) {
            false
        }
    }
}
