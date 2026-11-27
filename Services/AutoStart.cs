using System;
using System.Diagnostics;

namespace CCLite.Services;

/// <summary>开机自启：任务计划程序最高权限（WMI 写入需要管理员，Run 键不够）。</summary>
public static class AutoStart
{
    public const string TaskName = "CCLitePanel";

    /// <summary>最近一次已知状态（托盘菜单直接读它，避免每次展开都跑 schtasks）。</summary>
    public static bool CachedEnabled { get; private set; }

    private static bool RunSchtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks", args)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            });
            p.WaitForExit(8000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    public static bool IsEnabled()
    {
        CachedEnabled = RunSchtasks($"/Query /TN {TaskName}");
        return CachedEnabled;
    }

    public static bool Set(bool on)
    {
        if (on)
        {
            var exe = Environment.ProcessPath;
            // --tray：开机启动只驻留托盘，不弹出主界面
            bool ok = RunSchtasks($"/Create /TN {TaskName} /TR \"\\\"{exe}\\\" --tray\" /SC ONLOGON /RL HIGHEST /F");
            if (ok) CachedEnabled = true;
            return ok;
        }
        bool ok2 = RunSchtasks($"/Delete /TN {TaskName} /F");
        if (ok2) CachedEnabled = false;
        return ok2;
    }
}
