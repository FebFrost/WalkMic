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
    try (Socket raw = new Socket();
        Socket s = Link.open(raw, "127.0.0.1", saved)) {
      byte[] data = new byte[1920];
      data[0] = 42;
      for (int i = 1; i <= 50; i++) {
        s.getOutputStream().write(data);
        if (i % 10 == 0) {
          int ack = s.getInputStream().read();
          if (i == 50 && ack == 3) s.getOutputStream().write(0);
          else if (ack != 2) throw new AssertionError();
        }
      }
    }
    System.out.println(
        "PASS: denied unapproved device, approved device, rejected wrong credential, reconnected,"
            + " 50 frames, clean stop");
  }
}
