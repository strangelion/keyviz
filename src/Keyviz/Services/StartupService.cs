using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace Keyviz.Services
{
    public static class StartupService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "KeyvizNative";
        public const string AdminTaskName = "KeyvizNativeAdmin";

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool TryRestartAsAdministrator(string extraArgs = "--relaunch --settings")
        {
            try
            {
                string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return false;

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = extraArgs,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                var proc = Process.Start(psi);
                return proc != null;
            }
            catch (Exception ex)
            {
                DiagLog.Write($"StartupService.TryRestartAsAdministrator failed: {ex.Message}");
                return false;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                var val = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(val);
            }
            catch (Exception ex)
            {
                DiagLog.Write($"StartupService.IsEnabled failed: {ex.Message}");
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                if (key == null) return false;

                if (enabled)
                {
                    string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(exePath)) return false;
                    key.SetValue(ValueName, $"\"{exePath}\"");
                    DiagLog.Write($"Startup enabled: {exePath}");

                    if (IsRunningAsAdministrator() && IsElevatedStartupEnabled())
                    {
                        SetElevatedStartupEnabled(false);
                    }
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    DiagLog.Write("Startup disabled");
                }
                return true;
            }
            catch (Exception ex)
            {
                DiagLog.Write($"StartupService.SetEnabled({enabled}) failed: {ex.Message}");
                return false;
            }
        }

        public static bool IsElevatedStartupEnabled()
        {
            try
            {
                var (exitCode, _) = RunSchtasks($"/Query /TN \"{AdminTaskName}\"");
                return exitCode == 0;
            }
            catch (Exception ex)
            {
                DiagLog.Write($"StartupService.IsElevatedStartupEnabled failed: {ex.Message}");
                return false;
            }
        }

        public static string BuildElevatedTaskXml(string exePath, string userId)
        {
            string escapedExe = SecurityElement.Escape(exePath) ?? exePath;
            string escapedDir = SecurityElement.Escape(Path.GetDirectoryName(exePath) ?? string.Empty) ?? string.Empty;
            string escapedUser = SecurityElement.Escape(userId) ?? userId;

            return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>Keyviz Native elevated startup task (no UAC prompt)</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{escapedUser}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{escapedUser}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{escapedExe}</Command>
      <WorkingDirectory>{escapedDir}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>";
        }

        public static (bool Ok, string Message) SetElevatedStartupEnabled(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    if (!IsRunningAsAdministrator())
                    {
                        return (false, "需要管理员权限：请先点击「以管理员身份重启」，再开启管理员开机自启。");
                    }

                    string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                    {
                        return (false, "无法获取当前可执行文件路径。");
                    }

                    string userName;
                    using (var id = WindowsIdentity.GetCurrent())
                    {
                        userName = id.Name;
                    }

                    string xml = BuildElevatedTaskXml(exePath, userName);
                    string tempXml = WriteTempTaskXml(xml);
                    try
                    {
                        var (exitCode, output) = RunSchtasks($"/Create /TN \"{AdminTaskName}\" /XML \"{tempXml}\" /F");
                        if (exitCode != 0)
                        {
                            DiagLog.Write($"schtasks /Create failed ({exitCode}): {output}");
                            return (false, $"创建计划任务失败 (code {exitCode})：{output}".Trim());
                        }
                    }
                    finally
                    {
                        try { File.Delete(tempXml); } catch { }
                    }

                    SetEnabled(false);
                    DiagLog.Write($"Elevated startup task created: {AdminTaskName}");
                    return (true, "已开启管理员开机自启（登录时自动静默提权启动）。");
                }
                else
                {
                    var (exitCode, output) = RunSchtasks($"/Delete /TN \"{AdminTaskName}\" /F");
                    if (exitCode == 0 ||
                        output.Contains("cannot find", StringComparison.OrdinalIgnoreCase) ||
                        output.Contains("找不到", StringComparison.OrdinalIgnoreCase))
                    {
                        DiagLog.Write($"Elevated startup task removed: {AdminTaskName}");
                        return (true, "已关闭管理员开机自启。");
                    }

                    if (!IsRunningAsAdministrator())
                    {
                        return (false, "需要管理员权限才能删除该计划任务。");
                    }
                    return (false, $"删除计划任务失败 (code {exitCode})：{output}".Trim());
                }
            }
            catch (Exception ex)
            {
                DiagLog.Write($"StartupService.SetElevatedStartupEnabled({enabled}) failed: {ex.Message}");
                return (false, ex.Message);
            }
        }

        private static string WriteTempTaskXml(string xml)
        {
            string[] dirs =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keyviz"),
                AppDomain.CurrentDomain.BaseDirectory
            };

            Exception? lastEx = null;
            foreach (var dir in dirs)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "_admin_task.xml");
                    File.WriteAllText(path, xml, Encoding.Unicode);
                    return path;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }
            throw lastEx ?? new IOException("Unable to write temporary task XML file.");
        }

        private static (int ExitCode, string Output) RunSchtasks(string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return (-1, "Failed to launch schtasks.exe");
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(5000);
            string combined = string.Join(" ", new[] { stdout.Trim(), stderr.Trim() }).Trim();
            return (proc.ExitCode, combined);
        }
    }
}
