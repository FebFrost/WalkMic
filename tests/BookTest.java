package app.walkmic.mobile;

public class BookTest {
  static void check(boolean v) {
    if (!v) throw new AssertionError();
  }

  public static void main(String[] args) {
    String a = "192.0.2.10", b = "192.0.2.20", c = "192.0.2.30";
    Computers book = new Computers("");
    book.success(a);
    book.success(a);
    check(book.list.size() == 1);
    check(book.save(a, new Computers.PC(a, "书房", "📚")));
    check(book.save(null, new Computers.PC(b, "客厅", "🛋️")));
    check(!book.save(null, new Computers.PC(b, "重复", "📚")));
    check(!book.save(b, new Computers.PC(a, "冲突", "📚")));
    for (int i = 0; i < 100; i++) {
      String target = i % 2 == 0 ? a : b;
      book.success(target);
      book = new Computers(book.encode());
      check(book.list.size() == 2 && book.list.get(0).ip.equals(target));
    }
    check(book.find(a).name.equals("书房") && book.find(b).icon.equals("🛋️"));
    check(book.save(b, new Computers.PC(c, "卧室", "💻")));
    book = new Computers(book.encode());
    check(book.find(b) == null && book.find(c).name.equals("卧室") && book.find(c).icon.equals("💻"));
    book.remove(c);
    book.remove(a);
    check(new Computers(book.encode()).list.isEmpty());
    for (String ip :
        new String[] {
          "", "192.0.2.256", "127.0.0.1", "1.2.3", "1.2.3.4.5", "255.255.255.255", "192.0.2.01"
        }) check(!Computers.valid(ip));
    System.out.println(
        "PASS migration, 100 saved selections, duplicate and invalid IP, rename, change IP/icon,"
            + " deletion");
  }
}
