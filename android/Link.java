package app.walkmic.mobile;

import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.*;
import javax.net.ssl.*;

final class Link {
  static final class Denied extends IOException {
    Denied() {
      super("授权已失效或电脑身份已变更，请重新连接并确认");
    }

    Denied(String message) {
      super(message);
    }
  }

  // The enrollment connection exchanges credentials only, never audio.
  static String enroll(Socket raw, String ip) throws Exception {
    String[] actual = {null};
    try (SSLSocket s = dial(raw, ip, null, actual)) {
      s.setSoTimeout(50000);
      s.getOutputStream().write(3);
      DataInputStream in = new DataInputStream(s.getInputStream());
      if (in.read() != 7) throw new Denied("电脑未允许或已超时，请检查两端版本");
      byte[] token = new byte[32];
      in.readFully(token);
      StringBuilder saved = new StringBuilder(actual[0]);
      for (byte b : token) saved.append(String.format(java.util.Locale.ROOT, "%02X", b & 255));
      return saved.toString();
    }
  }

  private static SSLSocket dial(Socket raw, String ip, String expected, String[] actual)
      throws Exception {
    raw.connect(new InetSocketAddress(ip, 38577), 3500);
    raw.setTcpNoDelay(true);
    raw.setSoTimeout(5000);
    SSLContext ctx = SSLContext.getInstance("TLS");
    ctx.init(
        null,
        new TrustManager[] {
          new X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() {
              return new X509Certificate[0];
            }

            public void checkClientTrusted(X509Certificate[] chain, String auth)
                throws CertificateException {
              throw new CertificateException();
            }

            public void checkServerTrusted(X509Certificate[] chain, String auth)
                throws CertificateException {
              try {
                StringBuilder hex = new StringBuilder();
                for (byte b : MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded()))
                  hex.append(String.format("%02X", b & 255));
                actual[0] = hex.toString();
                if (expected != null && !actual[0].equals(expected))
                  throw new CertificateException();
              } catch (Exception e) {
                throw new CertificateException(e);
              }
            }
          }
        },
        null);
    SSLSocket s = (SSLSocket) ctx.getSocketFactory().createSocket(raw, ip, 38577, true);
    try {
      s.startHandshake();
    } catch (SSLException ex) {
      if (actual[0] != null && expected != null && !actual[0].equals(expected)) throw new Denied();
      throw ex;
    }
    if (actual[0] == null || expected != null && !actual[0].equals(expected)) throw new Denied();
    return s;
  }

  static SSLSocket open(Socket raw, String ip, String credential) throws Exception {
    return open(raw, ip, credential, false);
  }

  static final class Legacy extends IOException {}

  static SSLSocket open(Socket raw, String ip, String credential, boolean diagnostics)
      throws Exception {
    if (!credential.matches("[0-9A-F]{128}")) throw new Denied();
    SSLSocket s = dial(raw, ip, credential.substring(0, 64), new String[] {null});
    OutputStream out = s.getOutputStream();
    DataInputStream in = new DataInputStream(s.getInputStream());
    byte[] token = new byte[32];
    for (int j = 0; j < 32; j++)
      token[j] = (byte) Integer.parseInt(credential.substring(64 + j * 2, 66 + j * 2), 16);
    if (diagnostics) {
      out.write(4);
      int reply = in.read();
      if (reply == 0) throw new Legacy();
      if (reply != 4) throw new IOException();
    } else out.write(2);
    out.write(token);
    int ack = in.read();
    if (ack == 0) throw new Denied();
    if (ack != 1) throw new IOException();
    return s;
  }
}
