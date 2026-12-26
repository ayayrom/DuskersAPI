using System;
using System.IO;

namespace DuskersAPI
{
    // Shared with the profile patcher. Unity's Mono can return a generic
    // IOException when Windows briefly locks a save or its previous generation.
    internal static class ProfileFiles
    {
        internal static bool CanRetry(Exception error, int attempt) =>
            Path.DirectorySeparatorChar == '\\' && attempt < 4 &&
            (error is IOException || error is UnauthorizedAccessException);

        internal static void Replace(string pending, string current, string previous = null) =>
            Replace(pending, current, previous, File.Replace);

        internal static void Replace(string pending, string current, string previous,
            Action<string, string, string> replace)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    replace(pending, current, previous);
                    return;
                }
                catch (Exception error)
                {
                    // Win32 error 1175 leaves both files in place. Other failures
                    // can move one of them. Never retry a partially completed swap.
                    if (!CanRetry(error, attempt) || !File.Exists(pending) || !File.Exists(current)) throw;
                    System.Threading.Thread.Sleep(25 * attempt);
                }
            }
        }
    }
}
