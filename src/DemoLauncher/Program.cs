using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;

namespace StartSmartRoomDemo;

internal static class Program
{
    private const string ApiUrl = "http://localhost:5100";

    [STAThread]
    private static void Main()
    {
        try
        {
            RunAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"啟動智慧會議室環控系統時發生錯誤：\n\n{ex.Message}",
                "SmartRoom Demo Launcher",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static async Task RunAsync()
    {
        string? apiExe;
        string? simExe;
        string? wpfExe;

        // Mode 1: Portable dist/ bundle (app\Api, app\DeviceSimulator, app\ControlPanel beside StartSmartRoomDemo.exe)
        var baseDir = AppContext.BaseDirectory;
        var portableApi = Path.Combine(baseDir, "app", "Api", "SmartRoomControl.Api.exe");
        var portableSim = Path.Combine(baseDir, "app", "DeviceSimulator", "SmartRoomControl.DeviceSimulator.exe");
        var portableWpf = Path.Combine(baseDir, "app", "ControlPanel", "SmartRoomControl.Wpf.exe");

        if (File.Exists(portableApi) && File.Exists(portableSim) && File.Exists(portableWpf))
        {
            apiExe = portableApi;
            simExe = portableSim;
            wpfExe = portableWpf;
        }
        else
        {
            // Mode 2: Repo-root launcher
            var root = FindRepoRoot()
                ?? throw new InvalidOperationException("找不到 SmartRoomControl.sln 或隨附的 app\\ 資料夾，請確認檔案完整。");

            apiExe = ResolveBinary(root, @"src\Api\bin\Release\net8.0\SmartRoomControl.Api.exe", @"src\Api\bin\Debug\net8.0\SmartRoomControl.Api.exe");
            simExe = ResolveBinary(root, @"src\DeviceSimulator\bin\Release\net8.0\SmartRoomControl.DeviceSimulator.exe", @"src\DeviceSimulator\bin\Debug\net8.0\SmartRoomControl.DeviceSimulator.exe");
            wpfExe = ResolveBinary(root, @"src\ControlPanel.Wpf\bin\Release\net8.0-windows\SmartRoomControl.Wpf.exe", @"src\ControlPanel.Wpf\bin\Debug\net8.0-windows\SmartRoomControl.Wpf.exe");

            if (apiExe is null || simExe is null || wpfExe is null)
            {
                BuildSolution(root);
                apiExe = ResolveBinary(root, @"src\Api\bin\Release\net8.0\SmartRoomControl.Api.exe", @"src\Api\bin\Debug\net8.0\SmartRoomControl.Api.exe");
                simExe = ResolveBinary(root, @"src\DeviceSimulator\bin\Release\net8.0\SmartRoomControl.DeviceSimulator.exe", @"src\DeviceSimulator\bin\Debug\net8.0\SmartRoomControl.DeviceSimulator.exe");
                wpfExe = ResolveBinary(root, @"src\ControlPanel.Wpf\bin\Release\net8.0-windows\SmartRoomControl.Wpf.exe", @"src\ControlPanel.Wpf\bin\Debug\net8.0-windows\SmartRoomControl.Wpf.exe");
            }

            if (apiExe is null || simExe is null || wpfExe is null)
            {
                throw new InvalidOperationException("找不到編譯後的執行檔，請先執行 dotnet build SmartRoomControl.sln。");
            }
        }

        Process? apiProc = null;
        Process? simProc = null;
        using var job = new ChildProcessJob();

        try
        {
            // 1. Start Web API in background (hidden)
            apiProc = Process.Start(new ProcessStartInfo
            {
                FileName = apiExe,
                Arguments = $"--urls {ApiUrl}",
                WorkingDirectory = Path.GetDirectoryName(apiExe)!,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            job.Assign(apiProc);

            await WaitForApiAsync($"{ApiUrl}/api/rooms/default", TimeSpan.FromSeconds(15));

            // 2. Start DeviceSimulator in its own interactive console window
            simProc = Process.Start(new ProcessStartInfo
            {
                FileName = simExe,
                WorkingDirectory = Path.GetDirectoryName(simExe)!,
                UseShellExecute = true
            });
            job.Assign(simProc);

            await Task.Delay(800);

            // 3. Start WPF Control Panel (opens Maximized) and wait until user closes it
            using var wpfProc = Process.Start(new ProcessStartInfo
            {
                FileName = wpfExe,
                WorkingDirectory = Path.GetDirectoryName(wpfExe)!,
                UseShellExecute = true
            }) ?? throw new InvalidOperationException("無法啟動 WPF 主程式。");
            job.Assign(wpfProc);

            await wpfProc.WaitForExitAsync();
        }
        finally
        {
            TryKill(simProc);
            TryKill(apiProc);
        }
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SmartRoomControl.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }

    private static string? ResolveBinary(string root, string releaseRelPath, string debugRelPath)
    {
        var release = Path.Combine(root, releaseRelPath);
        if (File.Exists(release)) return release;

        var debug = Path.Combine(root, debugRelPath);
        if (File.Exists(debug)) return debug;

        return null;
    }

    private static void BuildSolution(string root)
    {
        var dotnetPath = File.Exists(@"C:\Program Files\dotnet\dotnet.exe")
            ? @"C:\Program Files\dotnet\dotnet.exe"
            : "dotnet";

        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = dotnetPath,
            Arguments = "build SmartRoomControl.sln -c Release",
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("無法呼叫 dotnet build。");

        proc.WaitForExit();
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet build 失敗 (ExitCode={proc.ExitCode})。");
        }
    }

    private static async Task WaitForApiAsync(string url, TimeSpan timeout)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var resp = await http.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch
            {
                // API still starting up.
            }

            await Task.Delay(350);
        }

        throw new TimeoutException($"Web API 未在 {timeout.TotalSeconds:0} 秒內啟動 ({url})。");
    }

    private static void TryKill(Process? proc)
    {
        if (proc is null) return;
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
        finally
        {
            proc.Dispose();
        }
    }
}
