package app.walkmic.mobile;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.os.*;
import android.view.*;
import android.widget.*;

public class Main extends Activity {
  LinearLayout box;
  TextView status, detail;
  Button mode;
  EditText ip;
  Button go;
  ProgressBar meter;
  LinearLayout rows;
  String drawn = null, pending = "";
  SharedPreferences prefs;

  Computers book() {
    return new Computers(prefs.getString("pcs", ""));
  }

  Button action(String label) {
    Button b = new Button(this);
    b.setText(label);
    b.setTextSize(14);
    b.setTextColor(0xff54e5c2);
    b.setAllCaps(false);
    b.setMinWidth(0);
    b.setMinimumWidth(0);
    b.setPadding(dp(7), 0, dp(7), 0);
    b.setBackgroundTintList(null);
    b.setBackground(round(0xff223344, 10));
    return b;
  }

  void computers() {
    String data = prefs.getString("pcs", "");
    String key = data + "|" + Mic.target + "|" + Mic.live + "|" + prefs.getString("host", "");
    if (key.equals(drawn)) return;
    drawn = key;
    rows.removeAllViews();
    for (Computers.PC p : new Computers(data).list) {
      boolean current = p.ip.equals(Mic.target);
      LinearLayout row = new LinearLayout(this);
      row.setGravity(Gravity.CENTER_VERTICAL);
      row.setPadding(dp(7), dp(6), dp(9), dp(6));
      row.setBackground(round(current ? 0xff194940 : 0xff182533, 14));
      LinearLayout.LayoutParams layout = new LinearLayout.LayoutParams(-1, -2);
      layout.bottomMargin = dp(8);
      rows.addView(row, layout);
      TextView symbol = new TextView(this);
      symbol.setTextSize(24);
      symbol.setGravity(Gravity.CENTER);
      symbol.setText(p.icon);
      row.addView(symbol, dp(48), dp(52));
      LinearLayout body = new LinearLayout(this);
      body.setOrientation(1);
      row.addView(body, new LinearLayout.LayoutParams(0, -2, 1));
      TextView name = new TextView(this);
      name.setTextColor(0xffeff6fb);
      name.setTextSize(16);
      name.setSingleLine();
      name.setEllipsize(android.text.TextUtils.TruncateAt.END);
      name.setText(p.label());
      body.addView(name);
      TextView address = new TextView(this);
      address.setTextColor(current ? 0xff67f1ce : 0xffb3c6d7);
      address.setTextSize(13);
      address.setText(p.ip + (current ? (p.ip.equals(Mic.live) ? "  ·  传音中" : "  ·  连接中") : ""));
      body.addView(address);
      Button edit = action("编辑");
      edit.setContentDescription("编辑 " + p.label());
      row.addView(edit, dp(62), dp(46));
      edit.setOnClickListener(v -> editor(p));
      row.setOnClickListener(
          v -> {
            if (!p.ip.equals(Mic.live) || !p.ip.equals(Mic.target)) {
              ip.setText(p.ip);
              connect(p.ip);
            }
          });
    }
    if (rows.getChildCount() == 0) {
      TextView empty = new TextView(this);
      empty.setText("连接成功后，电脑会自动保存在这里。");
      empty.setTextColor(0xffa4bbcd);
      empty.setPadding(0, dp(10), 0, dp(16));
      rows.addView(empty);
    }
  }

  void connect(String host) {
    if (!Computers.valid(host)) {
      ip.setError("请填写有效的 IPv4 地址");
      return;
    }
    pending = host;
    prefs.edit().putString("lastAttempt", host).apply();
    if (checkSelfPermission("android.permission.RECORD_AUDIO") != 0) {
      requestPermissions(
          Build.VERSION.SDK_INT >= 33
              ? new String[] {
                "android.permission.RECORD_AUDIO", "android.permission.POST_NOTIFICATIONS"
              }
              : new String[] {"android.permission.RECORD_AUDIO"},
          1);
      return;
    }
    if (!prefs.contains("auth." + host)) {
      EditText field = new EditText(this);
      field.setSingleLine();
      field.setHint("输入 24 位配对码");
      field.setInputType(
          android.text.InputType.TYPE_CLASS_TEXT
              | android.text.InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS
              | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
      field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
      AlertDialog dialog =
          new AlertDialog.Builder(this)
              .setTitle("配对 " + host)
              .setMessage("在电脑点击「手机配对」，输入显示的六组字符。")
              .setView(field)
              .setPositiveButton("配对", null)
              .setNegativeButton("取消", (d, w) -> restoreHost())
              .create();
      dialog.setOnCancelListener(d -> restoreHost());
      dialog.show();
      dialog
          .getButton(AlertDialog.BUTTON_POSITIVE)
          .setOnClickListener(
              v -> {
                String code =
                    field
                        .getText()
                        .toString()
                        .replaceAll("[\\s-]", "")
                        .toUpperCase(java.util.Locale.ROOT);
                if (!code.matches("[0-9A-F]{16}[0-9]{8}")) {
                  field.setError("请检查六组配对码");
                  return;
                }
                prefs.edit().putString("auth." + host, code).apply();
                dialog.dismiss();
                connect(host);
              });
      return;
    }
    Intent intent = new Intent(this, Mic.class).putExtra("host", host);
    intent.setAction(host.equals(Mic.target) ? "retry" : "switch");
    startForegroundService(intent);
  }

  void restoreHost() {
    if (Mic.active) ip.setText(Mic.target);
  }

  void writeBook(Computers b, String old, String next, boolean migrating) {
    SharedPreferences.Editor e = prefs.edit().putString("pcs", b.encode());
    if (old != null && !old.equals(next)) {
      String key = prefs.getString("auth." + old, "");
      e.remove("auth." + old);
      if (b.find(next) != null
          && b.find(old) == null
          && key.length() == 128
          && !prefs.contains("auth." + next)
          && !next.isEmpty()
          && migrating) e.putString("auth." + next, key);
    }
    if (old != null && old.equals(prefs.getString("host", ""))) e.putString("host", next);
    if (old != null && !old.equals(next) && old.equals(prefs.getString("lastAttempt", "")))
      getSystemService(NotificationManager.class).cancel(Mic.OFFLINE);
    e.apply();
    computers();
  }

  void remove(Computers.PC p) {
    String msg =
        "删除「" + p.label() + "」及其地址 " + p.ip + "？" + (p.ip.equals(Mic.target) ? "当前传音也会停止。" : "");
    new AlertDialog.Builder(this)
        .setTitle("删除电脑")
        .setMessage(msg)
        .setNegativeButton("取消", null)
        .setPositiveButton(
            "删除",
            (d, i) -> {
              boolean active = p.ip.equals(Mic.target);
              if (active) {
                Mic.discard = p.ip;
                stopService(new Intent(this, Mic.class));
              }
              Computers b = book();
              b.remove(p.ip);
              String next = b.list.isEmpty() ? "" : b.list.get(0).ip;
              writeBook(b, p.ip, next, false);
              if (p.ip.equals(ip.getText().toString())) ip.setText(next);
            })
        .show();
  }

  void editor(Computers.PC p) {
    String old = p == null ? null : p.ip;
    LinearLayout form = new LinearLayout(this);
    form.setOrientation(1);
    form.setPadding(dp(18), dp(6), dp(18), dp(4));
    ScrollView view = new ScrollView(this);
    view.addView(form);
    EditText name = new EditText(this);
    name.setHint("别名，例如书房电脑");
    name.setSingleLine();
    name.setFilters(new android.text.InputFilter[] {new android.text.InputFilter.LengthFilter(32)});
    if (p != null) name.setText(p.name);
    form.addView(name);
    EditText addr = new EditText(this);
    addr.setHint("电脑 IPv4 地址");
    addr.setSingleLine();
    addr.setInputType(17);
    if (p != null) addr.setText(p.ip);
    form.addView(addr);
    TextView caption = new TextView(this);
    caption.setText("选择图标");
    caption.setPadding(0, dp(12), 0, dp(6));
    form.addView(caption);
    String[] icon = {p == null ? Computers.icons[0] : p.icon};
    Button[] icons = new Button[Computers.icons.length];
    for (int r = 0; r < 2; r++) {
      LinearLayout line = new LinearLayout(this);
      form.addView(line);
      for (int j = 0; j < 5; j++) {
        int k = r * 5 + j;
        Button v = action(Computers.icons[k]);
        icons[k] = v;
        v.setTextSize(21);
        v.setPadding(0, 0, 0, 0);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(48), 1);
        lp.setMargins(dp(2), dp(2), dp(2), dp(2));
        line.addView(v, lp);
        v.setBackground(round(icon[0].equals(Computers.icons[k]) ? 0xff54e5c2 : 0xffe5ebee, 10));
        v.setOnClickListener(
            x -> {
              icon[0] = Computers.icons[k];
              for (Button t : icons) t.setBackground(round(t == v ? 0xff54e5c2 : 0xffe5ebee, 10));
            });
      }
    }
    AlertDialog.Builder prompt =
        new AlertDialog.Builder(this)
            .setTitle(p == null ? "添加电脑" : "编辑电脑")
            .setView(view)
            .setNegativeButton("取消", null)
            .setPositiveButton("保存", null);
    if (p != null) prompt.setNeutralButton("删除", (d, w) -> remove(p));
    AlertDialog dialog = prompt.create();
    dialog.show();
    dialog
        .getButton(AlertDialog.BUTTON_POSITIVE)
        .setOnClickListener(
            v -> {
              String next = addr.getText().toString().trim();
              if (!Computers.valid(next)) {
                addr.setError("请填写有效的 IPv4 地址");
                return;
              }
              Computers b = book();
              if (!b.save(old, new Computers.PC(next, name.getText().toString(), icon[0]))) {
                addr.setError("这个 IP 已保存，请编辑已有电脑");
                return;
              }
              boolean move = old != null && old.equals(Mic.target) && !old.equals(next);
              Runnable save =
                  () -> {
                    writeBook(b, old, next, true);
                    if ((p == null && !Mic.active) || ip.getText().toString().equals(old))
                      ip.setText(next);
                    dialog.dismiss();
                    if (move) {
                      Mic.discard = old;
                      stopService(new Intent(this, Mic.class));
                      ip.postDelayed(() -> connect(next), 250);
                    }
                  };
              if (move)
                new AlertDialog.Builder(this)
                    .setTitle("切换到新地址？")
                    .setMessage("当前传音会断开，随后连接 " + next + "。")
                    .setNegativeButton("取消", null)
                    .setPositiveButton("保存并切换", (d, w) -> save.run())
                    .show();
              else save.run();
            });
  }

  Handler handler = new Handler(Looper.getMainLooper());

  int dp(int n) {
    return (int) (n * getResources().getDisplayMetrics().density);
  }

  TextView text(String s, int size, int color) {
    TextView v = new TextView(this);
    v.setText(s);
    v.setTextSize(size);
    v.setTextColor(color);
    v.setPadding(0, dp(10), 0, dp(10));
    box.addView(v);
    return v;
  }

  Runnable refresh =
      new Runnable() {
        public void run() {
          computers();
          if (!Mic.state.contentEquals(status.getText())) status.setText(Mic.state);
          status.setTextColor(Mic.active ? 0xff54e5c2 : 0xffb3c6d7);
          if (activeUI != Mic.active) {
            activeUI = Mic.active;
            go.setBackground(round(activeUI ? 0xffffa89e : 0xff54e5c2, 14));
          }
          meter.setProgress(Mic.level);
          detail.setText(Mic.details);
          mode.setEnabled(!Mic.active);
          go.setText(Mic.active ? "停止传音" : "开始传音");
          ip.setEnabled(!Mic.active);
          handler.postDelayed(this, 150);
        }
      };

  protected void onResume() {
    super.onResume();
    refresh.run();
  }

  protected void onPause() {
    handler.removeCallbacks(refresh);
    super.onPause();
  }

  boolean activeUI = false;

  android.graphics.drawable.GradientDrawable round(int color, int radius) {
    android.graphics.drawable.GradientDrawable d = new android.graphics.drawable.GradientDrawable();
    d.setColor(color);
    d.setCornerRadius(dp(radius));
    return d;
  }

  protected void onCreate(Bundle b) {
    super.onCreate(b);
    int bg = 0xff0d1621, green = 0xff54e5c2, white = 0xffeff6fb, pale = 0xffa4bbcd;
    getWindow().setStatusBarColor(bg);
    getWindow().setNavigationBarColor(bg);
    ScrollView wrap = new ScrollView(this);
    wrap.setBackgroundColor(bg);
    box = new LinearLayout(this);
    box.setOrientation(1);
    box.setPadding(dp(22), dp(30), dp(22), dp(22));
    wrap.addView(box);
    setContentView(wrap);
    LinearLayout root = box;
    LinearLayout heading = new LinearLayout(this);
    heading.setGravity(Gravity.CENTER_VERTICAL);
    box.addView(heading);
    ImageView mark = new ImageView(this);
    mark.setImageResource(R.drawable.app);
    heading.addView(mark, dp(61), dp(61));
    box = new LinearLayout(this);
    box.setOrientation(1);
    box.setPadding(dp(15), 0, 0, 0);
    heading.addView(box);
    text("WalkMic", 27, white).setPadding(0, 0, 0, 0);
    text("随行麦克风 · 公开版", 14, pale).setPadding(0, 0, 0, 0);
    box = root;
    prefs = getPreferences(0);
    if (!prefs.contains("pcs")) {
      Computers initial = new Computers("");
      initial.success(prefs.getString("host", ""));
      prefs.edit().putString("pcs", initial.encode()).apply();
    }
    LinearLayout bar = new LinearLayout(this);
    bar.setGravity(Gravity.CENTER_VERTICAL);
    bar.setPadding(0, dp(20), 0, dp(10));
    root.addView(bar);
    TextView label = new TextView(this);
    label.setText("我的电脑");
    label.setTextColor(white);
    label.setTextSize(19);
    bar.addView(label, new LinearLayout.LayoutParams(0, -2, 1));
    Button add = action("＋ 添加");
    bar.addView(add, dp(86), dp(46));
    add.setOnClickListener(v -> editor(null));
    rows = new LinearLayout(this);
    rows.setOrientation(1);
    root.addView(rows);
    text("点电脑即可连接或切换。编辑中可改名、改地址或删除。", 13, pale).setPadding(0, dp(2), 0, dp(16));
    box = new LinearLayout(this);
    box.setOrientation(1);
    box.setBackground(round(0xff182533, 20));
    box.setPadding(dp(19), dp(14), dp(19), dp(21));
    root.addView(box, -1, -2);
    text("电脑地址", 15, pale);
    ip = new EditText(this);
    ip.setSingleLine();
    ip.setTextColor(white);
    ip.setTextSize(20);
    ip.setInputType(17);
    ip.setBackground(round(0xff223344, 12));
    ip.setPadding(dp(15), dp(13), dp(12), dp(13));
    ip.setHint("输入 IP，连接后自动保存");
    ip.setHintTextColor(pale);
    ip.setText(Mic.active ? Mic.target : prefs.getString("host", ""));
    box.addView(ip, -1, -2);
    status = text("", 17, green);
    status.setPadding(0, dp(23), 0, dp(8));
    status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
    meter = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
    meter.setMax(100);
    meter.setProgressTintList(android.content.res.ColorStateList.valueOf(green));
    meter.setProgressBackgroundTintList(android.content.res.ColorStateList.valueOf(0xff35495b));
    box.addView(meter, -1, dp(24));
    detail = text("", 14, pale);
    detail.setMinLines(2);
    Mic.gain = getPreferences(0).getInt("gain", 9);
    TextView amount = text("手机增益    +" + Mic.gain + " dB", 16, white);
    SeekBar slider = new SeekBar(this);
    slider.setMax(24);
    slider.setProgress(Mic.gain);
    slider.setProgressTintList(android.content.res.ColorStateList.valueOf(green));
    slider.setThumbTintList(android.content.res.ColorStateList.valueOf(green));
    slider.setOnSeekBarChangeListener(
        new SeekBar.OnSeekBarChangeListener() {
          public void onProgressChanged(SeekBar bar, int v, boolean from) {
            Mic.gain = v;
            amount.setText("手机增益    +" + v + " dB");
            getPreferences(0).edit().putInt("gain", v).apply();
          }

          public void onStartTrackingTouch(SeekBar b) {}

          public void onStopTrackingTouch(SeekBar b) {}
        });
    box.addView(slider, -1, dp(43));
    Mic.source = getPreferences(0).getInt("source", 1);
    mode = new Button(this);
    mode.setBackgroundTintList(null);
    mode.setBackground(round(0xff223344, 12));
    mode.setTextColor(pale);
    mode.setText(Mic.source == 1 ? "采集模式 · 标准麦克风" : "采集模式 · 语音识别");
    mode.setOnClickListener(
        v -> {
          Mic.source = Mic.source == 1 ? 6 : 1;
          getPreferences(0).edit().putInt("source", Mic.source).apply();
          mode.setText(Mic.source == 1 ? "采集模式 · 标准麦克风" : "采集模式 · 语音识别");
        });
    box.addView(mode, -1, dp(45));
    View space = new View(this);
    box.addView(space, -1, dp(18));
    go = new Button(this);
    go.setTextSize(18);
    go.setTypeface(Typeface.DEFAULT_BOLD);
    go.setTextColor(bg);
    go.setBackgroundTintList(null);
    go.setBackground(round(green, 14));
    box.addView(go, 4, new LinearLayout.LayoutParams(-1, dp(58)));
    box = root;
    text("关于传音", 16, white).setPadding(0, dp(26), 0, 0);
    text(
            "声音偏小时可提高手机增益，或停止传音后点选其他采集模式。锁屏后可继续。断线时会尝试重连约一分钟。点通知回到这里。断线时可点通知中的「重新连接」，结束时点「停止传音」。",
            14,
            pale)
        .setLineSpacing(dp(4), 1);
    go.setOnClickListener(
        v -> {
          if (Mic.active) {
            stopService(new Intent(this, Mic.class));
            return;
          }
          connect(ip.getText().toString().trim());
        });
  }

  public void onRequestPermissionsResult(int req, String[] p, int[] r) {
    super.onRequestPermissionsResult(req, p, r);
    if (req == 1 && r.length > 0 && r[0] == 0)
      connect(pending.isEmpty() ? ip.getText().toString().trim() : pending);
    else Mic.state = "请在设置中允许使用麦克风";
  }
}
