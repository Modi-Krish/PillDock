package io.github.modikrish.pilldock;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.PopupMenu;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.io.IOException;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import org.json.JSONObject;

/** Everything one sees: first the pairing, and from then on the remote control. */
public final class MainActivity extends Activity implements Remote.Watcher {
    private static final int PICK = 1, INK = 0xFFF5F6FA, QUIET = 0xFFA9AEBE, TILE = 0xFF232733, TILE_ON = 0xFF3B6EF5, GOOD = 0xFF30D158, WARN = 0xFFFFB340;
    private final Handler main = new Handler(Looper.getMainLooper()); private Remote remote; private final Runnable leave = this::hangUp;
    private FrameLayout root; private boolean open, pairing;
    private List<Uri> waiting; private String words; // what another app has shared, until there is a PC

    private void hangUp() { remote.stop(); }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); remote = Remote.of(this); root = new FrameLayout(this); root.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR, new int[] {0xFF1B2030, 0xFF0E1016})); setContentView(root);
        root.setOnApplyWindowInsetsListener((v, i) -> {
            int l, t, r, d; boolean typing;
            if (Build.VERSION.SDK_INT >= 30) { Insets n = i.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime()); l = n.left; t = n.top; r = n.right; d = n.bottom; typing = i.isVisible(WindowInsets.Type.ime()); } else { l = old(i, 0); t = old(i, 1); r = old(i, 2); d = old(i, 3); typing = d > dp(140); }
            v.setPadding(l, t, r, d); if (roomy != null) for (View x : roomy) x.setVisibility(typing ? View.GONE : View.VISIBLE); if (keyboard != null) tint(keyboard, typing ? TILE_ON : TILE); return i;
        });
        if (Build.VERSION.SDK_INT >= 30) getWindow().setDecorFitsSystemWindows(false); getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        show(); if (b == null) shared(getIntent());
    }
    @SuppressWarnings("deprecation") private static int old(WindowInsets i, int side) { return side == 0 ? i.getSystemWindowInsetLeft() : side == 1 ? i.getSystemWindowInsetTop() : side == 2 ? i.getSystemWindowInsetRight() : i.getSystemWindowInsetBottom(); }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); setIntent(i); shared(i); }
    @Override protected void onStart() { super.onStart(); open = true; main.removeCallbacks(leave); remote.watch(this); TransferService.watch(this::carried); remote.start(); changed(); carried(); if (remote.pc() == null) look(); }
    @Override protected void onStop() { super.onStop(); open = false; main.postDelayed(leave, 15000); } // choosing a file doesn't hang up

    private void show() { roomy = null; keyboard = null; root.removeAllViews(); root.addView(remote.pc() == null ? pairing() : control(), new FrameLayout.LayoutParams(-1, -1)); root.requestApplyInsets(); }

    // ---- building blocks

    private TextView text(String s, float size, int colour) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(colour); return t; }
    private static LinearLayout.LayoutParams at(int w, int h, float weight, int l, int t, int r, int b) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, h, weight); p.setMargins(l, t, r, b); return p; }
    private LinearLayout box(boolean upright) { LinearLayout l = new LinearLayout(this); l.setOrientation(upright ? LinearLayout.VERTICAL : LinearLayout.HORIZONTAL); return l; }
    private Drawable tile(int colour, float round) {
        GradientDrawable g = new GradientDrawable(); g.setColor(colour); g.setCornerRadius(dp(round)); if (colour == TILE) g.setStroke(dp(1), 0x1FFFFFFF); GradientDrawable mask = new GradientDrawable(); mask.setColor(Color.WHITE); mask.setCornerRadius(dp(round)); return new RippleDrawable(ColorStateList.valueOf(0x33FFFFFF), g, mask);
    }
    private void tint(View v, int colour) { v.setBackground(tile(colour, 16)); }
    private TextView button(String s, int colour, View.OnClickListener c) { TextView t = text(s, 15, INK); t.setGravity(Gravity.CENTER); t.setBackground(tile(colour, 16)); t.setPadding(dp(16), 0, dp(16), 0); t.setMinHeight(dp(48)); t.setClickable(true); t.setFocusable(true); if (c != null) t.setOnClickListener(c); return t; }
    private ImageButton icon(int picture, int name, View.OnClickListener c) { ImageButton i = new ImageButton(this); i.setImageResource(picture); i.setImageTintList(ColorStateList.valueOf(INK)); i.setBackground(tile(TILE, 16)); i.setContentDescription(getString(name)); i.setTooltipText(getString(name)); i.setOnClickListener(c); return i; }

    // ---- pairing

    private LinearLayout list; private EditText code, address; private TextView trouble, pair; private List<Nearby.Found> found = new ArrayList<>(); private String chosen; private boolean looking;

    private View pairing() {
        LinearLayout l = box(true); l.setPadding(dp(24), dp(32), dp(24), dp(24));
        TextView t = text(getString(R.string.pair_title), 26, INK); t.setTypeface(Typeface.DEFAULT_BOLD); l.addView(t); TextView how = text(getString(R.string.pair_how), 15, QUIET); how.setLineSpacing(0, 1.2f); l.addView(how, at(-1, -2, 0, 0, dp(10), 0, dp(22)));
        list = box(true); l.addView(list); code = field(R.string.code, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS | InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD); code.setTextSize(22); code.setLetterSpacing(.12f); l.addView(code, at(-1, dp(60), 0, 0, dp(14), 0, 0));
        address = field(R.string.address, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI); l.addView(address, at(-1, dp(54), 0, 0, dp(10), 0, 0));
        trouble = text("", 14, WARN); trouble.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); l.addView(trouble, at(-1, -2, 0, dp(4), dp(12), 0, dp(12))); pair = button(getString(R.string.pair), TILE_ON, v -> pair()); l.addView(pair, at(-1, dp(54), 0, 0, 0, 0, 0));
        code.setOnEditorActionListener((v, a, e) -> { pair(); return true; }); listed(); ScrollView s = new ScrollView(this); s.setFillViewport(true); s.addView(l); return s;
    }
    private EditText field(int hint, int type) { EditText e = new EditText(this); e.setHint(hint); e.setInputType(type); e.setTextColor(INK); e.setHintTextColor(0xFF7E8496); e.setTextSize(16); e.setSingleLine(true); e.setImeOptions(EditorInfo.IME_ACTION_GO); e.setBackground(tile(TILE, 16)); e.setPadding(dp(18), 0, dp(18), 0); return e; }

    /** Keeps looking for PCs that show a code, as long as this page is open. */
    private void look() {
        if (looking) return; looking = true;
        new Thread(() -> {
            while (open && remote.pc() == null) { List<Nearby.Found> f = remote.nearby().search(null, 1800); main.post(() -> { found = f; if (remote.pc() == null && list != null) listed(); }); try { Thread.sleep(500); } catch (InterruptedException e) { break; } }
            main.post(() -> looking = false);
        }, "Look").start();
    }
    private void listed() {
        list.removeAllViews(); boolean there = false; for (Nearby.Found f : found) there |= f.print.equals(chosen); if (!there) chosen = found.isEmpty() ? null : found.get(0).print;
        if (found.isEmpty()) { LinearLayout w = box(false); w.setGravity(Gravity.CENTER_VERTICAL); w.addView(new ProgressBar(this), at(dp(24), dp(24), 0, dp(4), 0, dp(12), 0)); w.addView(text(getString(R.string.looking), 15, QUIET)); list.addView(w, at(-1, dp(52), 0, 0, 0, 0, 0)); }
        for (Nearby.Found f : found) { boolean on = f.print.equals(chosen); TextView b = button(f.name, on ? TILE_ON : TILE, v -> { chosen = f.print; listed(); }); b.setSelected(on); list.addView(b, at(-1, dp(52), 0, 0, 0, 0, dp(8))); }
    }
    private void pair() {
        if (pairing) return; String c = Line.tidy(code.getText().toString()), typed = address.getText().toString().trim(); Nearby.Found to = null; for (Nearby.Found f : found) if (f.print.equals(chosen)) to = f;
        if (c.length() != 8) { trouble.setText(R.string.code_short); return; } if (typed.isEmpty() && to == null) { trouble.setText(R.string.no_pc); return; }
        String host = typed.isEmpty() ? to.host : typed; int port = typed.isEmpty() ? to.port : Line.PORT; pairing = true; String own = android.provider.Settings.Global.getString(getContentResolver(), android.provider.Settings.Global.DEVICE_NAME), called = own == null || own.isEmpty() ? Build.MODEL : own; pair.setText(R.string.pairing); trouble.setText("");
        new Thread(() -> {
            int wrong = 0; try { remote.remember(Line.pair(remote.nearby(), host, port, c, called)); }
            catch (Line.Refused e) { wrong = "code".equals(e.why) ? R.string.code_wrong : "closed".equals(e.why) ? R.string.code_closed : R.string.stranger; } catch (IOException | RuntimeException e) { wrong = R.string.unreachable; }
            int w = wrong; main.post(() -> { pairing = false; if (isDestroyed()) return; if (w != 0) { pair.setText(R.string.pair); trouble.setText(w); return; } hide(); show(); if (open) remote.start(); changed(); deliver(); });
        }, "Pair").start();
    }
    private void hide() { View f = getCurrentFocus(); getSystemService(InputMethodManager.class).hideSoftInputFromWindow((f == null ? root : f).getWindowToken(), 0); }

    // ---- the remote control

    private TextView name, status, hint, carry; private ProgressBar bar; private LinearLayout carrying; private Keys keys; private ImageButton keyboard; private View[] roomy; private final Set<String> held = new LinkedHashSet<>(); private final List<TextView> holders = new ArrayList<>();

    private View control() {
        LinearLayout l = box(true); l.setPadding(dp(14), dp(10), dp(14), dp(12)); held.clear(); holders.clear();
        LinearLayout top = box(false); top.setGravity(Gravity.CENTER_VERTICAL); LinearLayout who = box(true); name = text("", 20, INK); name.setTypeface(Typeface.DEFAULT_BOLD); name.setSingleLine(true); name.setEllipsize(android.text.TextUtils.TruncateAt.END); status = text("", 13, QUIET); status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); who.addView(name); who.addView(status); top.addView(who, at(0, -2, 1, dp(6), 0, dp(8), 0));
        top.addView(icon(R.drawable.ic_lock, R.string.lock, v -> { if (here()) remote.act("lock"); }), at(dp(54), dp(50), 0, 0, 0, dp(8), 0)); top.addView(icon(R.drawable.ic_more, R.string.more, this::menu), at(dp(46), dp(50), 0, 0, 0, 0, 0)); l.addView(top);

        carrying = box(false); carrying.setGravity(Gravity.CENTER_VERTICAL); LinearLayout both = box(true); carry = text("", 13, INK); carry.setSingleLine(true); carry.setEllipsize(android.text.TextUtils.TruncateAt.MIDDLE); bar = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal); both.addView(carry); both.addView(bar, at(-1, dp(14), 0, 0, 0, 0, 0)); carrying.addView(both, at(0, -2, 1, dp(6), 0, dp(10), 0));
        carrying.addView(button(getString(R.string.cancel), TILE, v -> startService(new Intent(this, TransferService.class).setAction("stop")))); carrying.setVisibility(View.GONE); l.addView(carrying, at(-1, -2, 0, 0, dp(8), 0, 0));

        FrameLayout place = new FrameLayout(this); Pad pad = new Pad(this, new Pad.Out() {
            @Override public void move(int x, int y) { remote.move(x, y); } @Override public void wheel(int x, int y) { remote.wheel(x, y); } @Override public void button(String which, boolean down) { remote.say("t", "button", "b", which, "down", down); }
        }); pad.setBackground(tile(0xFF181B25, 24)); pad.setContentDescription(getString(R.string.pad)); place.addView(pad, new FrameLayout.LayoutParams(-1, -1)); hint = text("", 14, 0xFF7E8496); hint.setGravity(Gravity.CENTER); hint.setLineSpacing(0, 1.25f); hint.setPadding(dp(20), 0, dp(20), 0); place.addView(hint, new FrameLayout.LayoutParams(-1, -1)); keys = new Keys(this, new Keys.Out() {
            @Override public void text(String s) { typed(s); } @Override public void key(String k) { press(k); }
        }); place.addView(keys, new FrameLayout.LayoutParams(1, 1)); l.addView(place, at(-1, 0, 1, 0, dp(12), 0, 0));

        LinearLayout clicks = box(false); clicks.addView(mouse("left", R.string.left), at(0, dp(54), 1, 0, 0, dp(4), 0)); clicks.addView(mouse("right", R.string.right), at(0, dp(54), 1, dp(4), 0, 0, 0)); l.addView(clicks, at(-1, -2, 0, 0, dp(8), 0, 0));

        LinearLayout row = box(false); for (String[] k : new String[][] {{"Ctrl", "+ctrl"}, {"Alt", "+alt"}, {"Shift", "+shift"}, {"Esc", "esc"}, {"Tab", "tab"}, {"Win", "win"}, {"←", "left"}, {"↑", "up"}, {"↓", "down"}, {"→", "right"}, {"Del", "delete"}, {"Enter", "enter"}, {"Home", "home"}, {"End", "end"}, {"PgUp", "pageup"}, {"PgDn", "pagedown"}, {"F5", "f5"}, {"F11", "f11"}}) {
            TextView b = button(k[0], TILE, null); b.setPadding(dp(14), 0, dp(14), 0); b.setMinWidth(dp(50)); String w = k[1]; if (w.startsWith("+")) { b.setTag(w.substring(1)); holders.add(b); } b.setOnClickListener(v -> { if (w.startsWith("+")) { String m = w.substring(1); if (!held.remove(m)) held.add(m); holding(); } else press(w); }); if (k[0].length() == 1) b.setContentDescription(w); row.addView(b, at(-2, dp(48), 0, 0, 0, dp(6), 0));
        }
        HorizontalScrollView s = new HorizontalScrollView(this); s.setHorizontalScrollBarEnabled(false); s.addView(row); l.addView(s, at(-1, -2, 0, 0, dp(8), 0, 0));

        LinearLayout media = box(false); Object[][] all = {{R.drawable.ic_previous, R.string.previous, "previous"}, {R.drawable.ic_play, R.string.play, "playpause"}, {R.drawable.ic_next, R.string.next, "next"}, {R.drawable.ic_mute, R.string.mute, "mute"}, {R.drawable.ic_softer, R.string.softer, "softer"}, {R.drawable.ic_louder, R.string.louder, "louder"}};
        for (int i = 0; i < all.length; i++) { String w = (String) all[i][2]; media.addView(icon((int) all[i][0], (int) all[i][1], v -> { if (here()) remote.act(w); }), at(0, dp(50), 1, i == 0 ? 0 : dp(3), 0, i == all.length - 1 ? 0 : dp(3), 0)); } l.addView(media, at(-1, -2, 0, 0, dp(8), 0, 0));

        LinearLayout low = box(false); keyboard = icon(R.drawable.ic_keyboard, R.string.keyboard, v -> typing()); low.addView(keyboard, at(0, dp(54), 1, 0, 0, dp(4), 0)); TextView files = button(getString(R.string.send_files), TILE, v -> choose()); low.addView(files, at(0, dp(54), 2, dp(4), 0, 0, 0)); l.addView(low, at(-1, -2, 0, 0, dp(8), 0, 0));
        roomy = new View[] {media}; return l;
    }

    @SuppressLint("ClickableViewAccessibility") private View mouse(String which, int name) {
        TextView b = button(getString(name), TILE, v -> { remote.say("t", "button", "b", which, "down", true); remote.say("t", "button", "b", which, "down", false); }); // for screen readers; fingers can also hold it
        b.setOnTouchListener((v, e) -> { int a = e.getActionMasked(); if (a == MotionEvent.ACTION_DOWN) { v.setPressed(true); v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); remote.say("t", "button", "b", which, "down", true); } else if (a == MotionEvent.ACTION_UP || a == MotionEvent.ACTION_CANCEL) { v.setPressed(false); remote.say("t", "button", "b", which, "down", false); } return true; }); return b;
    }
    private boolean here() { if (remote.state() == Remote.State.HERE) { root.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); return true; } toast(getString(R.string.not_here)); return false; }

    private void typing() { InputMethodManager m = getSystemService(InputMethodManager.class); boolean on = Build.VERSION.SDK_INT >= 30 ? root.getRootWindowInsets() != null && root.getRootWindowInsets().isVisible(WindowInsets.Type.ime()) : roomy[0].getVisibility() == View.GONE; if (on) { m.hideSoftInputFromWindow(keys.getWindowToken(), 0); return; } keys.requestFocus(); m.showSoftInput(keys, 0); }
    private void typed(String s) { if (!held.isEmpty() && s.length() == 1) { press(s.equals("\n") ? "enter" : s.toLowerCase(java.util.Locale.ROOT)); return; } remote.say("t", "text", "s", s); }
    /** Ctrl, Alt and Shift wait for the next key and then let go. */
    private void press(String k) { remote.key(k, held.toArray(new String[0])); if (!held.isEmpty()) { held.clear(); holding(); } }
    private void holding() { for (TextView b : holders) { boolean on = held.contains(String.valueOf(b.getTag())); b.setBackground(tile(on ? TILE_ON : TILE, 16)); b.setSelected(on); } }

    private void menu(View at) {
        PopupMenu m = new PopupMenu(this, at); add(m, R.string.desktop, () -> remote.key("d", "win")); add(m, R.string.switch_window, () -> remote.key("tab", "alt")); add(m, R.string.copy_to_pc, this::copy); add(m, R.string.sleep, () -> ask(R.string.sleep_sure, R.string.sleep, () -> { if (here()) remote.act("sleep"); })); add(m, R.string.forget, () -> ask(R.string.forget_sure, R.string.forget, () -> { remote.forget(); show(); look(); })); m.show();
    }
    private static void add(PopupMenu m, int name, Runnable r) { m.getMenu().add(name).setOnMenuItemClickListener(i -> { r.run(); return true; }); }
    private void ask(int text, int yes, Runnable r) { new AlertDialog.Builder(this).setMessage(getString(text, called())).setPositiveButton(yes, (d, w) -> r.run()).setNegativeButton(R.string.cancel, null).show(); }
    private void copy() { ClipData c = getSystemService(ClipboardManager.class).getPrimaryClip(); CharSequence t = c == null || c.getItemCount() == 0 ? null : c.getItemAt(0).coerceToText(this); if (t == null || t.length() == 0) toast(getString(R.string.nothing_copied)); else if (here()) remote.say("t", "copy", "s", most(t.toString())); }
    private static String most(String s) { return s.length() > 60000 ? s.substring(0, 60000) : s; }
    private String called() { Line.Pc p = remote.pc(); return p == null ? "" : p.name; }
    private void toast(String s) { Toast.makeText(this, s, Toast.LENGTH_SHORT).show(); }

    // ---- what comes from the PC

    @Override public void changed() {
        if (remote.pc() == null || status == null || name == null) return; name.setText(called()); Remote.State s = remote.state(); boolean here = s == Remote.State.HERE;
        status.setText(here ? remote.locked() ? R.string.is_locked : R.string.connected : s == Remote.State.FORGOTTEN ? R.string.forgotten : R.string.searching); status.setTextColor(here ? remote.locked() ? WARN : GOOD : s == Remote.State.FORGOTTEN ? WARN : QUIET);
        hint.setText(here ? remote.locked() ? R.string.hint_locked : R.string.hint : s == Remote.State.FORGOTTEN ? R.string.hint_forgotten : R.string.hint_searching); if (here) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    }
    @Override public void heard(JSONObject m) {
        String t = m.optString("t"); if (t.equals("offer")) { notices(); TransferService.fetch(this, m.optString("id"), m.optString("name")); return; }
        if (!t.equals("did")) return; String w = m.optString("what"); boolean well = m.optBoolean("well"); if (w.equals("copy")) toast(getString(well ? R.string.copied : R.string.didnt)); else if (w.equals("open")) toast(getString(well ? R.string.opened : R.string.didnt)); else if (!well) toast(getString(R.string.didnt));
    }
    private void carried() {
        String r = TransferService.result(); if (r != null && open) toast(r); if (carrying == null) return; String n = TransferService.now; carrying.setVisibility(n == null ? View.GONE : View.VISIBLE); if (n == null) return; carry.setText(n); int p = TransferService.percent; bar.setIndeterminate(p < 0); if (p >= 0) bar.setProgress(p);
    }

    // ---- files, and what other apps share

    private void notices() { if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED && !getPreferences(MODE_PRIVATE).getBoolean("asked", false)) { getPreferences(MODE_PRIVATE).edit().putBoolean("asked", true).apply(); requestPermissions(new String[] {Manifest.permission.POST_NOTIFICATIONS}, 2); } }
    private void choose() { startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true), PICK); }
    @Override protected void onActivityResult(int what, int result, Intent i) {
        super.onActivityResult(what, result, i); if (what != PICK || result != RESULT_OK || i == null) return; List<Uri> all = new ArrayList<>(); ClipData c = i.getClipData(); if (c != null) for (int k = 0; k < c.getItemCount(); k++) all.add(c.getItemAt(k).getUri()); else if (i.getData() != null) all.add(i.getData()); waiting = all; deliver();
    }
    @SuppressWarnings("deprecation") private void shared(Intent i) {
        String a = i == null ? null : i.getAction(); if (!Intent.ACTION_SEND.equals(a) && !Intent.ACTION_SEND_MULTIPLE.equals(a) || (i.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0) return; List<Uri> all = new ArrayList<>();
        if (Intent.ACTION_SEND.equals(a)) { Uri u = i.getParcelableExtra(Intent.EXTRA_STREAM); if (u != null) all.add(u); } else { ArrayList<Uri> many = i.getParcelableArrayListExtra(Intent.EXTRA_STREAM); if (many != null) all.addAll(many); }
        // Another app must not get at this app's own files through us.
        for (java.util.Iterator<Uri> k = all.iterator(); k.hasNext();) { Uri u = k.next(); if (u == null || !"content".equals(u.getScheme())) k.remove(); }
        waiting = all; words = all.isEmpty() ? i.getStringExtra(Intent.EXTRA_TEXT) : null; deliver();
    }
    private void deliver() {
        if (remote.pc() == null) { if (waiting != null && !waiting.isEmpty() || words != null) toast(getString(R.string.pair_first)); return; }
        if (waiting != null && !waiting.isEmpty()) { List<Uri> w = waiting; waiting = null; notices(); TransferService.send(this, w); }
        if (words == null) return; String t = words; words = null; String link = null; java.util.regex.Matcher m = android.util.Patterns.WEB_URL.matcher(t); while (m.find()) if (m.group().startsWith("http://") || m.group().startsWith("https://")) { link = m.group(); break; } String l = link;
        AlertDialog.Builder b = new AlertDialog.Builder(this).setMessage(t.length() > 300 ? t.substring(0, 300) + "…" : t).setNeutralButton(R.string.cancel, null).setPositiveButton(R.string.copy_there, (d, w) -> remote.sayLater("t", "copy", "s", most(t))); if (l != null) b.setNegativeButton(R.string.open_there, (d, w) -> remote.sayLater("t", "open", "s", l)); b.show();
    }
}
