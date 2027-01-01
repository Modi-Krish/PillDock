package io.github.modikrish.pilldock;

import static org.junit.Assert.assertEquals;

import org.junit.Test;

public class TypingTest {
    private final StringBuilder pc = new StringBuilder();
    private final Typing t = new Typing(new Typing.Out() {
        @Override public void back(int times) { for (int i = 0; i < times; i++) pc.setLength(pc.offsetByCodePoints(pc.length(), -1)); }
        @Override public void text(String s) { pc.append(s); }
    });
    private void is(String s) { assertEquals(s, pc.toString()); }

    @Test public void lettersOneByOne() { t.commit("h"); t.commit("i"); is("hi"); t.delete(1); is("h"); }
    @Test public void wordInProgress() { t.compose("h"); t.compose("he"); t.compose("hel"); t.commit("hello"); t.commit(" "); is("hello "); }
    @Test public void corrected() { t.commit("I "); t.compose("teh"); t.commit("the"); is("I the"); }
    @Test public void shortened() { t.compose("abc"); t.compose("a"); is("a"); t.compose(""); is(""); }
    @Test public void finishedWordStays() { t.compose("one"); t.finish(); t.compose("two"); is("onetwo"); }
    @Test public void emoji() { t.compose("\uD83D\uDE00"); t.compose("\uD83D\uDE01"); is("\uD83D\uDE01"); t.commit("x"); is("x"); }
    @Test public void deletedInsideWord() { t.compose("word"); t.delete(1); is("wor"); t.compose("work"); is("work"); }

    @Test public void codesAreForgiving() { assertEquals("AB2CDE9F", Line.tidy(" ab2c de9f ")); assertEquals("AB", Line.tidy("a-o0i1b")); }
    // The same values as Trust.Secret and Trust.Proof give on the PC.
    @Test public void proofIsStable() throws Exception { byte[] s = Line.secret("ABCDEFGH", "00"); assertEquals(Line.proof(s, "phone"), Line.proof(Line.secret("ABCDEFGH", "00"), "phone")); assertEquals(64, Line.proof(s, "pc").length()); }
}
