package io.github.modikrish.pilldock;

import android.content.Context;
import android.text.InputType;
import android.view.KeyEvent;
import android.view.View;
import android.view.inputmethod.BaseInputConnection;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputConnection;

/** An unseen place to type into. Nothing is kept here: every letter goes to the PC. */
final class Keys extends View {
    interface Out { void text(String s); void key(String name); }
    private final Out out; private final Typing typing;

    Keys(Context c, Out out) {
        super(c); this.out = out; setFocusable(true); setFocusableInTouchMode(true); setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
        typing = new Typing(new Typing.Out() {
            @Override public void back(int times) { for (int i = 0; i < times; i++) out.key("backspace"); }
            @Override public void text(String s) { out.text(s); }
        });
    }
    @Override public boolean onCheckIsTextEditor() { return true; }
    @Override public InputConnection onCreateInputConnection(EditorInfo e) {
        // As for a password: the keyboard then neither learns what is typed nor puts words in between. The PC does its own corrections.
        e.inputType = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS | InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD | InputType.TYPE_TEXT_FLAG_MULTI_LINE;
        e.imeOptions = EditorInfo.IME_FLAG_NO_FULLSCREEN | EditorInfo.IME_FLAG_NO_EXTRACT_UI | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING | EditorInfo.IME_ACTION_NONE; typing.finish();
        return new BaseInputConnection(this, false) {
            @Override public boolean setComposingText(CharSequence t, int at) { typing.compose(t); return true; }
            @Override public boolean commitText(CharSequence t, int at) { typing.commit(t); return true; }
            @Override public boolean finishComposingText() { typing.finish(); return true; }
            @Override public boolean deleteSurroundingText(int before, int after) { typing.delete(before); for (int i = 0; i < after; i++) out.key("delete"); return true; }
            @Override public boolean deleteSurroundingTextInCodePoints(int before, int after) { return deleteSurroundingText(before, after); }
        };
    }
    @Override public boolean onKeyDown(int code, KeyEvent e) {
        String k;
        switch (code) {
            case KeyEvent.KEYCODE_DEL: typing.finish(); k = "backspace"; break; case KeyEvent.KEYCODE_FORWARD_DEL: k = "delete"; break; case KeyEvent.KEYCODE_ENTER: k = "enter"; break; case KeyEvent.KEYCODE_TAB: k = "tab"; break; case KeyEvent.KEYCODE_ESCAPE: k = "esc"; break;
            case KeyEvent.KEYCODE_DPAD_LEFT: k = "left"; break; case KeyEvent.KEYCODE_DPAD_RIGHT: k = "right"; break; case KeyEvent.KEYCODE_DPAD_UP: k = "up"; break; case KeyEvent.KEYCODE_DPAD_DOWN: k = "down"; break;
            default: int c = e.getUnicodeChar(); if (c == 0 || (c & android.view.KeyCharacterMap.COMBINING_ACCENT) != 0) return super.onKeyDown(code, e); out.text(new String(Character.toChars(c))); return true;
        }
        out.key(k); return true;
    }
}
