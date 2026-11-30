using CustomLibrary.Utils;
using OperationGuidance_new.Utils;
using OperationGuidance_service.Configurations;
using System.Reflection;

namespace OperationGuidance_new {
    internal static class Program {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main() {
            // Avoid launch multiple times
            using (Mutex mutex = new Mutex(false, System.AppDomain.CurrentDomain.FriendlyName)) {
                if (!mutex.WaitOne(0, false)) {
                    WidgetUtils.ShowWarningPopUp("程序已经在运行中");
                    return;
                }
                // To customize application configuration such as set high DPI settings or default font,
                // see https://aka.ms/applicationconfiguration.
                ApplicationConfiguration.Initialize();
                // Initialize dependencies injection 
                DependencyInjector.Initialize();

                // 启动即记录版本：安装包版本在构建时注入程序集，现场日志可直接判断运行版本
                Assembly assembly = Assembly.GetExecutingAssembly();
                string informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
                MainUtils.logger.Info($"程序启动 version={informationalVersion} | assembly={assembly.GetName().Version} | exe={Environment.ProcessPath}");

                // Background: clean old log files
                int retentionDays = MainUtils.GetLogsRetentionDays();
                Task.Run(() => LogsCleanupUtils.CleanOldLogs(retentionDays));

                // Run main form
                try {
                    MainForm mainForm = new MainForm();
                    if (!mainForm.IsDisposed) {
                        mainForm.HandleDestroyed += (s, e) => MainUtils.AppRunning = false;
                        Application.Run(mainForm);
                    }
                } catch (Exception e) {
                    MainUtils.logger.Error($"Error while runing application, e = {e}");

                    Console.WriteLine(e);
                    WidgetUtils.ShowErrorPopUp($"程序运行错误，错误信息e: {e}");
                    throw e;
                }
            }
        }
    }
}
