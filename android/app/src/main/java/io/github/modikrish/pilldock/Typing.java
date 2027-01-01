package io.github.modikrish.pilldock;

/** Turns what an on-screen keyboard says into keys. Some keyboards rewrite the word in progress again and again; only what differs is typed anew. */
final class Typing {
    interface Out { void back(int times); void text(String s); }
    private final Out out; private String word = "";
    Typing(Out out) { this.out = out; }

    void compose(CharSequence now) { become(now.toString()); }
    void commit(CharSequence text) { become(text.toString()); word = ""; }
    void finish() { word = ""; }
    void delete(int letters) { if (letters <= 0) return; out.back(letters); word = word.length() > letters ? word.substring(0, word.length() - letters) : ""; }

    private void become(String now) {
        int same = 0, most = Math.min(word.length(), now.length()); while (same < most && word.charAt(same) == now.charAt(same)) same++;
        if (same > 0 && Character.isHighSurrogate(now.charAt(same - 1))) same--; // never half an emoji
        int away = word.codePointCount(same, word.length()); if (away > 0) out.back(away); if (same < now.length()) out.text(now.substring(same)); word = now;
    }
}
