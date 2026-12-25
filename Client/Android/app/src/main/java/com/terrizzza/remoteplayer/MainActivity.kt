package com.terrizzza.remoteplayer

import android.app.Activity
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Bundle
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout

private const val FORM = "file:///android_asset/connect.html"

/** Full-screen window around the web client that the Unity package serves, plus the motion sensors. */
class MainActivity : Activity(), SensorEventListener {
    private lateinit var web: WebView
    private val sensors by lazy { getSystemService(SensorManager::class.java) }
    private val accel = FloatArray(3)
    private val gyro = FloatArray(3)
    private val attitude = floatArrayOf(1f, 0f, 0f, 0f) // w, x, y, z

    override fun onCreate(saved: Bundle?) {
        super.onCreate(saved)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        web = WebView(this)
        web.settings.javaScriptEnabled = true
        web.settings.domStorageEnabled = true
        web.settings.mediaPlaybackRequiresUserGesture = false
        web.webViewClient = object : WebViewClient() {
            override fun onPageFinished(view: WebView, url: String) {
                if (url.startsWith("http://")) view.evaluateJavascript("if (window.RP && !sound) toggleSound()", null)
            }
            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                if (request.isForMainFrame) view.loadUrl("$FORM#error")
            }
        }
        val root = FrameLayout(this)
        root.addView(web)
        root.setOnApplyWindowInsetsListener { v, insets -> // clear of the camera and the on-screen keyboard
            val i = insets.getInsets(WindowInsets.Type.displayCutout() or WindowInsets.Type.ime())
            v.setPadding(i.left, i.top, i.right, i.bottom)
            WindowInsets.CONSUMED
        }
        setContentView(root)
        web.loadUrl(FORM)
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (!hasFocus) return
        window.insetsController?.apply {
            systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            hide(WindowInsets.Type.systemBars())
        }
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        if (web.url?.startsWith("http://") == true) web.loadUrl("$FORM#change") else finish()
    }

    override fun onResume() {
        super.onResume()
        web.onResume()
        for (type in intArrayOf(Sensor.TYPE_ACCELEROMETER, Sensor.TYPE_GYROSCOPE, Sensor.TYPE_GAME_ROTATION_VECTOR))
            sensors.getDefaultSensor(type)?.let { sensors.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
    }

    override fun onPause() {
        sensors.unregisterListener(this)
        web.onPause()
        super.onPause()
    }

    override fun onDestroy() {
        web.destroy()
        super.onDestroy()
    }

    /** Same units as the iOS app: acceleration in g with CoreMotion's sign, rotation rate in rad/s, attitude quaternion. */
    override fun onSensorChanged(e: SensorEvent) {
        when (e.sensor.type) {
            Sensor.TYPE_GYROSCOPE -> e.values.copyInto(gyro, 0, 0, 3)
            Sensor.TYPE_GAME_ROTATION_VECTOR -> SensorManager.getQuaternionFromVector(attitude, e.values)
            Sensor.TYPE_ACCELEROMETER -> { // the one every device has sets the pace
                for (i in 0..2) accel[i] = -e.values[i] / SensorManager.GRAVITY_EARTH
                if (web.url?.startsWith("http://") != true) return
                val v = (accel + gyro + floatArrayOf(attitude[1], attitude[2], attitude[3], attitude[0])).joinToString(",")
                web.evaluateJavascript("if (window.RP && state === 'playing') send({ t: 'motion', v: [$v] })", null)
            }
        }
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) {}
}
