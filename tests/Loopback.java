package app.walkmic.mobile;

import java.net.*;
import java.nio.file.*;

public class Loopback {
  public static void main(String[] args) throws Exception {
    String code = new String(Files.readAllBytes(Paths.get("test-pair.txt"))).trim();
    String[] saved = {""};
    String wrong = code.substring(0, 23) + (code.endsWith("0") ? "1" : "0");
    try (Socket raw = new Socket()) {
      Link.open(raw, "127.0.0.1", wrong, v -> {});
      throw new AssertionError("Wrong code was accepted");
    } catch (Link.Denied expected) {
    }
    try (Socket raw = new Socket();
        Socket s = Link.open(raw, "127.0.0.1", code, v -> saved[0] = v)) {
      if (saved[0].length() != 128) throw new AssertionError();
    }
    try (Socket raw = new Socket()) {
      Link.open(raw, "127.0.0.1", code, v -> {});
      throw new AssertionError("Used code accepted twice");
    } catch (Link.Denied expected) {
    }
    try (Socket raw = new Socket();
        Socket s =
            Link.open(
                raw,
                "127.0.0.1",
                saved[0],
                v -> {
                  throw new AssertionError();
                })) {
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
        "PASS: rejected wrong code, paired, denied reuse, reconnected, 50 frames, clean stop");
  }
}
