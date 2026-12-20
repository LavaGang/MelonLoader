#if ANDROID
using System.Text;

namespace MelonLoader.Bootstrap.Proxy.Android;

internal static class StdRedirect
{
    public static void RedirectStdErr()
    {
        Environment.SetEnvironmentVariable("COREHOST_TRACE", "1");
        Environment.SetEnvironmentVariable("COREHOST_TRACE_VERBOSITY", "3");

        RedirectStream(AndroidNative.Stderr, "MelonLoader");
    }

    public static void RedirectStdOut()
    {
        Environment.SetEnvironmentVariable("COREHOST_TRACE", "1");
        Environment.SetEnvironmentVariable("COREHOST_TRACE_VERBOSITY", "3");

        RedirectStream(AndroidNative.Stdout, "MelonLoader");
    }

    private static unsafe void RedirectStream(int fileno, string tag)
    {
        int* pipes = stackalloc int[2];
        if (AndroidNative.Pipe(pipes) != 0)
        {
            Console.WriteLine("Failed to create pipe");
            return;
        }

        AndroidNative.Dup2(pipes[1], fileno);
        nint inputFile = AndroidNative.Fdopen(pipes[0], "r");

        Thread logThread = new Thread(() =>
        {
            byte* buffer = stackalloc byte[512];
            while (AndroidNative.Fgets(buffer, 512, inputFile) != null)
            {
                int length = new ReadOnlySpan<byte>(buffer, 512).IndexOf((byte)0);
                string logMsg = Encoding.UTF8.GetString(buffer, length).TrimEnd('\n', '\r');
                AndroidNative.LogWrite(AndroidNative.LogDebug, tag, logMsg);
            }
        });

        logThread.IsBackground = true;
        logThread.Start();
    }
}
#endif
