using System;
using System.Diagnostics;
using System.IO;

internal static class FullGameSession
{
    internal const string ProcessName = "DragonQuestMonsters4-Win64-Shipping";

    internal static int ReadOrApply(int? settings, int expectedPid)
    {
        if (expectedPid <= 0) return -1;

        Process game;
        try { game = Process.GetProcessById(expectedPid); }
        catch (ArgumentException) { return -1; }
        using (game)
        {
            if (game.HasExited || !String.Equals(game.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase))
                return -1;

            ProcessModule module = game.MainModule;
            string gameRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(module.FileName), "..", "..", ".."));
            string steamApps = Path.GetDirectoryName(Path.GetDirectoryName(gameRoot));
            if (!File.Exists(Path.Combine(steamApps, "appmanifest_3681610.acf")))
                throw new InvalidOperationException("Could not find the full-game installation. Launch it through Steam.");

            byte[] gameFile = File.ReadAllBytes(module.FileName);
            int[] addresses;
            try { addresses = WitheredWorldFullTest.InspectFile(gameFile); }
            catch (InvalidOperationException error)
            {
                throw new InvalidOperationException("This Steam build is unsupported. " + error.Message, error);
            }

            byte[] hook = settings.HasValue && settings.Value != WitheredWorldFullTest.Standard ? ReadBattleHook() : null;
            if (game.HasExited) return -1;
            uint hits, guard, heal;
            return WitheredWorldFullTest.RunSettings(game.Id, module.BaseAddress, addresses[0], addresses[1],
                settings, hook, out hits, out guard, out heal);
        }
    }

    private static byte[] ReadBattleHook()
    {
        using (Stream stream = typeof(FullGameSession).Assembly.GetManifestResourceStream("FullTestHook"))
        using (var buffer = new MemoryStream())
        {
            if (stream == null) throw new InvalidOperationException("The mod app is incomplete. Extract the ZIP again.");
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
