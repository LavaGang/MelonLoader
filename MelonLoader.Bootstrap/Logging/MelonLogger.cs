using MelonLoader.Bootstrap.Utils;
using MelonLoader.Logging;

namespace MelonLoader.Bootstrap.Logging;

internal static class MelonLogger
{
    private static readonly Action<string> InternalWriteLine =
#if ANDROID
        Exports.AndroidLog;
#else
        Console.WriteLine;
#endif

    private static readonly string timeFormat = "HH:mm:ss.fff";
    private static readonly ColorARGB timeColor = ColorARGB.LimeGreen;
    private static readonly ConsoleColor legacyTimeColor = ConsoleColor.Green;

    private static readonly List<StreamWriter> logFiles = [];

    public static void Init()
    {
        if (!LoaderConfig.Current.Console.Hide)
        {
            var version = typeof(Core).Assembly.GetName().Version!;
            var versionStr = version.ToString(3);
            if (version.Revision != 0)
                versionStr += "-ci." + version.Revision.ToString();

            string? title = null;
            if (!LoaderConfig.Current.Console.DontSetTitle)
            {
                // This is temporary, until managed sets it
                title = (LoaderConfig.Current.Loader.Theme == LoaderConfig.CoreConfig.LoaderTheme.Lemon ? "LemonLoader" : "MelonLoader") + " v" + versionStr;
                if (LoaderConfig.Current.Loader.DebugMode)
                    title = "[D] " + title;
            }

            ConsoleHandler.OpenConsole(LoaderConfig.Current.Console.AlwaysOnTop, title);
        }

        // Making logs from this point is ok, but only for console

        MelonDebug.Log($"Creating log files (Max logs: {LoaderConfig.Current.Logs.MaxLogs})");

        var logsDir = Path.Combine(LoaderConfig.Current.Loader.BaseDirectory, "MelonLoader", "Logs");
        Directory.CreateDirectory(logsDir);

        if (LoaderConfig.Current.Logs.MaxLogs > 0)
        {
            var logs = Directory.GetFiles(logsDir, "*.log", SearchOption.TopDirectoryOnly);
            if (logs.Length >= LoaderConfig.Current.Logs.MaxLogs)
            {
                var queue = new List<(string, DateTime)>();

                foreach (var file in logs)
                    queue.Add((file, File.GetLastWriteTime(file)));

                queue.Sort((x, y) => x.Item2.CompareTo(y.Item2));

                var toDelete = logs.Length - LoaderConfig.Current.Logs.MaxLogs + 1;
                for (var i = 0; i < toDelete; i++)
                {
                    var file = queue[i];

                    try
                    {
                        File.Delete(file.Item1);
                    }
                    catch
                    {
                        Core.Logger.Warning($"Failed to delete log file: '{Path.GetFileName(file.Item1)}'");
                    }
                }
            }
        }

        var latestPath = Path.Combine(LoaderConfig.Current.Loader.BaseDirectory, "MelonLoader", "Latest.log");
        var cachedPath = Path.Combine(logsDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");

        MelonDebug.Log("Opening stream to latest log");
        try
        {
            var latest = new FileStream(latestPath, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
            latest.Seek(0, SeekOrigin.End);
            logFiles.Add(new StreamWriter(latest)
            {
                AutoFlush = true
            });
        }
        catch
        {
            Core.Logger.Warning($"Failed to create Latest.log. There might be another instance of the game");
        }

        MelonDebug.Log("Opening stream to cached log");
        try
        {
            var cached = new FileStream(cachedPath, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
            cached.Seek(0, SeekOrigin.End);
            logFiles.Add(new StreamWriter(cached)
            {
                AutoFlush = true
            });
        }
        catch
        {
            Core.Logger.Warning($"Failed to create {Path.GetFileName(cachedPath)}");
        }

        if (logFiles.Count == 0)
        {
            Core.Logger.Error("Failed to create any log files. Logging to console only");
        }
        
        ConsoleHandler.InstallHooks();

        if (LoaderConfig.Current.Loader.CapturePlayerLogs)
        {
#if LINUX || OSX
            UnixPlayerLogsMirroring.SetupPlayerLogMirroring();
#endif
#if WINDOWS
            WindowsPlayerLogsMirroring.SetupPlayerLogMirroring();
#endif
        }
    }

    private static void LogToFiles(string? log)
    {
        foreach (var file in logFiles)
        {
            file.BaseStream.Seek(0, SeekOrigin.End);
            if (log == null)
            {
                file.WriteLine();
                continue;
            }

            file.WriteLine(log);
        }
    }
    
    public static void Log(ColorARGB msgColor, ReadOnlySpan<char> msg, ReadOnlySpan<char> strippedMessage)
    {
        var time = DateTime.Now.ToString(timeFormat);

        LogToFiles($"[{time}] {strippedMessage}");

        if (!ConsoleHandler.IsOpen)
            return;

        if (WineUtils.IsWine)
        {
            Console.ResetColor();
            Console.Write('[');

            Console.ForegroundColor = legacyTimeColor;
            Console.Write(time);

            Console.ResetColor();
            Console.Write("] ");

            Console.ForegroundColor = ConsoleHandler.GetClosestConsoleColor(msgColor);
            Console.Out.WriteLine(msg);
            Console.ResetColor();

            return;
        }

        InternalWriteLine($"[{time.Pastel(timeColor)}] {msg.Pastel(msgColor)}");
    }

    // HACK: There's definitely a better way to implement MsgPastel, but for now this will do. This required the strippedMessage parameter to be provided which isn't really optimal
    public static void Log(ColorARGB msgColor, ReadOnlySpan<char> msg, ColorARGB sectionColor, ReadOnlySpan<char> sectionName, ReadOnlySpan<char> strippedMessage)
    {
        var sectionPart = string.IsNullOrEmpty(sectionName.ToString()) ? "" : $"[{sectionName}] ";
        var time = DateTime.Now.ToString(timeFormat);

        LogToFiles($"[{time}] {sectionPart}{strippedMessage}");

        if (!ConsoleHandler.IsOpen)
            return;

        if (WineUtils.IsWine)
        {
            Console.ResetColor();
            Console.Write('[');

            Console.ForegroundColor = legacyTimeColor;
            Console.Write(time);

            if (!sectionName.IsEmpty)
            {
                Console.ResetColor();
                Console.Write("] [");
                Console.ForegroundColor = ConsoleHandler.GetClosestConsoleColor(sectionColor);
                Console.Out.Write(sectionName);
                Console.ResetColor();
                Console.Write("] ");
            }
            else
            {
                Console.Write("] ");
            }

            Console.ForegroundColor = ConsoleHandler.GetClosestConsoleColor(msgColor);
            Console.Out.WriteLine(msg);
            Console.ResetColor();

            return;
        }
        
        if (!sectionName.IsEmpty)
            InternalWriteLine($"[{time.Pastel(timeColor)}] [{sectionName.Pastel(sectionColor)}] {msg.Pastel(msgColor)}");
        else
            InternalWriteLine($"[{time.Pastel(timeColor)}] {msg.Pastel(msgColor)}");
    }

    public static void LogInfo(ReadOnlySpan<char> msg)
        => LogInternal(null, msg, null, ColorARGB.White, ConsoleColor.White);

    public static void LogInfo(ReadOnlySpan<char> msg, ReadOnlySpan<char> sectionName)
        => LogInternal(null, msg, sectionName, ColorARGB.White, ConsoleColor.White);

    public static void LogWarning(ReadOnlySpan<char> msg)
        => LogInternal("WARNING", msg, null, ColorARGB.Yellow, ConsoleColor.Yellow);
    public static void LogWarning(ReadOnlySpan<char> msg, ReadOnlySpan<char> sectionName)
        => LogInternal("WARNING", msg, sectionName, ColorARGB.Yellow, ConsoleColor.Yellow);
    
    public static void LogError(ReadOnlySpan<char> msg)
        => LogInternal("ERROR", msg, null, ColorARGB.IndianRed, ConsoleColor.Red);
    public static void LogError(ReadOnlySpan<char> msg, ReadOnlySpan<char> sectionName)
        => LogInternal("ERROR", msg, sectionName, ColorARGB.IndianRed, ConsoleColor.Red);

    private static void LogInternal(ReadOnlySpan<char> special, 
        ReadOnlySpan<char> msg, 
        ReadOnlySpan<char> sectionName,
        ColorARGB color,
        ConsoleColor backupColor)
    {
        var specialPart = string.IsNullOrEmpty(special.ToString()) ? "" : $"[{special}] ";
        var sectionPart = string.IsNullOrEmpty(sectionName.ToString()) ? "" : $"[{sectionName}] ";
        var time = DateTime.Now.ToString(timeFormat);
        string logStr = $"[{time}] {specialPart}{sectionPart}{msg}";
        
        LogToFiles(logStr);

        if (!ConsoleHandler.IsOpen)
            return;

        if (WineUtils.IsWine)
        {
            Console.ForegroundColor = backupColor;
            InternalWriteLine(logStr);
            Console.ResetColor();
            return;
        }

        InternalWriteLine(logStr.Pastel(color));
    }

    public static void LogMelonInfo(ColorARGB nameColor, ReadOnlySpan<char> name, ReadOnlySpan<char> info)
    {
        var time = DateTime.Now.ToString(timeFormat);

        LogToFiles($"[{time}] {name} {info}");

        if (!ConsoleHandler.IsOpen)
            return;

        if (WineUtils.IsWine)
        {
            Console.ResetColor();
            Console.Write('[');

            Console.ForegroundColor = legacyTimeColor;
            Console.Write(time);

            Console.ResetColor();
            Console.Write("] ");

            Console.ForegroundColor = ConsoleHandler.GetClosestConsoleColor(nameColor);
            Console.Out.Write(name);
            Console.Write(' ');

            Console.ResetColor();
            Console.Out.WriteLine(info);
            Console.ResetColor();

            return;
        }

        InternalWriteLine($"[{time.Pastel(timeColor)}] {name.Pastel(nameColor)} {info}");
    }

    public static void LogSpacer()
    {
        LogToFiles(null);

        if (!ConsoleHandler.IsOpen)
            return;

        InternalWriteLine("\n");
    }
}