package app.walkmic.mobile;

import android.app.*;
import android.content.*;
import android.graphics.drawable.Icon;
import android.media.*;
import android.os.*;
import java.io.*;
import java.net.*;

public class Mic extends Service {
  static volatile boolean active;

  static final class Trust {
    final String ip;
    final java.util.concurrent.CountDownLatch latch = new java.util.concurrent.CountDownLatch(1);
    volatile boolean accepted;

    Trust(String ip) {
      this.ip = ip;
    }

    synchronized void answer(boolean ok) {
      if (latch.getCount() == 0) return;
      accepted = ok;
      latch.countDown();
    }
  }

  static volatile Trust waiting;

  void prompt(String text, int attempt) {
    main.post(
        () -> {
          if (!running || generation != attempt) return;
          state = text;
          manager.notify(LIVE, notice(text, "点此打开随行麦克风", false, true));
        });
  }

  static volatile String state = "尚未连接", details = "";
  static volatile int level, gain = 9, source = 1;
  static final int LIVE = 7,
      OFFLINE = 8,
      FLAGS = PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT;
  final Object guard = new Object();
  final Handler main = new Handler(Looper.getMainLooper());
  volatile boolean running;
  volatile Socket socket;
  boolean connected, retry;
  int generation;
  Thread worker;
  PowerManager.WakeLock lock;
  NotificationManager manager;
  volatile String host;
  static volatile String discard = "", target = "", live = "";

  public IBinder onBind(Intent i) {
    return null;
  }

  public void onCreate() {
    super.onCreate();
    manager = getSystemService(NotificationManager.class);
    manager.createNotificationChannel(
        new NotificationChannel("mic", "传音", NotificationManager.IMPORTANCE_LOW));
  }

  Notification notice(String title, String body, boolean reconnect, boolean live) {
    Intent open =
        new Intent(this, Main.class)
            .setAction(Intent.ACTION_MAIN)
            .addCategory(Intent.CATEGORY_LAUNCHER)
            .addFlags(
                Intent.FLAG_ACTIVITY_CLEAR_TOP
                    | Intent.FLAG_ACTIVITY_SINGLE_TOP
                    | Intent.FLAG_ACTIVITY_NEW_TASK);
    Computers.PC pc =
        new Computers(getSharedPreferences("Main", MODE_PRIVATE).getString("pcs", "")).find(host);
    String label = pc != null && !pc.name.isEmpty() ? pc.icon + " " + pc.name : host;
    Notification.Builder b =
        new Notification.Builder(this, "mic")
            .setSmallIcon(R.drawable.note)
            .setLargeIcon(Icon.createWithResource(this, R.drawable.app))
            .setColor(0xff35ceb1)
            .setShowWhen(false)
            .setOnlyAlertOnce(true)
            .setOngoing(live)
            .setAutoCancel(!live)
            .setContentTitle(title)
            .setContentText((label == null ? "" : label + "  ·  ") + body)
            .setContentIntent(PendingIntent.getActivity(this, 0, open, FLAGS));
    if (reconnect) {
      Intent again = new Intent(this, Mic.class).setAction("retry").putExtra("host", host);
      b.addAction(
          new Notification.Action.Builder(
                  Icon.createWithResource(this, android.R.drawable.ic_popup_sync),
                  "重新连接",
                  PendingIntent.getForegroundService(this, 2, again, FLAGS))
              .build());
    }
    if (live) {
      Intent stop = new Intent(this, Mic.class).setAction("stop");
      b.addAction(
          new Notification.Action.Builder(
                  Icon.createWithResource(this, android.R.drawable.ic_menu_close_clear_cancel),
                  "停止传音",
                  PendingIntent.getService(this, 1, stop, FLAGS))
              .build());
    }
    return b.build();
  }

  void show(String text, boolean retryable, int attempt) {
    main.post(
        () -> {
          if (host.equals(discard) || !running || attempt != generation || text.equals(state))
            return;
          if (!retryable) {
            live = host;
            SharedPreferences prefs = getSharedPreferences("Main", MODE_PRIVATE);
            Computers book = new Computers(prefs.getString("pcs", ""));
            book.success(host);
            prefs.edit().putString("pcs", book.encode()).putString("host", host).apply();
          } else live = "";
          state = text;
          manager.notify(
              LIVE, notice(text, retryable ? "正在自动重试，可立即重新连接" : "点此打开随行麦克风", retryable, true));
        });
  }

  void closeAsync(Socket old) {
    if (old != null)
      new Thread(
              () -> {
                try {
                  old.close();
                } catch (IOException ignored) {
                }
              })
          .start();
  }

  public int onStartCommand(Intent i, int f, int id) {
    if (i == null || "stop".equals(i.getAction())) {
      running = false;
      stopSelf();
      return START_NOT_STICKY;
    }
    if (running) {
      synchronized (guard) {
        String next = i.getStringExtra("host");
        if ("switch".equals(i.getAction()) && Computers.valid(next) && !next.equals(host)) {
          discard = "";
          host = target = next;
          live = "";
          retry = true;
          generation++;
          Trust open = waiting;
          if (open != null) open.answer(false);
          closeAsync(socket);
          guard.notifyAll();
          state = "正在切换电脑…";
          manager.notify(LIVE, notice(state, "点此打开随行麦克风", false, true));
        } else if ("retry".equals(i.getAction()) && !connected && host.equals(next)) {
          retry = true;
          generation++;
          Trust open = waiting;
          if (open != null) open.answer(false);
          closeAsync(socket);
          guard.notifyAll();
          state = "正在重新连接…";
          manager.notify(LIVE, notice(state, "点此打开随行麦克风", false, true));
        }
      }
      return START_NOT_STICKY;
    }
    host = i.getStringExtra("host");
    if (!Computers.valid(host) || checkSelfPermission("android.permission.RECORD_AUDIO") != 0) {
      stopSelf();
      return START_NOT_STICKY;
    }
    SharedPreferences prefs = getSharedPreferences("Main", MODE_PRIVATE);
    gain = prefs.getInt("gain", 9);
    source = prefs.getInt("source", 1);
    discard = "";
    target = host;
    live = "";
    manager.cancel(OFFLINE);
    state = "正在连接电脑…";
    startForeground(LIVE, notice(state, "点此打开随行麦克风", false, true));
    lock =
        getSystemService(PowerManager.class)
            .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "WalkMic:stream");
    lock.acquire();
    active = running = true;
    worker = new Thread(this::stream, "WalkMic-stream");
    worker.start();
    return START_NOT_STICKY;
  }

  void stream() {
    long last = SystemClock.elapsedRealtime();
    boolean timeout = false;
    int serial = 0;
    String legacy = "";
    SharedPreferences reports = getSharedPreferences("diagnostics", MODE_PRIVATE);
    while (running) {
      AudioRecord rec = null;
      String destination = "", reportKey = "";
      Telemetry log = null;
      boolean pcStopped = false;
      try (Socket raw = new Socket()) {
        synchronized (guard) {
          if (!running) return;
          if (retry) {
            last = SystemClock.elapsedRealtime();
            retry = false;
          }
          serial = generation;
          destination = host;
          socket = raw;
        }
        SharedPreferences settings = getSharedPreferences("Main", MODE_PRIVATE);
        String slot = "auth." + destination, credential = settings.getString(slot, "");
        Socket s;
        try {
          if (credential.length() != 128) {
            prompt("请在电脑上点「允许」", serial);
            String key = Link.enroll(raw, destination);
            Trust ask = new Trust(destination);
            synchronized (guard) {
              if (!running || serial != generation) continue;
              waiting = ask;
            }
            try {
              prompt("请在手机上确认信任", serial);
              boolean answered = ask.latch.await(45, java.util.concurrent.TimeUnit.SECONDS);
              synchronized (guard) {
                if (!running || serial != generation) continue;
                if (!answered || !ask.accepted) throw new Link.Denied("已取消或确认超时");
                if (destination.equals(discard)) continue;
                settings.edit().putString(slot, key).apply();
                last = SystemClock.elapsedRealtime();
              }
            } finally {
              if (waiting == ask) waiting = null;
            }
            continue;
          }
          reportKey = credential.substring(0, 64);
          boolean enhanced = !legacy.equals(reportKey);
          s = Link.open(raw, destination, credential, enhanced);
          if (enhanced) {
            Telemetry current = new Telemetry();
            current.begin(s, reports.getString(reportKey, ""), reports.getInt(reportKey + ".tries", 0));
            log = current;
            // Replace only after the same pinned PC acknowledges the previous report.
            reports.edit().putString(reportKey, log.snapshot(Telemetry.ACTIVE))
                .remove(reportKey + ".tries").apply();
          }
        } catch (Link.Legacy old) {
          legacy = reportKey;
          continue;
        } catch (Link.Denied denied) {
          synchronized (guard) {
            if (serial != generation) continue;
            settings.edit().remove(slot).apply();
            state = "配对失败 · " + denied.getMessage();
            running = false;
          }
          break;
        }
        synchronized (guard) {
          if (!running) return;
          if (retry) throw new IOException();
          connected = true;
        }
        OutputStream out = s.getOutputStream();
        InputStream in = s.getInputStream();
        rec =
            new AudioRecord(
                source,
                48000,
                16,
                2,
                Math.max(15360, AudioRecord.getMinBufferSize(48000, 16, 2) * 2));
        for (AudioDeviceInfo d :
            getSystemService(AudioManager.class).getDevices(AudioManager.GET_DEVICES_INPUTS)) {
          if (d.getType() == AudioDeviceInfo.TYPE_BUILTIN_MIC) {
            rec.setPreferredDevice(d);
            break;
          }
        }
        Boost boost = new Boost();
        rec.startRecording();
        if (rec.getRecordingState() != 3) throw new IllegalStateException();
        byte[] frame = new byte[1920];
        int count = 0;
        show("已连接  ·  正在传音", false, serial);
        while (running) {
          if (log != null) log.phase = Telemetry.READ;
          long started = SystemClock.elapsedRealtime();
          int pos = 0;
          while (pos < 1920) {
            int n = rec.read(frame, pos, 1920 - pos);
            if (n <= 0) {
              if (log != null) log.readCode = n;
              throw new IllegalStateException();
            }
            pos += n;
          }
          if (log != null) {
            log.readMs = Math.max(log.readMs, (int)(SystemClock.elapsedRealtime() - started));
            log.phase = Telemetry.PROCESSING;
          }
          boost.process(frame, gain);
          level = Math.min(100, Math.max(0, (boost.send + 60) * 100 / 60));
          if (count % 5 == 0) {
            AudioDeviceInfo d = rec.getRoutedDevice();
            String route =
                d == null
                    ? "系统输入"
                    : d.getType() == AudioDeviceInfo.TYPE_BUILTIN_MIC ? "内置麦克风" : "其他输入";
            details = route + "  ·  峰值 dBFS\n原始 " + boost.raw + "     发送 " + boost.send;
          }
          synchronized (guard) {
            if (serial != generation || !running) break;
          }
          if (log == null) out.write(frame);
          else {
            log.phase = Telemetry.SEND;
            started = SystemClock.elapsedRealtime();
            log.send(out, frame);
            log.sendMs = Math.max(log.sendMs, (int)(SystemClock.elapsedRealtime() - started));
          }
          if (++count % 10 == 0) {
            if (log != null) log.phase = Telemetry.WAIT;
            started = SystemClock.elapsedRealtime();
            int reply = in.read();
            if (log != null)
              log.waitMs = Math.max(log.waitMs, (int)(SystemClock.elapsedRealtime() - started));
            if (reply == -1) throw new EOFException();
            if (reply == 3) {
              synchronized (guard) {
                if (serial != generation) break;
                pcStopped = true;
                running = false;
              }
              rec.stop();
              rec.release();
              rec = null;
              out.write(0);
              break;
            }
            if (reply != 2) throw new IOException();
            last = SystemClock.elapsedRealtime();
          }
        }
      } catch (Exception e) {
        synchronized (guard) {
          if (running && !retry && serial == generation) {
            if (log != null) log.error = Telemetry.reason(e);
            else if (!reportKey.isEmpty()) {
              String tries = reportKey + ".tries";
              reports.edit().putInt(tries, reports.getInt(tries, 0) + 1).apply();
            }
          }
          if (running && !retry)
            show(e instanceof IllegalStateException ? "麦克风不可用" : "与电脑的连接已断开", true, serial);
        }
      } finally {
        if (log != null && !destination.equals(discard)) {
          int stage = pcStopped ? Telemetry.PC : log.error != 0 ? log.phase :
              !running ? Telemetry.USER : !destination.equals(host) ? Telemetry.SWITCH : Telemetry.RETRY;
          reports.edit().putString(reportKey, log.snapshot(stage)).apply();
        }
        if (rec != null) rec.release();
        synchronized (guard) {
          connected = false;
          socket = null;
        }
        if (running) {
          level = 0;
          details = "";
        }
      }
      synchronized (guard) {
        if (!running) break;
        if (retry) continue;
        if (SystemClock.elapsedRealtime() - last >= 60000) {
          timeout = true;
          break;
        }
        try {
          guard.wait(1800);
        } catch (InterruptedException e) {
          break;
        }
      }
    }
    final boolean expired = timeout;
    final int token = serial;
    main.post(
        () -> {
          if (!active) return;
          if (expired && running && generation != token) {
            worker = new Thread(this::stream, "WalkMic-stream");
            worker.start();
            return;
          }
          if (expired && running) {
            state = "连接超时，已停止传音";
            manager.notify(OFFLINE, notice("连接已断开", "自动重试已结束，点此打开随行麦克风", true, false));
          }
          running = false;
          stopSelf();
        });
  }

  public void onDestroy() {
    running = active = false;
    Trust open = waiting;
    if (open != null) open.answer(false);
    waiting = null;
    target = live = "";
    main.removeCallbacksAndMessages(null);
    if (!state.startsWith("连接超时") && !state.startsWith("配对失败")) state = "已停止";
    level = 0;
    details = "";
    stopForeground(STOP_FOREGROUND_REMOVE);
    if (worker != null) worker.interrupt();
    closeAsync(socket);
    if (lock != null && lock.isHeld()) lock.release();
    super.onDestroy();
  }
}
