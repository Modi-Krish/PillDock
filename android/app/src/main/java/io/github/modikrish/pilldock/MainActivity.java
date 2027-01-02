package io.github.modikrish.pilldock;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.Dialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.content.pm.ActivityInfo;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Insets;
import android.graphics.Outline;
import android.graphics.Typeface;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.ViewOutlineProvider;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.view.animation.DecelerateInterpolator;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.PopupWindow;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import java.io.IOException;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import org.json.JSONObject;

/** Everything one sees: first the pairing, and from then on the remote control. It is laid out like PillDock on the PC: a status pill, panels and a dock. */
public final class MainActivity extends Activity implements Remote.Watcher {
    private static final int PICK = 1, RADIO = 3, SHOW = 4, PAD = 0, SCREEN = 1, SETTINGS = 2, GOOD = 0xFF30D158, WARN = 0xFFFF9F0A; private static final Typeface STRONG = Typeface.create("sans-serif-medium", Typeface.NORMAL);
    private final Handler main = new Handler(Looper.getMainLooper()); private Remote remote; private final Runnable leave = this::hangUp;
    private Scene scene; private FrameLayout root; private boolean open, pairing, typing; private int mode; private int width, height;
    private List<Uri> waiting; private String words; // what another app has shared, until there is a PC

    private void hangUp() { remote.stop(); }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); remote = Remote.of(this); root = new FrameLayout(this); root.setClipChildren(false); root.setClipToPadding(false); setContentView(root);
        root.setOnApplyWindowInsetsListener((v, i) -> {
            int l, t, r, d; boolean keys;
            if (Build.VERSION.SDK_INT >= 30) { Insets n = i.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime()); l = n.left; t = n.top; r = n.right; d = n.bottom; keys = i.isVisible(WindowInsets.Type.ime()); } else { l = old(i, 0); t = old(i, 1); r = old(i, 2); d = old(i, 3); keys = d > dp(140); }
            v.setPadding(l, t, r, d); if (typing && !keys && this.keys != null) this.keys.clearFocus(); typing = keys; roomy(); return i;
        });
        // The picture behind everything is as large as the window, and made anew only when that changes.
        root.addOnLayoutChangeListener((v, l, t, r, d, ol, ot, or, od) -> { if (r - l != width || d - t != height) { width = r - l; height = d - t; root.post(this::paint); } });
        if (Build.VERSION.SDK_INT >= 30) getWindow().setDecorFitsSystemWindows(false); else root.setSystemUiVisibility(View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION); getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE | WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN); root.setFocusableInTouchMode(true); // the keyboard comes when it is asked for, not whenever one comes back
        if (b == null) shared(getIntent());
    }
    @SuppressWarnings("deprecation") private static int old(WindowInsets i, int side) { return side == 0 ? i.getSystemWindowInsetLeft() : side == 1 ? i.getSystemWindowInsetTop() : side == 2 ? i.getSystemWindowInsetRight() : i.getSystemWindowInsetBottom(); }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); setIntent(i); shared(i); }
    @Override protected void onStart() { super.onStart(); open = true; main.removeCallbacks(leave); remote.watch(this); TransferService.watch(this::carried); MirrorService.watch(this::mirrored); remote.start(); changed(); carried(); mirrored(); if (eye != null) eye.start(); if (remote.pc() == null) look(); }
    @Override protected void onStop() { super.onStop(); open = false; if (eye != null) eye.stop(); main.postDelayed(leave, 15000); } // choosing a file doesn't hang up
    @Override public void onConfigurationChanged(Configuration c) { super.onConfigurationChanged(c); root.post(this::paint); }

    private void paint() {
        if (width <= 0 || height <= 0 || isDestroyed()) return; scene = new Scene(this, width, height); root.setBackground(scene);
        if (Build.VERSION.SDK_INT >= 30) { WindowInsetsController w = getWindow().getInsetsController(); int both = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS; if (w != null) w.setSystemBarsAppearance(scene.dark ? 0 : both, both); }
        else { int light = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR, now = root.getSystemUiVisibility(); root.setSystemUiVisibility(scene.dark ? now & ~light : now | light); }
        show();
    }
    /** The PC's screen is wide, so the phone is turned for it, and afterwards back to how it was held. */
    private boolean stood; private final Runnable free = () -> setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED);
    private void go(int where, boolean draw) {
        if (mode == where) return; if (typing) hide(); main.removeCallbacks(free);
        if (where == SCREEN) { stood = height >= width; setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE); } else if (mode == SCREEN) { setRequestedOrientation(stood ? ActivityInfo.SCREEN_ORIENTATION_PORTRAIT : ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE); main.postDelayed(free, 1500); }
        mode = where; bars(where != SCREEN); if (draw) show();
    }
    /** Only the status bar goes. Without the other one as well, Android lays a word about it over everything. */
    @SuppressWarnings("deprecation") private void bars(boolean on) {
        if (Build.VERSION.SDK_INT >= 30) { WindowInsetsController w = getWindow().getInsetsController(); if (w == null) return; w.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE); if (on) w.show(WindowInsets.Type.statusBars()); else w.hide(WindowInsets.Type.statusBars()); }
        else { int f = View.SYSTEM_UI_FLAG_FULLSCREEN, now = root.getSystemUiVisibility(); root.setSystemUiVisibility(on ? now & ~f : now | f); }
    }
    @SuppressWarnings("deprecation") @Override public void onBackPressed() { if (remote.pc() != null && mode != PAD) go(PAD, true); else super.onBackPressed(); }
    private void show() {
        if (scene == null) return; String had = code == null ? "" : code.getText().toString(); name = null; carrying = null; media = null; strip = null; moment = null; code = null; list = null; held.clear(); holders.clear(); root.removeAllViews();
        if (remote.pc() == null) go(PAD, false); eye = null; body = null; root.addView(remote.pc() == null ? pairing() : mode == SCREEN ? screen() : mode == SETTINGS ? settingsPage() : control(), new FrameLayout.LayoutParams(-1, -1)); if (code != null && !had.isEmpty()) code.setText(had); changed(); carried(); roomy(); root.requestApplyInsets();
    }

    // ---- building blocks

    private TextView text(String s, float size, int colour, boolean strong) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(colour); if (strong) t.setTypeface(STRONG); t.setIncludeFontPadding(false); return t; }
    private TextView line(TextView t) { t.setSingleLine(true); t.setEllipsize(TextUtils.TruncateAt.END); return t; }
    private static LinearLayout.LayoutParams at(int w, int h, float weight, int l, int t, int r, int b) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, h, weight); p.setMargins(l, t, r, b); return p; }
    private LinearLayout box(boolean upright) { LinearLayout l = new LinearLayout(this); l.setOrientation(upright ? LinearLayout.VERTICAL : LinearLayout.HORIZONTAL); l.setClipChildren(false); l.setClipToPadding(false); if (!upright) l.setGravity(Gravity.CENTER_VERTICAL); return l; }
    /** Glass with something in it. 0 makes a pill of it. */
    private LinearLayout glass(boolean upright, float corner) { LinearLayout l = box(upright); l.setBackground(new Glass(l, scene, corner)); return l; }
    private GradientDrawable fill(int colour, float corner) { GradientDrawable g = new GradientDrawable(); g.setColor(colour); g.setCornerRadius(dp(corner)); return g; }
    /** Something to press: lighter while a finger is on it. */
    private Drawable press(int rest, int down, float corner) { StateListDrawable s = new StateListDrawable(); s.setExitFadeDuration(220); s.addState(new int[] {android.R.attr.state_pressed}, fill(down, corner)); s.addState(new int[] {android.R.attr.state_focused}, fill(down, corner)); s.addState(new int[0], fill(rest, corner)); return s; }
    private ImageView sign(int picture, int colour) { ImageView i = new ImageView(this); i.setImageResource(picture); i.setImageTintList(ColorStateList.valueOf(colour)); i.setScaleType(ImageView.ScaleType.CENTER); return i; }
    private ImageView icon(int picture, int name, View.OnClickListener c) { ImageView i = sign(picture, scene.ink); i.setBackground(press(0, scene.tileOn, 22)); named(i, name); i.setOnClickListener(c); return i; }
    private void named(View v, int name) { v.setContentDescription(getString(name)); v.setTooltipText(getString(name)); v.setFocusable(true); }
    private TextView button(int name, boolean chief, View.OnClickListener c) { TextView t = text(getString(name), 14.5f, chief ? scene.onAccent : scene.ink, true); t.setGravity(Gravity.CENTER); t.setPadding(dp(20), 0, dp(20), 0); t.setMinHeight(dp(46)); t.setMinWidth(dp(84)); t.setBackground(press(chief ? scene.accent : scene.tile, chief ? (scene.accent & 0xFFFFFF) | 0xC8000000 : scene.tileOn, 23)); t.setFocusable(true); t.setOnClickListener(c); return t; }
    private static void round(View v, float corner) { v.setOutlineProvider(new ViewOutlineProvider() { @Override public void getOutline(View x, Outline o) { o.setRoundRect(0, 0, x.getWidth(), x.getHeight(), corner > 0 ? corner : x.getHeight() / 2f); } }); v.setClipToOutline(true); }

    // ---- a word about what has just happened, like the moments on the PC

    private View moment; private final Runnable over = this::gone;
    private void gone() { View m = moment; moment = null; if (m != null) m.animate().alpha(0).translationY(-dp(12)).setDuration(200).withEndAction(() -> root.removeView(m)); }
    private void tell(String s, boolean well) {
        if (scene == null || !open) return; main.removeCallbacks(over); if (moment != null) root.removeView(moment);
        LinearLayout g = glass(false, 0); g.setPadding(dp(12), 0, dp(20), 0); ImageView i = sign(well ? R.drawable.ic_done : R.drawable.ic_warn, well ? GOOD : WARN); g.addView(i, at(dp(24), dp(24), 0, 0, 0, dp(9), 0)); TextView t = text(s, 13.5f, scene.ink, true); t.setMaxLines(2); t.setMaxWidth(Math.min(dp(300), width - dp(110))); g.addView(t); g.setMinimumHeight(dp(48)); g.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        FrameLayout.LayoutParams p = new FrameLayout.LayoutParams(-2, dp(48), Gravity.TOP | Gravity.CENTER_HORIZONTAL); p.topMargin = dp(remote.pc() == null || mode == SCREEN ? 10 : 76); moment = g; root.addView(g, p); g.setAlpha(0); g.setTranslationY(-dp(16)); g.animate().alpha(1).translationY(0).setDuration(300).setInterpolator(new DecelerateInterpolator(2)); main.postDelayed(over, 2600);
    }

    // ---- pairing

    private LinearLayout list; private EditText code, address; private TextView trouble, pair, other; private View byWifi, byAir; private boolean air; private List<Nearby.Found> found = new ArrayList<>(); private String chosen; private boolean looking;

    private View pairing() {
        LinearLayout l = box(true); int side = Math.max(dp(18), (width - dp(440)) / 2); l.setPadding(side, dp(34), side, dp(28)); l.setGravity(Gravity.CENTER_VERTICAL);
        l.addView(text(getString(R.string.pair_title), 27, scene.ink, false), at(-1, -2, 0, dp(10), 0, dp(10), 0)); TextView how = text(getString(R.string.pair_how), 14.5f, scene.quiet, false); how.setLineSpacing(0, 1.22f); l.addView(how, at(-1, -2, 0, dp(10), dp(11), dp(10), dp(24)));
        LinearLayout g = glass(true, 30); g.setPadding(dp(14), dp(14), dp(14), dp(14)); if (Bluetooth.exists(this)) { LinearLayout ways = box(false); ways.setBackground(fill(scene.tile, 21)); ways.setPadding(dp(3), dp(3), dp(3), dp(3)); ways.addView(byWifi = way(R.string.wifi, false), at(0, dp(42), 1, 0, 0, 0, 0)); ways.addView(byAir = way(R.string.bluetooth, true), at(0, dp(42), 1, 0, 0, 0, 0)); g.addView(ways, at(-1, -2, 0, 0, 0, 0, dp(10))); } else air = false; list = box(true); g.addView(list);
        code = field(R.string.code, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS | InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD); code.setTextSize(23); code.setTypeface(Typeface.MONOSPACE); code.setLetterSpacing(.1f); g.addView(code, at(-1, dp(60), 0, 0, dp(8), 0, 0));
        address = field(R.string.address, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI); address.setVisibility(View.GONE); g.addView(address, at(-1, dp(52), 0, 0, dp(8), 0, 0));
        trouble = text("", 13.5f, scene.ink, false); trouble.setLineSpacing(0, 1.15f); trouble.setVisibility(View.GONE); trouble.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); g.addView(trouble, at(-1, -2, 0, dp(10), dp(14), dp(10), dp(2)));
        LinearLayout low = box(false); other = text(getString(R.string.by_address), 13, scene.quiet, false); other.setGravity(Gravity.CENTER_VERTICAL); other.setPadding(dp(10), 0, dp(10), 0); other.setBackground(press(0, scene.tile, 23)); other.setFocusable(true); other.setOnClickListener(v -> { other.setVisibility(View.INVISIBLE); address.setVisibility(View.VISIBLE); address.requestFocus(); }); low.addView(other, at(0, dp(46), 1, 0, 0, dp(8), 0)); pair = button(R.string.pair, true, v -> pair()); low.addView(pair, at(-2, dp(46), 0, 0, 0, 0, 0)); g.addView(low, at(-1, -2, 0, 0, dp(14), 0, 0)); l.addView(g);
        code.setOnEditorActionListener((v, a, e) -> { pair(); return true; }); listed(); ScrollView s = new ScrollView(this); s.setFillViewport(true); s.setClipChildren(false); s.setClipToPadding(false); s.setVerticalScrollBarEnabled(false); s.addView(l); return s;
    }
    /** Which way the PC is reached, as the two halves of one pill. */
    private TextView way(int name, boolean radio) { TextView t = text(getString(name), 13.5f, scene.ink, true); t.setGravity(Gravity.CENTER); t.setFocusable(true); t.setOnClickListener(v -> { air = radio; chosen = null; found = new ArrayList<>(); say(""); listed(); if (radio && !Bluetooth.allowed(this)) askRadio(); }); return t; }
    private void askRadio() { if (Build.VERSION.SDK_INT >= 31) requestPermissions(new String[] {Manifest.permission.BLUETOOTH_CONNECT}, RADIO); }
    @Override public void onRequestPermissionsResult(int what, String[] names, int[] given) {
        super.onRequestPermissionsResult(what, names, given); if (what != RADIO) return; boolean yes = Bluetooth.allowed(this); if (remote.pc() == null) { if (list != null) listed(); } else if (yes) radioToo();
        // After two times no, Android doesn't ask any more and answers at once.
        if (!yes && Build.VERSION.SDK_INT >= 31 && !shouldShowRequestPermissionRationale(Manifest.permission.BLUETOOTH_CONNECT)) try { startActivity(new Intent(android.provider.Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null))); } catch (android.content.ActivityNotFoundException ignored) { }
    }
    private void settings() { try { startActivity(new Intent(android.provider.Settings.ACTION_BLUETOOTH_SETTINGS)); } catch (android.content.ActivityNotFoundException ignored) { } }
    /** A line that says what is missing, and what gets one there. */
    private void missing(int what, int does, Runnable r) { TextView t = text(getString(what), 14, scene.ink, false); t.setLineSpacing(0, 1.2f); list.addView(t, at(-1, -2, 0, dp(10), dp(6), dp(10), dp(12))); list.addView(button(does, false, v -> r.run()), at(-2, dp(46), 0, dp(4), 0, 0, dp(6))); }
    private EditText field(int hint, int type) { EditText e = new EditText(this); e.setHint(hint); e.setInputType(type); e.setTextColor(scene.ink); e.setHintTextColor(scene.quiet); e.setTextSize(15.5f); e.setSingleLine(true); e.setImeOptions(EditorInfo.IME_ACTION_GO | EditorInfo.IME_FLAG_NO_EXTRACT_UI); e.setBackground(fill(scene.track, 18)); e.setPadding(dp(18), 0, dp(18), 0); return e; }
    private void say(String s) { trouble.setText(s); trouble.setVisibility(s.isEmpty() ? View.GONE : View.VISIBLE); }

    /** Keeps looking for PCs that show a code, as long as this page is open. */
    private void look() {
        if (looking) return; looking = true;
        new Thread(() -> {
            while (open && remote.pc() == null) { boolean a = air; List<Nearby.Found> f = a ? Bluetooth.computers(this) : remote.nearby().search(null, 1800); main.post(() -> { if (a != air) return; found = a ? f : merged(f); if (remote.pc() == null && list != null) listed(); }); try { Thread.sleep(air ? 1500 : 500); } catch (InterruptedException e) { break; } }
            main.post(() -> looking = false);
        }, "Look").start();
    }
    /** In a poor Wi-Fi an answer gets lost now and then. A PC stays in the list for a few seconds without one. */
    private List<Nearby.Found> merged(List<Nearby.Found> now) {
        List<Nearby.Found> all = new ArrayList<>(now); long old = android.os.SystemClock.elapsedRealtime() - 9000; for (Nearby.Found f : found) { boolean here = f.seen < old; for (Nearby.Found n : now) here |= n.print.equals(f.print); if (!here) all.add(f); } all.sort((a, b) -> a.name.compareTo(b.name)); return all;
    }
    private void listed() {
        list.removeAllViews(); boolean there = false; for (Nearby.Found f : found) there |= f.print.equals(chosen); if (!there) chosen = found.isEmpty() ? null : found.get(0).print;
        if (byWifi != null) { byWifi.setBackground(press(air ? 0 : scene.tileOn, scene.tileOn, 18)); byAir.setBackground(press(air ? scene.tileOn : 0, scene.tileOn, 18)); byWifi.setSelected(!air); byAir.setSelected(air); } other.setVisibility(air || address.getVisibility() == View.VISIBLE ? View.INVISIBLE : View.VISIBLE); if (air) address.setVisibility(View.GONE);
        if (air && found.isEmpty()) { if (!Bluetooth.allowed(this)) missing(R.string.air_ask, R.string.air_allow, this::askRadio); else if (!Bluetooth.on(this)) missing(R.string.air_off, R.string.air_settings, this::settings); else missing(R.string.air_none, R.string.air_settings, this::settings); }
        else if (found.isEmpty()) { LinearLayout w = box(false); w.setPadding(dp(17), 0, dp(14), 0); w.addView(new Ring(this, scene), at(dp(22), dp(22), 0, 0, 0, dp(16), 0)); w.addView(text(getString(R.string.looking), 14.5f, scene.ink, true)); list.addView(w, at(-1, dp(56), 0, 0, 0, 0, 0)); }
        // As the tiles of the quick settings: the round sign is lit on the one that is chosen.
        for (Nearby.Found f : found) {
            boolean on = f.print.equals(chosen); LinearLayout t = box(false); t.setPadding(dp(9), 0, dp(18), 0); t.setBackground(press(scene.tile, scene.tileOn, 28)); ImageView i = sign(R.drawable.ic_laptop, on ? scene.onAccent : scene.ink); i.setBackground(fill(on ? scene.accent : scene.track, 20)); t.addView(i, at(dp(40), dp(40), 0, 0, 0, dp(12), 0));
            LinearLayout both = box(true); both.addView(line(text(f.name, 14.5f, scene.ink, true))); both.addView(text(getString(air ? R.string.air_known : R.string.shows_code), 12.5f, scene.quiet, false), at(-2, -2, 0, 0, dp(3), 0, 0)); t.addView(both, at(0, -2, 1, 0, 0, 0, 0)); t.setSelected(on); t.setFocusable(true); t.setOnClickListener(v -> { chosen = f.print; listed(); }); list.addView(t, at(-1, dp(58), 0, 0, 0, 0, dp(6)));
        }
    }
    private void pair() {
        if (pairing) return; String c = Line.tidy(code.getText().toString()), typed = air ? "" : address.getText().toString().trim(); Nearby.Found to = null; for (Nearby.Found f : found) if (f.print.equals(chosen)) to = f;
        if (c.length() != 8) { say(getString(R.string.code_short)); return; } if (typed.isEmpty() && to == null) { if (!air) say(getString(R.string.no_pc)); return; }
        String bt = air ? to.bt : null, host = bt != null ? "" : typed.isEmpty() ? to.host : typed; int port = bt != null || !typed.isEmpty() ? Line.PORT : to.port; pairing = true; String own = android.provider.Settings.Global.getString(getContentResolver(), android.provider.Settings.Global.DEVICE_NAME), called = own == null || own.isEmpty() ? Build.MODEL : own; pair.setText(R.string.pairing); say("");
        new Thread(() -> {
            int wrong = 0; try { Line.Pc p = Line.pair(bt != null ? remote.nearby().radio(bt, false) : remote.nearby(), host, port, c, called); if (bt != null) p.bt = bt; remote.remember(p); }
            catch (Line.Refused e) { wrong = "code".equals(e.why) ? R.string.code_wrong : "closed".equals(e.why) ? R.string.code_closed : R.string.stranger; } catch (IOException | RuntimeException e) { wrong = bt != null ? R.string.air_unreachable : R.string.unreachable; }
            int w = wrong; main.post(() -> { pairing = false; if (isDestroyed()) return; if (w != 0) { pair.setText(R.string.pair); say(getString(w)); return; } hide(); show(); if (open) remote.start(); changed(); deliver(); });
        }, "Pair").start();
    }
    private void hide() { View f = getCurrentFocus(); getSystemService(InputMethodManager.class).hideSoftInputFromWindow((f == null ? root : f).getWindowToken(), 0); }

    // ---- the remote control

    private TextView name, status, hint, carry, song, by; private View dot, strip, media, dock, clicks, lit; private Ring ring; private LinearLayout carrying; private Keys keys; private ImageView play, sound; private Slide volume; private boolean sliding;
    private final Set<String> held = new LinkedHashSet<>(); private final List<TextView> holders = new ArrayList<>();

    private View control() {
        boolean wide = width > height; LinearLayout l = box(!wide); l.setPadding(dp(14), dp(8), dp(14), dp(12)); l.setGravity(Gravity.NO_GRAVITY); LinearLayout column = wide ? box(true) : l; View pad = touchpad();
        if (wide) l.addView(pad, at(0, -1, 1.5f, 0, 0, dp(14), 0));
        column.addView(pill(), at(-1, dp(54), 0, 0, 0, 0, 0)); column.addView(carrying(), at(-2, dp(44), 0, 0, dp(10), 0, 0)); if (!wide) column.addView(pad, at(-1, 0, 1, 0, dp(12), 0, 0)); else column.addView(new View(this), at(1, 0, 1, 0, 0, 0, 0));
        column.addView(strip(), at(-1, dp(52), 0, 0, dp(10), 0, 0)); column.addView(music(), at(-1, -2, 0, 0, dp(12), 0, 0)); LinearLayout.LayoutParams p = at(-2, dp(70), 0, 0, dp(14), 0, dp(2)); p.gravity = Gravity.CENTER_HORIZONTAL; column.addView(dock(), p); if (wide) l.addView(column, at(0, -1, 1, 0, 0, 0, 0)); return l;
    }

    private View pill() {
        LinearLayout g = glass(false, 0); g.setPadding(dp(20), 0, dp(6), 0); dot = new View(this); g.addView(dot, at(dp(8), dp(8), 0, 0, 0, dp(11), 0)); name = line(text("", 15, scene.ink, true)); g.addView(name, at(-2, -2, 0, 0, 0, dp(9), 0)); name.setMaxWidth(dp(170));
        status = line(text("", 13.5f, scene.quiet, false)); status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); g.addView(status, at(0, -2, 1, 0, 0, dp(4), 0)); g.addView(icon(R.drawable.ic_lock, R.string.lock, v -> { if (here()) remote.act("lock"); }), at(dp(48), dp(44), 0, 0, 0, 0, 0)); g.addView(icon(R.drawable.ic_more, R.string.more, this::menu), at(dp(46), dp(44), 0, 0, 0, 0, 0)); return g;
    }

    private View carrying() {
        carrying = glass(false, 0); carrying.setPadding(dp(13), 0, dp(4), 0); ring = new Ring(this, scene); carrying.addView(ring, at(dp(20), dp(20), 0, 0, 0, dp(11), 0)); carry = text("", 13, scene.ink, true); carry.setSingleLine(true); carry.setEllipsize(TextUtils.TruncateAt.MIDDLE); carry.setMaxWidth(dp(230)); carrying.addView(carry);
        carrying.addView(icon(R.drawable.ic_close, R.string.cancel, v -> startService(new Intent(this, TransferService.class).setAction("stop"))), at(dp(40), dp(40), 0, dp(6), 0, 0, 0)); carrying.setVisibility(View.GONE); return carrying;
    }

    /** One sheet of glass, with the two buttons at its lower edge, as on a laptop. */
    private View touchpad() {
        LinearLayout g = glass(true, 30), in = box(true); round(in, dp(30)); g.addView(in, at(-1, -1, 0, 0, 0, 0, 0)); FrameLayout place = new FrameLayout(this);
        Pad pad = new Pad(this, new Pad.Out() {
            @Override public void move(int x, int y) { remote.move(x, y); } @Override public void wheel(int x, int y) { remote.wheel(x, y); } @Override public void button(String which, boolean down) { remote.say("t", "button", "b", which, "down", down); }
        }); pad.setContentDescription(getString(R.string.pad)); place.addView(pad, new FrameLayout.LayoutParams(-1, -1));
        hint = text("", 13, scene.quiet, false); hint.setGravity(Gravity.CENTER); hint.setPadding(dp(24), 0, dp(24), dp(18)); place.addView(hint, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM));
        keys = new Keys(this, new Keys.Out() { @Override public void text(String s) { typed(s); } @Override public void key(String k) { press(k); } }); place.addView(keys, new FrameLayout.LayoutParams(1, 1)); in.addView(place, at(-1, 0, 1, 0, 0, 0, 0));
        LinearLayout both = box(true); View edge = new View(this); edge.setBackground(new ColorDrawable(scene.line)); both.addView(edge, at(-1, Math.max(1, dp(.7f)), 0, 0, 0, 0, 0)); LinearLayout row = box(false); View between = new View(this); between.setBackground(new ColorDrawable(scene.line)); row.addView(mouse("left", R.string.left), at(0, -1, 1, 0, 0, 0, 0)); row.addView(between, at(Math.max(1, dp(.7f)), -1, 0, 0, dp(14), 0, dp(14))); row.addView(mouse("right", R.string.right), at(0, -1, 1, 0, 0, 0, 0)); both.addView(row, at(-1, dp(58), 0, 0, 0, 0, 0)); clicks = both; in.addView(both); return g;
    }
    @SuppressLint("ClickableViewAccessibility") private View mouse(String which, int name) {
        TextView b = text(getString(name), 13, scene.quiet, false); b.setGravity(Gravity.CENTER); b.setBackground(press(0, scene.tileOn, 0)); b.setFocusable(true); b.setOnClickListener(v -> { remote.say("t", "button", "b", which, "down", true); remote.say("t", "button", "b", which, "down", false); }); // for screen readers; fingers can also hold it
        b.setOnTouchListener((v, e) -> { int a = e.getActionMasked(); if (a == MotionEvent.ACTION_DOWN) { v.setPressed(true); v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); remote.say("t", "button", "b", which, "down", true); } else if (a == MotionEvent.ACTION_UP || a == MotionEvent.ACTION_CANCEL) { v.setPressed(false); remote.say("t", "button", "b", which, "down", false); } return true; }); return b;
    }

    /** The keys a phone doesn't have. They are there while one types. */
    private View strip() {
        LinearLayout g = glass(false, 0); FrameLayout in = new FrameLayout(this); round(in, 0); g.addView(in, at(-1, -1, 0, 0, 0, 0, 0)); LinearLayout row = box(false); row.setPadding(dp(8), 0, dp(8), 0);
        for (String[] k : new String[][] {{"Ctrl", "+ctrl"}, {"Alt", "+alt"}, {"Shift", "+shift"}, {"Esc", "esc"}, {"Tab", "tab"}, {"Win", "win"}, {"←", "left"}, {"↑", "up"}, {"↓", "down"}, {"→", "right"}, {"Del", "delete"}, {"Enter", "enter"}, {"Home", "home"}, {"End", "end"}, {"PgUp", "pageup"}, {"PgDn", "pagedown"}, {"F5", "f5"}, {"F11", "f11"}}) {
            TextView b = text(k[0], 14, scene.ink, true); b.setGravity(Gravity.CENTER); b.setPadding(dp(13), 0, dp(13), 0); b.setMinWidth(dp(44)); b.setBackground(press(0, scene.tileOn, 19)); b.setFocusable(true); String w = k[1]; boolean holds = w.startsWith("+"); if (holds) { b.setTag(w.substring(1)); holders.add(b); }
            b.setOnClickListener(v -> { if (!holds) { press(w); return; } String m = w.substring(1); if (!held.remove(m)) held.add(m); holding(); }); if (k[0].length() == 1) b.setContentDescription(w); row.addView(b, at(-2, dp(40), 0, 0, 0, 0, 0));
        }
        HorizontalScrollView s = new HorizontalScrollView(this); s.setHorizontalScrollBarEnabled(false); s.addView(row, new FrameLayout.LayoutParams(-2, -1)); in.addView(s, new FrameLayout.LayoutParams(-1, -1)); g.setVisibility(View.GONE); return strip = g;
    }

    private View music() {
        LinearLayout g = glass(true, 30); g.setPadding(dp(20), dp(14), dp(14), dp(8)); LinearLayout top = box(false), words = box(true); song = line(text("", 15, scene.ink, true)); by = line(text("", 13, scene.quiet, false)); words.addView(song); words.addView(by, at(-1, -2, 0, 0, dp(4), 0, 0)); top.addView(words, at(0, -2, 1, 0, 0, dp(8), 0));
        top.addView(icon(R.drawable.ic_previous, R.string.previous, v -> act("previous")), at(dp(44), dp(44), 0, 0, 0, dp(2), 0)); play = sign(R.drawable.ic_play, scene.dark ? 0xFF101218 : 0xFFFFFFFF); play.setBackground(press(scene.dark ? 0xFFFFFFFF : 0xFF1B1D22, scene.dark ? 0xC8FFFFFF : 0xC81B1D22, 22)); named(play, R.string.play); play.setOnClickListener(v -> act("playpause")); top.addView(play, at(dp(44), dp(44), 0, 0, 0, dp(2), 0)); top.addView(icon(R.drawable.ic_next, R.string.next, v -> act("next")), at(dp(44), dp(44), 0, 0, 0, 0, 0)); g.addView(top);
        LinearLayout low = box(false); sound = icon(R.drawable.ic_sound, R.string.mute, v -> act("mute")); low.addView(sound, at(dp(40), dp(44), 0, -dp(9), 0, dp(7), 0)); volume = new Slide(this, scene); volume.setContentDescription(getString(R.string.volume));
        volume.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar s, int v, boolean hand) { if (hand) remote.volume(v); } @Override public void onStartTrackingTouch(SeekBar s) { sliding = true; } @Override public void onStopTrackingTouch(SeekBar s) { sliding = false; }
        }); low.addView(volume, at(0, dp(44), 1, 0, 0, dp(6), 0)); g.addView(low, at(-1, -2, 0, 0, dp(6), 0, 0)); return media = g;
    }
    private void act(String what) { if (here()) remote.act(what); }

    private View dock() {
        LinearLayout g = glass(false, 0); g.setPadding(dp(12), 0, dp(12), 0); g.addView(app(R.drawable.ic_keyboard, R.string.keyboard, R.string.label_keyboard, v -> typing())); g.addView(app(R.drawable.ic_desktop, R.string.screen, R.string.label_screen, v -> { if (here()) go(SCREEN, true); })); g.addView(app(R.drawable.ic_send, R.string.send_files, R.string.label_send, v -> choose()));
        g.addView(app(R.drawable.ic_copy, R.string.copy_to_pc, R.string.label_copy, v -> copy())); g.addView(app(R.drawable.ic_settings, R.string.settings, R.string.label_settings, v -> { if (here()) go(SETTINGS, true); })); return dock = g;
    }
    private View app(int picture, int name, int label, View.OnClickListener c) {
        LinearLayout a = box(true); a.setGravity(Gravity.CENTER); a.setBackground(press(0, scene.tileOn, 20)); named(a, name); a.setOnClickListener(c); ImageView i = sign(picture, scene.ink); i.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO); a.addView(i, at(dp(28), dp(28), 0, 0, 0, 0, 0)); TextView t = line(text(getString(label), 10.5f, scene.quiet, false)); t.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO); a.addView(t, at(-2, -2, 0, 0, dp(3), 0, 0)); a.setLayoutParams(at(Math.min(dp(66), ((width > height ? width * 2 / 5 : width) - dp(56)) / 5), dp(56), 0, 0, 0, 0, 0)); return a;
    }

    /** While one types there is only room for the pad and the keys. */
    private void roomy() { if (strip != null && eye != null) { boolean was = strip.getVisibility() == View.VISIBLE; strip.setVisibility(typing ? View.VISIBLE : View.GONE); FrameLayout.LayoutParams p = (FrameLayout.LayoutParams) eye.getLayoutParams(); p.bottomMargin = typing ? dp(64) : 0; eye.setLayoutParams(p); if (was != typing) eye.near(typing); } if (media == null) return; boolean low = height < dp(520); strip.setVisibility(typing ? View.VISIBLE : View.GONE); media.setVisibility(typing || low && width <= height ? View.GONE : View.VISIBLE); dock.setVisibility(typing ? View.GONE : View.VISIBLE); }

    private boolean here() { if (remote.state() == Remote.State.HERE) { root.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); return true; } tell(getString(R.string.not_here), false); return false; }
    private void typing() { if (!here()) return; keys.requestFocus(); getSystemService(InputMethodManager.class).showSoftInput(keys, 0); }
    private void typed(String s) { if (!held.isEmpty() && s.length() == 1) { press(s.equals("\n") ? "enter" : s.toLowerCase(java.util.Locale.ROOT)); return; } remote.say("t", "text", "s", s); }
    /** Ctrl, Alt and Shift wait for the next key and then let go. */
    private void press(String k) { remote.key(k, held.toArray(new String[0])); if (!held.isEmpty()) { held.clear(); holding(); } }
    private void holding() { for (TextView b : holders) { boolean on = held.contains(String.valueOf(b.getTag())); b.setBackground(press(on ? scene.accent : 0, on ? scene.accent : scene.tileOn, 19)); b.setTextColor(on ? scene.onAccent : scene.ink); b.setSelected(on); } }

    // ---- menu and questions. They lie over everything, so they are nearly solid, as on the PC

    private Drawable solid(float corner) { GradientDrawable g = fill(scene.dark ? 0xF422242B : 0xF8F8F9FC, corner); g.setStroke(Math.max(1, dp(.7f)), scene.dark ? 0x2EFFFFFF : 0x1C000000); return g; }
    private void menu(View at) {
        LinearLayout l = box(true); ScrollView all = new ScrollView(this); all.setPadding(dp(6), dp(6), dp(6), dp(6)); all.setBackground(solid(20)); all.addView(l); PopupWindow w = new PopupWindow(all, dp(246), -2, true); w.setElevation(dp(14)); w.setOutsideTouchable(true); boolean on = MirrorService.on;
        item(l, w, R.drawable.ic_windows, R.string.switch_window, () -> { if (here()) remote.key("tab", "alt"); }); item(l, w, R.drawable.ic_desktop, R.string.desktop, () -> { if (here()) remote.key("d", "win"); }); item(l, w, R.drawable.ic_phone, on ? R.string.show_stop : R.string.show_phone, () -> { if (MirrorService.on) MirrorService.stop(this); else showPhone(); });
        if (Bluetooth.exists(this) && !remote.pc().bt.isEmpty() && !Bluetooth.paired(this, remote.pc().bt)) item(l, w, R.drawable.ic_bluetooth, R.string.air_too, this::radioToo); gap(l);
        item(l, w, R.drawable.ic_moon, R.string.sleep, () -> ask(getString(R.string.sleep_sure, called()), R.string.sleep, () -> act("sleep"), 0, null)); item(l, w, R.drawable.ic_restart, R.string.restart, () -> ask(getString(R.string.restart_sure, called()), R.string.restart, () -> act("restart"), 0, null)); item(l, w, R.drawable.ic_power, R.string.shutdown, () -> ask(getString(R.string.shutdown_sure, called()), R.string.shutdown, () -> act("shutdown"), 0, null)); gap(l);
        item(l, w, R.drawable.ic_unlink, R.string.forget, () -> ask(getString(R.string.forget_sure, called()), R.string.forget, () -> { MirrorService.stop(this); remote.forget(); show(); look(); }, 0, null)); w.showAsDropDown(at, at.getWidth() - dp(246), dp(10));
    }
    private void item(LinearLayout l, PopupWindow w, int picture, int name, Runnable r) { l.addView(row(picture, name, () -> { w.dismiss(); r.run(); })); }
    private void gap(LinearLayout l) { View v = new View(this); v.setBackground(new ColorDrawable(scene.line)); l.addView(v, at(-1, Math.max(1, dp(.7f)), 0, dp(12), dp(5), dp(12), dp(5))); }
    private void radioToo() { Line.Pc p = remote.pc(); if (p == null) return; if (!Bluetooth.allowed(this)) askRadio(); else if (Bluetooth.paired(this, p.bt)) tell(getString(R.string.air_ready), true); else ask(getString(Bluetooth.on(this) ? R.string.air_once : R.string.air_off, p.name), R.string.air_settings, this::settings, 0, null); }
    private View row(int picture, int name, Runnable r) { LinearLayout l = box(false); l.setPadding(dp(12), 0, dp(14), 0); l.setBackground(press(0, scene.tileOn, 14)); l.addView(sign(picture, scene.ink), at(dp(24), dp(24), 0, 0, 0, dp(12), 0)); l.addView(line(text(getString(name), 14.5f, scene.ink, false))); l.setFocusable(true); l.setOnClickListener(v -> r.run()); l.setLayoutParams(at(-1, dp(48), 0, 0, 0, 0, 0)); return l; }
    private void ask(String what, int yes, Runnable r, int also, Runnable s) {
        Dialog d = new Dialog(this, R.style.Sheet); LinearLayout l = box(true); l.setBackground(solid(28)); l.setPadding(dp(22), dp(22), dp(16), dp(16)); TextView t = text(what, 15.5f, scene.ink, false); t.setLineSpacing(0, 1.2f); t.setMaxLines(8); t.setEllipsize(TextUtils.TruncateAt.END); l.addView(t, at(-1, -2, 0, 0, 0, dp(6), dp(22)));
        LinearLayout b = box(false); b.setGravity(Gravity.END); if (s == null) b.addView(button(R.string.cancel, false, v -> d.dismiss())); else b.addView(button(also, false, v -> { d.dismiss(); s.run(); })); b.addView(button(yes, true, v -> { d.dismiss(); r.run(); }), at(-2, -2, 0, dp(8), 0, 0, 0)); l.addView(b); d.setContentView(l, new ViewGroup.LayoutParams(Math.min(width - dp(44), dp(400)), -2)); d.show();
    }
    private void copy() { if (!here()) return; ClipData c = getSystemService(ClipboardManager.class).getPrimaryClip(); CharSequence t = c == null || c.getItemCount() == 0 ? null : c.getItemAt(0).coerceToText(this); if (t == null || t.length() == 0) tell(getString(R.string.nothing_copied), false); else remote.say("t", "copy", "s", most(t.toString())); }
    private static String most(String s) { return s.length() > 60000 ? s.substring(0, 60000) : s; }
    private String called() { Line.Pc p = remote.pc(); return p == null ? "" : p.name; }

    // ---- the PC's screen on the phone

    private ScreenView eye; private TextView says; private View another;
    private View screen() {
        boolean wide = width > height; FrameLayout all = new FrameLayout(this); eye = new ScreenView(this, remote, new ScreenView.Out() {
            @Override public void point(float x, float y) { remote.point(eye.screen(), x, y); } @Override public void wheel(int x, int y) { remote.wheel(x, y); } @Override public void button(String which, boolean down) { remote.say("t", "button", "b", which, "down", down); }
            @Override public void state(int screens, int text) { if (says == null) return; says.setVisibility(text == 0 ? View.GONE : View.VISIBLE); if (text != 0) says.setText(text); another.setVisibility(screens > 1 ? View.VISIBLE : View.GONE); }
        }); eye.setContentDescription(getString(R.string.screen)); all.addView(eye, new FrameLayout.LayoutParams(-1, -1)); keys = new Keys(this, new Keys.Out() { @Override public void text(String s) { typed(s); } @Override public void key(String k) { press(k); } }); all.addView(keys, new FrameLayout.LayoutParams(1, 1));
        says = text(getString(R.string.screen_wait), 14, scene.ink, false); says.setGravity(Gravity.CENTER); says.setLineSpacing(0, 1.2f); says.setMaxWidth(dp(320)); all.addView(says, new FrameLayout.LayoutParams(-2, -2, Gravity.CENTER));
        // Beside the picture there is room: at the side when the phone lies, and below it when it stands.
        LinearLayout g = glass(wide, wide ? 26 : 0); g.setPadding(dp(4), dp(4), dp(4), dp(4)); g.addView(icon(R.drawable.ic_back, R.string.back, v -> go(PAD, true)), at(dp(44), dp(44), 0, 0, 0, 0, 0)); g.addView(icon(R.drawable.ic_keyboard, R.string.keyboard, v -> typing()), at(dp(44), dp(44), 0, 0, 0, 0, 0)); another = icon(R.drawable.ic_windows, R.string.another_screen, v -> eye.next()); another.setVisibility(View.GONE); g.addView(another, at(dp(44), dp(44), 0, 0, 0, 0, 0));
        FrameLayout.LayoutParams p = new FrameLayout.LayoutParams(-2, -2, wide ? Gravity.START | Gravity.CENTER_VERTICAL : Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL); p.setMargins(dp(6), dp(6), dp(6), dp(14)); all.addView(g, p); FrameLayout.LayoutParams q = new FrameLayout.LayoutParams(-1, dp(52), Gravity.BOTTOM); q.setMargins(dp(wide ? 64 : 14), 0, dp(14), dp(6)); all.addView(strip(), q); ScreenView e = eye; if (wide) { if (open) e.start(); } else main.postDelayed(() -> { if (open && eye == e) e.start(); }, 900); return all; // upright it is about to be turned, and then made anew
    }

    // ---- this phone's screen on the PC

    private void showPhone() { if (!here()) return; if (remote.radio()) { tell(getString(R.string.screen_wifi), false); return; } notices(); android.media.projection.MediaProjectionManager m = getSystemService(android.media.projection.MediaProjectionManager.class);
        startActivityForResult(Build.VERSION.SDK_INT >= 34 ? m.createScreenCaptureIntent(android.media.projection.MediaProjectionConfig.createConfigForDefaultDisplay()) : m.createScreenCaptureIntent(), SHOW); } // the whole screen, not one app of it
    private void mirrored() { String e = MirrorService.ended(); if (e != null && open) tell(e, false); changed(); }

    // ---- settings of the PC and of PillDock. What there is comes from the PC

    private LinearLayout body; private org.json.JSONArray pages; private int page; private boolean setting; private long sent;
    private View settingsPage() {
        int side = Math.max(dp(14), (width - dp(560)) / 2); LinearLayout l = box(true); l.setPadding(side, dp(8), side, 0); LinearLayout g = glass(false, 0); g.setPadding(dp(5), 0, dp(7), 0); g.addView(icon(R.drawable.ic_back, R.string.back, v -> go(PAD, true)), at(dp(44), dp(44), 0, 0, 0, dp(4), 0));
        LinearLayout ways = box(false); ways.setBackground(fill(scene.tile, 20)); ways.setPadding(dp(3), dp(3), dp(3), dp(3)); TextView[] two = new TextView[2]; String[] names = {called(), getString(R.string.app_name)};
        for (int i = 0; i < 2; i++) { int n = i; two[i] = line(text(names[i], 13.5f, scene.ink, true)); two[i].setGravity(Gravity.CENTER); two[i].setPadding(dp(10), 0, dp(10), 0); two[i].setFocusable(true); two[i].setBackground(press(page == i ? scene.tileOn : 0, scene.tileOn, 17)); two[i].setSelected(page == i); two[i].setOnClickListener(v -> { if (page == n) return; page = n; show(); }); ways.addView(two[i], at(0, dp(36), 1, 0, 0, 0, 0)); }
        g.addView(ways, at(0, -2, 1, 0, 0, 0, 0)); l.addView(g, at(-1, dp(54), 0, 0, 0, 0, dp(6))); body = box(true); body.setPadding(0, dp(4), 0, dp(24)); ScrollView s = new ScrollView(this); s.setVerticalScrollBarEnabled(false); s.setVerticalFadingEdgeEnabled(true); s.setFadingEdgeLength(dp(22)); s.addView(body); l.addView(s, at(-1, 0, 1, 0, 0, 0, 0)); filled(); remote.say("t", "settings"); return l;
    }
    private void filled() {
        if (body == null || setting) return; body.removeAllViews(); JSONObject p = pages == null ? null : pages.optJSONObject(page);
        if (p == null) { LinearLayout w = box(false); w.setGravity(Gravity.CENTER); w.addView(new Ring(this, scene), at(dp(24), dp(24), 0, 0, 0, 0, 0)); body.addView(w, at(-1, dp(160), 0, 0, 0, 0, 0)); return; }
        org.json.JSONArray cards = p.optJSONArray("cards"); for (int i = 0; cards != null && i < cards.length(); i++) {
            JSONObject c = cards.optJSONObject(i); body.addView(text(c.optString("name"), 13.5f, scene.ink, true), at(-1, -2, 0, dp(18), dp(18), dp(18), dp(8))); LinearLayout card = box(true); card.setBackground(fill(scene.tile, 22)); card.setPadding(0, dp(5), 0, dp(5)); org.json.JSONArray rows = c.optJSONArray("rows"); for (int k = 0; rows != null && k < rows.length(); k++) card.addView(wish(rows.optJSONObject(k))); body.addView(card);
        }
    }
    private View wish(JSONObject w) {
        String id = w.optString("id"), kind = w.optString("kind"), hint = w.optString("hint"); LinearLayout r = box(false); r.setMinimumHeight(dp(54)); r.setPadding(dp(18), dp(8), dp(14), dp(8)); LinearLayout words = box(true); TextView title = text(w.optString("title"), 14.5f, scene.ink, false); words.addView(title); if (!hint.isEmpty()) { TextView h = text(hint, 12.5f, scene.quiet, false); h.setLineSpacing(0, 1.12f); words.addView(h, at(-2, -2, 0, 0, dp(3), 0, 0)); } r.addView(words, at(0, -2, 1, 0, 0, dp(12), 0));
        if (kind.equals("switch")) { Switch t = new Switch(this, scene, w.optBoolean("value")); t.setContentDescription(w.optString("title")); t.setOnCheckedChangeListener((v, on) -> change(id, on)); r.addView(t); r.setBackground(press(0, scene.tile, 16)); r.setOnClickListener(v -> t.toggle()); }
        else if (kind.equals("slide")) {
            double min = w.optDouble("min"), max = w.optDouble("max"); String unit = w.optString("unit"); TextView now = text("", 13.5f, scene.quiet, false); r.addView(now); r.setMinimumHeight(0); r.setPadding(dp(18), dp(10), dp(16), 0); LinearLayout both = box(true); both.addView(r); Slide s = new Slide(this, scene); s.setContentDescription(w.optString("title")); s.setMax((int) Math.round(max - min)); s.setProgress((int) Math.round(w.optDouble("value") - min)); Runnable says = () -> now.setText(Math.round(min + s.getProgress()) + (unit.isEmpty() ? "" : unit.equals("%") ? "%" : " " + unit)); says.run();
            s.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
                @Override public void onProgressChanged(SeekBar b, int v, boolean hand) { says.run(); long t = android.os.SystemClock.uptimeMillis(); if (hand && (!setting || t - sent > 120)) { sent = t; change(id, min + v); } }
                @Override public void onStartTrackingTouch(SeekBar b) { setting = true; } @Override public void onStopTrackingTouch(SeekBar b) { setting = false; change(id, min + b.getProgress()); }
            }); both.addView(s, at(-1, -2, 0, dp(16), 0, dp(16), 0)); return both;
        }
        else if (kind.equals("choice")) {
            org.json.JSONArray names = w.optJSONArray("names"); int n = w.optInt("value"); TextView now = text(names == null ? "" : names.optString(n), 13.5f, scene.ink, true); now.setGravity(Gravity.CENTER); now.setPadding(dp(14), dp(9), dp(14), dp(9)); now.setBackground(fill(scene.track, 17)); r.addView(now); r.setBackground(press(0, scene.tile, 16)); r.setContentDescription(w.optString("title") + ", " + now.getText());
            r.setOnClickListener(v -> choose(w.optString("title"), names, n, k -> change(id, k)));
        }
        else { r.addView(sign(R.drawable.ic_go, scene.quiet), at(dp(20), dp(20), 0, 0, 0, 0, 0)); r.setBackground(press(0, scene.tile, 16)); r.setFocusable(true); String q = w.optString("ask"); r.setOnClickListener(v -> { Runnable yes = () -> { change(id, true); if (id.startsWith("open.") || id.equals("pill.open")) tell(getString(R.string.opened), true); }; if (q.isEmpty()) yes.run(); else ask(q, R.string.do_it, yes, 0, null); }); }
        return r;
    }
    private void choose(String title, org.json.JSONArray names, int now, java.util.function.IntConsumer picked) {
        Dialog d = new Dialog(this, R.style.Sheet); LinearLayout l = box(true); l.setPadding(dp(8), dp(20), dp(8), dp(10)); l.addView(text(title, 15.5f, scene.ink, true), at(-1, -2, 0, dp(14), 0, dp(14), dp(12)));
        for (int i = 0; names != null && i < names.length(); i++) { int k = i; LinearLayout t = box(false); t.setPadding(dp(14), 0, dp(12), 0); t.setBackground(press(i == now ? scene.tile : 0, scene.tileOn, 16)); t.setFocusable(true); t.addView(text(names.optString(i), 14.5f, scene.ink, i == now), at(0, -2, 1, 0, 0, 0, 0)); if (i == now) t.addView(sign(R.drawable.ic_done, scene.accent), at(dp(22), dp(22), 0, 0, 0, 0, 0)); t.setSelected(i == now); t.setOnClickListener(v -> { d.dismiss(); picked.accept(k); }); l.addView(t, at(-1, dp(48), 0, 0, 0, 0, 0)); }
        ScrollView all = new ScrollView(this); all.setBackground(solid(28)); all.addView(l); d.setContentView(all, new ViewGroup.LayoutParams(Math.min(width - dp(60), dp(320)), -2)); d.show();
    }
    private void change(String id, Object value) { if (remote.state() == Remote.State.HERE) remote.set(id, value); else tell(getString(R.string.not_here), false); }

    // ---- what comes from the PC

    @Override public void changed() {
        if (remote.pc() == null) return; if (remote.state() == Remote.State.HERE && mode == SETTINGS && body != null && pages == null) remote.say("t", "settings"); if (name == null) return; name.setText(called()); Remote.State s = remote.state(); boolean here = s == Remote.State.HERE, lock = here && remote.locked(), lost = s == Remote.State.FORGOTTEN;
        status.setText(here ? lock ? R.string.is_locked : remote.radio() ? R.string.bluetooth : R.string.connected : lost ? R.string.forgotten : R.string.searching); dot.setBackground(fill(here && !lock ? GOOD : lock || lost ? WARN : scene.quiet, 4)); hint.setText(here ? lock ? R.string.hint_locked : R.string.hint : lost ? R.string.hint_forgotten : R.string.hint_searching);
        if (here) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        JSONObject n = here ? remote.now() : new JSONObject(); String title = n.optString("song"); boolean any = !title.isEmpty(), plays = n.optBoolean("playing"), muted = n.optBoolean("muted"); int v = n.optInt("volume", -1);
        song.setText(any ? title : getString(R.string.nothing_playing)); by.setText(any ? n.optString("by") : getString(R.string.nothing_by)); play.setImageResource(plays ? R.drawable.ic_pause : R.drawable.ic_play); named(play, plays ? R.string.pause : R.string.play); sound.setImageResource(muted ? R.drawable.ic_mute : R.drawable.ic_sound); named(sound, muted ? R.string.unmute : R.string.mute); volume.setEnabled(v >= 0); if (!sliding) volume.setProgress(muted ? 0 : Math.max(0, v)); volume.invalidate();
    }
    @Override public void heard(JSONObject m) {
        String t = m.optString("t"); if (t.equals("offer")) { notices(); TransferService.fetch(this, m.optString("id"), m.optString("name")); return; }
        if (t.equals("settings")) { boolean first = pages == null; pages = m.optJSONArray("pages"); if (m.has("well") && !m.optBoolean("well")) tell(getString(R.string.didnt), false); if (!same(m) || first) filled(); return; }
        if (!t.equals("did")) return; String w = m.optString("what"); boolean well = m.optBoolean("well"); if (w.equals("copy")) tell(getString(well ? R.string.copied : R.string.didnt), well); else if (w.equals("open")) tell(getString(well ? R.string.opened : R.string.didnt), well); else if (!well) tell(getString(R.string.didnt), false);
    }
    /** Drawing it all anew for nothing would stop a switch in the middle of its way. */
    private String told = ""; private boolean same(JSONObject m) { String s = String.valueOf(pages); boolean b = s.equals(told) && body != null && body.getChildCount() > 1; told = s; return b; }
    private void carried() {
        if (scene == null) return; String n = TransferService.now; if (carrying != null) { carrying.setVisibility(n == null ? View.GONE : View.VISIBLE); if (n != null) { carry.setText(n); ring.show(TransferService.percent); } } if (!open) return; boolean well = TransferService.well; String r = TransferService.result(); if (r != null) tell(r, well);
    }

    // ---- files, and what other apps share

    private void notices() { if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED && !getPreferences(MODE_PRIVATE).getBoolean("asked", false)) { getPreferences(MODE_PRIVATE).edit().putBoolean("asked", true).apply(); requestPermissions(new String[] {Manifest.permission.POST_NOTIFICATIONS}, 2); } }
    private void choose() { startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true), PICK); }
    @Override protected void onActivityResult(int what, int result, Intent i) {
        super.onActivityResult(what, result, i); if (what == SHOW) { if (result == RESULT_OK && i != null) MirrorService.start(this, result, i); return; } if (what != PICK || result != RESULT_OK || i == null) return; List<Uri> all = new ArrayList<>(); ClipData c = i.getClipData(); if (c != null) for (int k = 0; k < c.getItemCount(); k++) all.add(c.getItemAt(k).getUri()); else if (i.getData() != null) all.add(i.getData()); waiting = all; deliver();
    }
    @SuppressWarnings("deprecation") private void shared(Intent i) {
        String a = i == null ? null : i.getAction(); if (!Intent.ACTION_SEND.equals(a) && !Intent.ACTION_SEND_MULTIPLE.equals(a) || (i.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0) return; List<Uri> all = new ArrayList<>();
        if (Intent.ACTION_SEND.equals(a)) { Uri u = i.getParcelableExtra(Intent.EXTRA_STREAM); if (u != null) all.add(u); } else { ArrayList<Uri> many = i.getParcelableArrayListExtra(Intent.EXTRA_STREAM); if (many != null) all.addAll(many); }
        // Another app must not get at this app's own files through us.
        for (java.util.Iterator<Uri> k = all.iterator(); k.hasNext();) { Uri u = k.next(); if (u == null || !"content".equals(u.getScheme())) k.remove(); }
        waiting = all; words = all.isEmpty() ? i.getStringExtra(Intent.EXTRA_TEXT) : null; deliver();
    }
    private void deliver() {
        if (remote.pc() == null) { if (waiting != null && !waiting.isEmpty() || words != null) root.postDelayed(() -> tell(getString(R.string.pair_first), false), 600); return; }
        if (waiting != null && !waiting.isEmpty()) { List<Uri> w = waiting; waiting = null; notices(); TransferService.send(this, w); }
        if (words == null) return; if (scene == null) { root.postDelayed(this::deliver, 100); return; } // not drawn yet
        String t = words; words = null; String link = null; java.util.regex.Matcher m = android.util.Patterns.WEB_URL.matcher(t); while (m.find()) if (m.group().startsWith("http://") || m.group().startsWith("https://")) { link = m.group(); break; } String l = link; Runnable copy = () -> remote.sayLater("t", "copy", "s", most(t));
        if (l != null) ask(t, R.string.open_there, () -> remote.sayLater("t", "open", "s", l), R.string.copy_there, copy); else ask(t, R.string.copy_there, copy, 0, null);
    }
}
