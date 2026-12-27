package app.walkmic.mobile;

import java.util.*;

final class Computers {
  static final String[] icons = {"🖥️", "💻", "🏠", "🎮", "🎧", "🎙️", "📺", "📚", "🛋️", "🚀"};

  static class PC {
    final String ip, name, icon;

    PC(String ip, String name, String icon) {
      this.ip = ip;
      this.name = name.replaceAll("[\\p{Cntrl}]", " ").trim();
      this.icon = Arrays.asList(icons).contains(icon) ? icon : icons[0];
    }

    String label() {
      return name.isEmpty() ? "电脑 " + ip.substring(ip.lastIndexOf('.') + 1) : name;
    }
  }

  final ArrayList<PC> list = new ArrayList<>();

  static boolean valid(String ip) {
    if (ip == null) return false;
    String[] a = ip.split("\\.", -1);
    if (a.length != 4) return false;
    for (String p : a)
      if (!p.matches("0|[1-9][0-9]{0,2}") || Integer.parseInt(p) > 255) return false;
    int first = Integer.parseInt(a[0]);
    return first > 0 && first < 224 && first != 127;
  }

  Computers(String contents) {
    for (String row : contents.split("\n")) {
      String[] f = row.split("\t", -1);
      if (f.length == 3 && valid(f[0]) && find(f[0]) == null) list.add(new PC(f[0], f[1], f[2]));
    }
  }

  PC find(String ip) {
    for (PC p : list) if (p.ip.equals(ip)) return p;
    return null;
  }

  String encode() {
    StringBuilder s = new StringBuilder();
    for (PC p : list)
      s.append(p.ip).append('\t').append(p.name).append('\t').append(p.icon).append('\n');
    return s.toString();
  }

  boolean save(String old, PC p) {
    if (!valid(p.ip) || (!p.ip.equals(old) && find(p.ip) != null)) return false;
    int i = list.indexOf(find(old));
    if (i < 0) list.add(p);
    else list.set(i, p);
    return true;
  }

  void success(String ip) {
    if (!valid(ip)) return;
    PC p = find(ip);
    if (p != null) list.remove(p);
    else p = new PC(ip, "", icons[0]);
    list.add(0, p);
  }

  void remove(String ip) {
    list.remove(find(ip));
  }
}
