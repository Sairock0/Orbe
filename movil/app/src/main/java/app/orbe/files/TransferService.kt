package app.orbe.files

import android.app.Notification
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationChannelCompat
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import app.orbe.MainActivity
import app.orbe.R
import app.orbe.inChosenLanguage
import kotlinx.coroutines.Job
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/**
 * Existe solo mientras se copia algo. Sin él, Android congela la app al apagar la pantalla y la copia se queda a medias.
 */
class TransferService : Service() {
    private val scope = MainScope()
    private var watching: Job? = null
    private var lastStart = 0
    private lateinit var texts: Context
    private val transfers get() = Transfers.of(this)

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        texts = inChosenLanguage()
        NotificationManagerCompat.from(this).createNotificationChannel(
            NotificationChannelCompat.Builder(CHANNEL, NotificationManagerCompat.IMPORTANCE_LOW).setName(texts.getString(R.string.transfers)).build(),
        )
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        lastStart = startId
        if (intent?.action == CANCEL) transfers.cancelAll()
        ServiceCompat.startForeground(this, RUNNING, progress(transfers.state.value), if (Build.VERSION.SDK_INT >= 29) ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC else 0)
        if (watching == null) watching = scope.launch {
            transfers.state.collect { list ->
                if (list.none { it.step == Step.Waiting || it.step == Step.Running }) return@collect finish(list)
                show(RUNNING, progress(list))
                delay(1000) // La notificación no necesita más, y Android castiga a quien la cambia sin parar.
            }
        }
        return START_NOT_STICKY
    }

    private fun finish(list: List<Transfer>) {
        ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE)
        if (!Transfers.watched && list.isNotEmpty()) {
            val failed = list.count { it.step == Step.Failed }
            show(FINISHED, base().setAutoCancel(true).setContentTitle(texts.getString(if (failed == 0) R.string.transfers_done else R.string.transfers_done_partly))
                .setContentText(if (failed == 0) list.first().name else texts.resources.getQuantityString(R.plurals.transfers_failed, failed, failed)).build())
        }
        stopSelf(lastStart) // Si mientras tanto se pidió otra copia, sigue vivo para atenderla.
    }

    private fun base() = NotificationCompat.Builder(this, CHANNEL).setSmallIcon(R.drawable.ic_folder).setContentIntent(
        PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE),
    )

    private fun progress(list: List<Transfer>): Notification {
        val now = list.find { it.step == Step.Running } ?: list.find { it.step == Step.Waiting }
        val cancel = PendingIntent.getService(this, 1, Intent(this, TransferService::class.java).setAction(CANCEL), PendingIntent.FLAG_IMMUTABLE)
        return base().setOngoing(true).setOnlyAlertOnce(true).addAction(0, texts.getString(R.string.cancel), cancel)
            .setContentTitle(texts.getString(if (now?.toPhone != false) R.string.copying_to_phone else R.string.copying_to_pc)).setContentText(now?.name)
            .setProgress(1000, if (now != null && now.size > 0) (now.done * 1000 / now.size).toInt() else 0, now == null || now.size <= 0).build()
    }

    private fun show(id: Int, notification: Notification) = try {
        NotificationManagerCompat.from(this).notify(id, notification)
    } catch (_: SecurityException) {
        // Desde Android 13 el permiso de avisos se puede negar: la copia sigue igual.
    }

    /** Android 15 da 6 horas al día a estos servicios y cierra la app si no paran. La copia sigue mientras el sistema la deje. */
    override fun onTimeout(startId: Int, fgsType: Int) = stopSelf()

    override fun onDestroy() = scope.cancel()

    companion object {
        private const val CHANNEL = "archivos"
        private const val CANCEL = "app.orbe.CANCELAR"
        private const val RUNNING = 1
        private const val FINISHED = 2

        /** Al volver a la app ya se ve qué se copió: el aviso sobra. */
        fun hush(context: Context) = NotificationManagerCompat.from(context).cancel(FINISHED)

        fun start(context: Context) {
            // Android 12 no deja empezar esto con la app oculta: la copia va igual mientras el sistema no la congele.
            runCatching { ContextCompat.startForegroundService(context, Intent(context, TransferService::class.java)) }
        }
    }
}
