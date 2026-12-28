package app.walkmic.mobile;

import java.io.*;
import java.net.*;
import java.nio.ByteBuffer;
import java.util.UUID;

// Network byte order. Only counters and fixed diagnostic codes cross the connection.
final class Telemetry {
  static final int ACTIVE = 0, START = 1, READ = 2, SEND = 3, WAIT = 4,
      USER = 5, SWITCH = 6, PC = 7, RETRY = 8, PROCESSING = 9;
  final int id = UUID.randomUUID().hashCode() | 1;
  int phase = START, error, frames, readCode;
  int readMs, sendMs, waitMs;
  final byte[] packet = new byte[1920 + 12];
  final ByteBuffer stats = ByteBuffer.wrap(packet, 1920, 12);

  static int reason(Exception e) {
    return e instanceof SocketTimeoutException ? 1 : e instanceof EOFException ? 2 :
        e instanceof SocketException ? 3 : e instanceof SecurityException ? 4 :
        e instanceof IllegalStateException ? 5 : e instanceof IOException ? 6 : 7;
  }

  String snapshot(int stage) {
    return id + "," + System.currentTimeMillis()/1000 + "," + frames + "," + stage + ","
        + error + "," + readMs + "," + sendMs + "," + waitMs + "," + readCode;
  }

  void begin(Socket s, String previous, int retries) throws IOException {
    ByteBuffer hello = ByteBuffer.allocate(44);
    hello.putInt(id);
    String[] fields = previous.split(",");
    if (fields.length == 9) {
      try {
        for (String field : fields) hello.putInt(Integer.parseInt(field));
      } catch (NumberFormatException ignored) {
        java.util.Arrays.fill(hello.array(), 4, 40, (byte) 0);
      }
    }
    hello.putInt(40, retries);
    s.getOutputStream().write(hello.array());
    if (s.getInputStream().read() != 5) throw new EOFException();
  }

  // Append the previous interval's timing to the same TLS write as every 50th frame.
  void send(OutputStream out, byte[] frame) throws IOException {
    if (frames % 50 == 49) {
      System.arraycopy(frame, 0, packet, 0, 1920);
      stats.position(1920);
      stats.putInt(readMs).putInt(sendMs).putInt(waitMs);
      out.write(packet);
      readMs = sendMs = waitMs = 0;
    } else out.write(frame);
    frames++;
  }
}
