package app.walkmic.mobile;

final class Boost {
  double applied = 1;
  int raw = -90, send = -90;

  static int db(int v) {
    return Math.max(-90, (int) Math.round(20 * Math.log10(Math.max(1, v) / 32768.0)));
  }

  void process(byte[] frame, int gain) {
    int peak = 0;
    for (int j = 0; j < frame.length; j += 2)
      peak = Math.max(peak, Math.abs((frame[j] & 255) + (frame[j + 1] << 8)));
    double target = Math.min(Math.pow(10, gain / 20.0), 27600.0 / Math.max(1, peak));
    applied = Math.min(applied, target);
    double step = (target - applied) * .22 / (frame.length / 2);
    int out = 0;
    for (int j = 0; j < frame.length; j += 2) {
      applied += step;
      int v = (int) Math.round(((frame[j] & 255) + (frame[j + 1] << 8)) * applied);
      out = Math.max(out, Math.abs(v));
      frame[j] = (byte) v;
      frame[j + 1] = (byte) (v >> 8);
    }
    raw = Math.max(db(peak), raw - 1);
    send = Math.max(db(out), send - 1);
  }
}
