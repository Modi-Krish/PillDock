using System.IO;

namespace PillDock
{
    // The terms, kept in one file: the same TERMS.md that stands in the repository is built into the program.
    static class Terms
    {
        // Raised only when the terms change in a way that matters. Everybody is then asked again.
        public const int Version = 2;
        public static string Text { get { using var s = typeof(Terms).Assembly.GetManifestResourceStream("Terms"); using var r = new StreamReader(s); return r.ReadToEnd().Replace("\r\n", "\n"); } }
    }
}
