package com.syncframe.link

import android.app.Activity
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.ColorMatrix
import android.graphics.ColorMatrixColorFilter
import android.graphics.Paint
import android.os.Bundle
import android.provider.MediaStore
import android.widget.Toast
import androidx.core.content.FileProvider
import java.io.File
import java.io.FileOutputStream

class QuickScanActivity : Activity() {
    private var captureFile: File? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        try {
            val dir = File(cacheDir, "shared").apply { mkdirs() }
            val f = File(dir, "SyncFrame_Scan_${System.currentTimeMillis() % 100000}.jpg")
            captureFile = f
            val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", f)
            val cam = Intent(MediaStore.ACTION_IMAGE_CAPTURE).apply {
                putExtra(MediaStore.EXTRA_OUTPUT, uri)
                addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION or Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            @Suppress("DEPRECATION")
            startActivityForResult(cam, 412)
        } catch (_: Throwable) {
            Toast.makeText(this, "Could not launch QuickScan camera", Toast.LENGTH_SHORT).show()
            finish()
        }
    }

    @Suppress("DEPRECATION")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode == 412 && resultCode == RESULT_OK) {
            val f = captureFile
            if (f != null && f.exists() && f.length() > 100) {
                try {
                    val raw = BitmapFactory.decodeFile(f.absolutePath)
                    if (raw != null) {
                        val out = Bitmap.createBitmap(raw.width, raw.height, Bitmap.Config.ARGB_8888)
                        val c = Canvas(out)
                        val cm = ColorMatrix(floatArrayOf(
                            1.22f, 0f, 0f, 0f, -18f,
                            0f, 1.22f, 0f, 0f, -18f,
                            0f, 0f, 1.22f, 0f, -18f,
                            0f, 0f, 0f, 1f, 0f
                        ))
                        val p = Paint().apply { colorFilter = ColorMatrixColorFilter(cm) }
                        c.drawBitmap(raw, 0f, 0f, p)
                        FileOutputStream(f).use { fos -> out.compress(Bitmap.CompressFormat.JPEG, 92, fos) }
                        out.recycle(); raw.recycle()
                    }
                    SyncFrameLinkService.queueSharedItem("scan", f.absolutePath)
                    Toast.makeText(this, "Document Scan queued for SyncFrame PC!", Toast.LENGTH_SHORT).show()
                } catch (_: Throwable) {}
            }
        }
        finish()
    }
}
