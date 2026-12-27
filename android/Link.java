package app.walkmic.mobile;

import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.*;
import javax.net.ssl.*;

final class Link {
  static final class Denied extends IOException {}

  interface Store {
    void save(String credential);
  }

  static SSLSocket open(Socket raw, String ip, String credential, Store store) throws Exception {
    boolean fresh = credential.matches("[0-9A-F]{16}[0-9]{8}");
    if (!fresh && !credential.matches("[0-9A-F]{128}")) throw new Denied();
    String expected = credential.substring(0, fresh ? 16 : 64);
    String[] actual = {null};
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
                if (!actual[0].startsWith(expected)) throw new CertificateException();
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
      if (actual[0] != null && !actual[0].startsWith(expected)) throw new Denied();
      throw ex;
    }
    if (actual[0] == null || !actual[0].startsWith(expected)) throw new Denied();
    OutputStream out = s.getOutputStream();
    DataInputStream in = new DataInputStream(s.getInputStream());
    if (fresh) {
      out.write(1);
      out.write(credential.substring(16).getBytes("US-ASCII"));
      if (in.read() != 7) throw new Denied();
      byte[] token = new byte[32];
      in.readFully(token);
      StringBuilder saved = new StringBuilder(actual[0]);
      for (byte b : token) saved.append(String.format(java.util.Locale.ROOT, "%02X", b & 255));
      store.save(saved.toString());
    } else {
      byte[] token = new byte[32];
      for (int j = 0; j < 32; j++)
        token[j] = (byte) Integer.parseInt(credential.substring(64 + j * 2, 66 + j * 2), 16);
      out.write(2);
      out.write(token);
    }
    int ack = in.read();
    if (ack == 0) throw new Denied();
    if (ack != 1) throw new IOException();
    return s;
  }
}
