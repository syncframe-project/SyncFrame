package com.syncframe.link

import android.app.Activity
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.Toast

class ShareToPcActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (intent?.action == Intent.ACTION_SEND) {
            val txt = intent.getStringExtra(Intent.EXTRA_TEXT)
            val uri = intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
            if (!txt.isNullOrBlank()) {
                SyncFrameLinkService.queueSharedItem("text", txt)
                Toast.makeText(this, "Sent to SyncFrame PC!", Toast.LENGTH_SHORT).show()
            } else if (uri != null) {
                SyncFrameLinkService.queueSharedItem("uri", uri.toString())
                Toast.makeText(this, "File queued for SyncFrame PC!", Toast.LENGTH_SHORT).show()
            }
        }
        finish()
    }
}
