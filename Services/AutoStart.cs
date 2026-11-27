using System;
using System.Diagnostics;
using System.IO;

namespace CCLite.Services;

/// <summary>
/// 开机自启：
/// 1) 首选任务计划 CCLitePanel（最高权限，登录静默启动）；
/// 2) 部分 Insider 系统版本任务计划创建 API 系统性失败（schtasks/COM/cmdlet 均报错），
///    此时自动降级为启动文件夹快捷方式（登录时会弹一次管理员确认）。
/// </summary>
public static class AutoStart
{
    public const string TaskName = "CCLitePanel";

    /// <summary>最近一次已知状态（托盘菜单直接读它，避免每次展开都跑查询）。</summary>
    public static bool CachedEnabled { get; private set; }

    /// <summary>上次设置是否使用了启动文件夹兜底（用于 UI 提示）。</summary>
    public static bool LastUsedFallback { get; private set; }

    private static string StartupDir => Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    private static string FallbackLnk => Path.Combine(StartupDir, "控制中心.lnk");

    private static bool RunSchtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks", args)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true
            });
            p.WaitForExit(8000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    private static bool TaskExists()
    {
        try
        {
            var t = Type.GetTypeFromProgID("Schedule.Service");
            if (t == null) return false;
            dynamic svc = Activator.CreateInstance(t);
            svc.Connect();
            var task = svc.GetFolder("\\").GetTask(TaskName);
            return task != null && task.Enabled;
        }
        catch { return false; }
    }

    private static bool CreateTask()
    {
        var exe = Environment.ProcessPath;
        // --tray：开机启动只驻留托盘，不弹出主界面
        bool ok = RunSchtasks($"/Create /TN {TaskName} /TR \"\\\"{exe}\\\" --tray\" /SC ONLOGON /RL HIGHEST /F");
        if (ok) ok = TaskExists();   // Win11 Insider 上 schtasks 可能假报成功
        if (!ok) ok = CreateTaskViaCom(exe);
        return ok;
    }

    private static bool CreateTaskViaCom(string exe)
    {
        try
        {
            var t = Type.GetTypeFromProgID("Schedule.Service");
            if (t == null) return false;
            dynamic svc = Activator.CreateInstance(t);
            svc.Connect();
            dynamic def = svc.NewTask(0);
            def.Principal.RunLevel = 1;          // TASK_RUNLEVEL_HIGHEST
            def.Principal.LogonType = 3;         // INTERACTIVE_TOKEN
            dynamic trigger = def.Triggers.Create(9);   // TASK_TRIGGER_LOGON
            trigger.Enabled = true;
            dynamic action = def.Actions.Create(0);     // Exec
            action.Path = exe;
            action.Arguments = "--tray";
            svc.GetFolder("\\").RegisterTaskDefinition(TaskName, def, 6, null, null, 3);
            return TaskExists();
        }
        catch { return false; }
    }

    private static bool DeleteTask()
    {
        RunSchtasks($"/Delete /TN {TaskName} /F");
        try
        {
            var t = Type.GetTypeFromProgID("Schedule.Service");
            if (t != null)
            {
                dynamic svc = Activator.CreateInstance(t);
                svc.Connect();
                svc.GetFolder("\\").DeleteTask(TaskName, 0);
            }
        }
        catch { }
        return !TaskExists();
    }

    private static bool CreateFallbackShortcut()
    {
        try
        {
            var t = Type.GetTypeFromCLSID(new Guid("72C24DD5-D70A-438B-8A42-98424B88AFB8")); // WScript.Shell
            dynamic wsh = Activator.CreateInstance(t);
            dynamic lnk = wsh.CreateShortcut(FallbackLnk);
            lnk.TargetPath = Environment.ProcessPath;
            lnk.Arguments = "--tray";
            lnk.WorkingDirectory = AppContext.BaseDirectory;
            lnk.Description = "控制中心 开机自启";
            lnk.Save();
            return File.Exists(FallbackLnk);
        }
        catch { return false; }
    }

    private static bool RemoveFallbackShortcut()
    {
        try { if (File.Exists(FallbackLnk)) File.Delete(FallbackLnk); } catch { }
        return !File.Exists(FallbackLnk);
    }

    public static bool IsEnabled()
    {
        CachedEnabled = TaskExists() || File.Exists(FallbackLnk);
        return CachedEnabled;
    }

    /// <summary>
    /// 设置开机自启。返回是否成功；
    /// LastUsedFallback 指示是否使用了启动文件夹兜底（UI 应提示登录时需确认一次管理员授权）。
    /// </summary>
    public static bool Set(bool on)
    {
        bool ok;
        if (on)
        {
            LastUsedFallback = false;
            ok = CreateTask();
            if (!ok)
            {
                ok = CreateFallbackShortcut();
                LastUsedFallback = ok;
            }
        }
        else
        {
            ok = DeleteTask() && RemoveFallbackShortcut();
            LastUsedFallback = false;
        }
        if (ok) CachedEnabled = on;
        else IsEnabled();   // 回读真实状态
        return ok;
    }
}
