using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Relay;

internal static partial class CliLauncher
{
    static string Exe => Path.Combine(AppContext.BaseDirectory,
        OperatingSystem.IsWindows() ? "audiorelaysharp-cli.exe" : "audiorelaysharp-cli");

    public static void StartService()
    {
        var path = Exe;
        if (!File.Exists(path)) throw new FileNotFoundException("未找到音频服务程序。请完整解压安装包，将窗口程序和 audiorelaysharp-cli 放在同一目录。");
        var info = new ProcessStartInfo(path)
        {
            ArgumentList = { "--window-service" }, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        using var child = LocalControl.StartCompanion(info) ?? throw new IOException("Cannot start audiorelaysharp-cli.");
    }

    public static int Forward(string[] args)
    {
#if WIN32_DESKTOP
        bool install = args[0] == "--install-vb-cable";
        if (!install) ParentConsole.Attach();
        var info = new ProcessStartInfo(Exe)
        {
            UseShellExecute = false, CreateNoWindow = install || Console.IsOutputRedirected,
            RedirectStandardOutput = !install && Console.IsOutputRedirected,
            RedirectStandardError = !install && Console.IsErrorRedirected,
            RedirectStandardInput = args[0] == "tui" && Console.IsInputRedirected
        };
        foreach (var value in args) info.ArgumentList.Add(value);
        using var child = Process.Start(info) ?? throw new IOException("Cannot start audiorelaysharp-cli.");
        var output = info.RedirectStandardOutput ? child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput()) : null;
        var error = info.RedirectStandardError ? child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError()) : null;
        if (info.RedirectStandardInput)
        {
            Console.OpenStandardInput().CopyTo(child.StandardInput.BaseStream);
            child.StandardInput.Close();
        }
        child.WaitForExit();
        output?.GetAwaiter().GetResult();
        error?.GetAwaiter().GetResult();
        return child.ExitCode;
#else
        // Preserve the caller's PID, terminal and signal handling for serve,
        // tui and existing scripts. No shell or command-string interpolation.
        var argv = new nint[args.Length + 2];
        try
        {
            argv[0] = Marshal.StringToCoTaskMemUTF8(Exe);
            for (int i = 0; i < args.Length; i++) argv[i + 1] = Marshal.StringToCoTaskMemUTF8(args[i]);
            unsafe { fixed (nint* p = argv) execv(argv[0], p); }
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), Exe);
        }
        finally { foreach (var value in argv) Marshal.FreeCoTaskMem(value); }
#endif
    }

#if !WIN32_DESKTOP
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int execv(nint file, nint* arguments);
#endif
}
