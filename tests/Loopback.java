package app.walkmic.mobile;

import java.net.*;
import java.nio.file.*;

public class Loopback {
  public static void main(String[] args) throws Exception {
    String saved;
    try (Socket raw = new Socket()) {
      Link.enroll(raw, "127.0.0.1");
      throw new AssertionError("Unauthorized request accepted");
    } catch (Link.Denied expected) {
    }
    try (Socket raw = new Socket()) {
      saved = Link.enroll(raw, "127.0.0.1");
    }
    if (saved.length() != 128) throw new AssertionError();
    String wrong = saved.substring(0, 127) + (saved.endsWith("0") ? "1" : "0");
    try (Socket raw = new Socket()) {
      Link.open(raw, "127.0.0.1", wrong);
      throw new AssertionError("Wrong credential accepted");
    } catch (Link.Denied expected) {
    }
    // Legacy phone, followed by an interrupted diagnostic session and its reconnect.
    try (Socket raw = new Socket();
        Socket s = Link.open(raw, "127.0.0.1", saved)) {
      s.getOutputStream().write(new byte[1920]);
    }
    Telemetry previous = new Telemetry();
    try (Socket raw = new Socket();
        Socket s = Link.open(raw, "127.0.0.1", saved, true)) {
      previous.begin(s, "", 0);
      previous.send(s.getOutputStream(), new byte[1920]);
    }
    previous.error = Telemetry.reason(new SocketTimeoutException());
    String summary = previous.snapshot(Telemetry.WAIT);
    try (Socket raw = new Socket();
        Socket s = Link.open(raw, "127.0.0.1", saved, true)) {
      Telemetry current = new Telemetry();
      current.begin(s, summary, 3);
      current.readMs = 83;
      current.sendMs = 35;
      current.waitMs = 122;
      byte[] data = new byte[1920];
      data[0] = 42;
      for (int i = 1; i <= 50; i++) {
        current.send(s.getOutputStream(), data);
        if (i % 10 == 0) {
          int ack = s.getInputStream().read();
          if (i == 50 && ack == 3) s.getOutputStream().write(0);
          else if (ack != 2) throw new AssertionError();
        }
      }
    }
    String lines = new String(Files.readAllBytes(Paths.get("diagnostics.log")), "UTF-8");
    if (!lines.contains(String.format("[%08X] 手机补传", previous.id)) ||
        !lines.contains("阶段=等待电脑回应 异常=超时") || !lines.contains("之前连接失败次数=3") ||
        lines.contains(saved.substring(64))) throw new AssertionError("diagnostics");
    System.out.println(
        "PASS: denied unapproved device, approved device, rejected wrong credential, reconnected,"
            + " 50 frames, clean stop");
  }
}
