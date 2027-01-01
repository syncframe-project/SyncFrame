package com.syncframe.link

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Bundle
import android.view.KeyEvent
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.util.concurrent.Executors

class MagicInputActivity : ComponentActivity(), SensorEventListener {
    private val udpExec = Executors.newSingleThreadExecutor()
    private var udpSocket: DatagramSocket? = null
    private var sensorMgr: SensorManager? = null
    @Volatile private var airMouseOn = false
    @Volatile private var laserOn = false
    @Volatile private var pcHost = ""

    private fun sendUdp(msg: String) {
        val host = pcHost.ifEmpty { SyncFrameLinkService.lastPcIp }
        if (host.isEmpty()) return
        udpExec.execute {
            try {
                if (udpSocket == null) udpSocket = DatagramSocket()
                val data = msg.toByteArray(Charsets.UTF_8)
                udpSocket?.send(DatagramPacket(data, data.size, InetAddress.getByName(host), 53555))
            } catch (_: Throwable) {}
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        pcHost = SyncFrameLinkService.lastPcIp
        sensorMgr = getSystemService(Context.SENSOR_SERVICE) as? SensorManager

        setContent {
            val pCol = ThemeBridge.primaryColor.value
            val isFa = ThemeBridge.language.value != "EN"
            var airState by remember { mutableStateOf(false) }
            var laserState by remember { mutableStateOf(false) }

            Column(
                modifier = Modifier.fillMaxSize().background(Color(0xFF06080F)).statusBarsPadding().navigationBarsPadding().padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(if (isFa) "مجیک موس و لیزر (UDP 53555)" else "Magic Mouse & Laser (UDP 53555)", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f))
                    Box(modifier = Modifier.clip(RoundedCornerShape(50)).background(Color(0xFFDC2626)).clickable { finish() }.padding(horizontal = 12.dp, vertical = 6.dp)) {
                        Text(if (isFa) "بستن" else "Close", color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                    }
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    Box(
                        modifier = Modifier.weight(1f).clip(RoundedCornerShape(14.dp))
                            .background(if (airState) pCol else Color(0xFF1A1E2E))
                            .clickable {
                                airState = !airState; airMouseOn = airState
                                val gyro = sensorMgr?.getDefaultSensor(Sensor.TYPE_GYROSCOPE)
                                if (airState && gyro != null) sensorMgr?.registerListener(this@MagicInputActivity, gyro, SensorManager.SENSOR_DELAY_GAME)
                                else sensorMgr?.unregisterListener(this@MagicInputActivity)
                            }.padding(vertical = 10.dp),
                        contentAlignment = Alignment.Center
                    ) { Text(if (isFa) "ایرماوس ژیروسکوپ" else "Gyro Air Mouse", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold) }

                    Box(
                        modifier = Modifier.weight(1f).clip(RoundedCornerShape(14.dp))
                            .background(if (laserState) Color(0xFFE11D48) else Color(0xFF1A1E2E))
                            .clickable {
                                laserState = !laserState; laserOn = laserState
                                sendUdp(if (laserState) "LASER_ON" else "LASER_OFF")
                            }.padding(vertical = 10.dp),
                        contentAlignment = Alignment.Center
                    ) { Text(if (isFa) "نشانگر لیزری" else "Laser Pointer", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold) }
                }

                Box(
                    modifier = Modifier.fillMaxWidth().weight(1f).clip(RoundedCornerShape(22.dp))
                        .background(Color(0xFF101422)).border(1.dp, pCol.copy(alpha = 0.45f), RoundedCornerShape(22.dp))
                        .pointerInput(Unit) { detectTapGestures(onTap = { sendUdp("CLICK left") }, onDoubleTap = { sendUdp("DBLCLICK left") }) }
                        .pointerInput(Unit) { detectDragGestures { change, dragAmount -> change.consume(); sendUdp("MOVE ${dragAmount.x} ${dragAmount.y}") } },
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        if (isFa) "تاچ‌پد دقیق — بکش برای حرکت موس • ضربه برای کلیک\nکلیدهای ولوم = اسلاید قبلی/بعدی" else "Precision Trackpad — Drag to move • Tap to click\nVolume Keys = Prev/Next Slide",
                        color = Color(0xFF94A3B8), fontSize = 12.sp
                    )
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    Box(modifier = Modifier.weight(1f).clip(RoundedCornerShape(14.dp)).background(Color(0xFF1B2032)).clickable { sendUdp("CLICK left") }.padding(vertical = 14.dp), contentAlignment = Alignment.Center) {
                        Text(if (isFa) "کلیک چپ" else "Left Click", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                    }
                    Box(modifier = Modifier.weight(0.6f).clip(RoundedCornerShape(14.dp)).background(Color(0xFF1B2032)).clickable { sendUdp("SCROLL 2") }.padding(vertical = 14.dp), contentAlignment = Alignment.Center) {
                        Text("▲", color = pCol, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                    }
                    Box(modifier = Modifier.weight(0.6f).clip(RoundedCornerShape(14.dp)).background(Color(0xFF1B2032)).clickable { sendUdp("SCROLL -2") }.padding(vertical = 14.dp), contentAlignment = Alignment.Center) {
                        Text("▼", color = pCol, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                    }
                    Box(modifier = Modifier.weight(1f).clip(RoundedCornerShape(14.dp)).background(Color(0xFF1B2032)).clickable { sendUdp("CLICK right") }.padding(vertical = 14.dp), contentAlignment = Alignment.Center) {
                        Text(if (isFa) "کلیک راست" else "Right Click", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                    }
                }
            }
        }
    }

    override fun onSensorChanged(event: SensorEvent?) {
        if (!airMouseOn || event == null || event.sensor.type != Sensor.TYPE_GYROSCOPE) return
        val dx = -event.values[2] * 26f
        val dy = -event.values[0] * 26f
        if (kotlin.math.abs(dx) > 0.35f || kotlin.math.abs(dy) > 0.35f) sendUdp("MOVE $dx $dy")
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) {}

    override fun onKeyDown(keyCode: Int, event: KeyEvent?): Boolean {
        if (keyCode == KeyEvent.KEYCODE_VOLUME_UP) { sendUdp("SLIDE next"); return true }
        if (keyCode == KeyEvent.KEYCODE_VOLUME_DOWN) { sendUdp("SLIDE prev"); return true }
        return super.onKeyDown(keyCode, event)
    }

    override fun onDestroy() {
        sensorMgr?.unregisterListener(this)
        try { udpSocket?.close() } catch (_: Throwable) {}
        udpExec.shutdownNow()
        super.onDestroy()
    }
}
