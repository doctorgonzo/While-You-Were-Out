using System.IO;

namespace WhileYouWereOut.Play
{
    /// <summary>Writes a file so that it's either the old one or the new one, never half of each, even if the game dies halfway.</summary>
    public static class AtomicFile
    {
        public static void Write(string path, string text)
        {
            string fresh = path + ".tmp";
            File.WriteAllText(fresh, text);
            if (File.Exists(path)) File.Replace(fresh, path, null);
            else File.Move(fresh, path);
        }
    }
}
